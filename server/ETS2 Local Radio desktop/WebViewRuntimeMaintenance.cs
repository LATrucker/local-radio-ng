using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ETS2_Local_Radio_server
{
    internal enum RuntimePresence { Missing, Present, Configured, Unavailable }

    // Coordination is separate from the Windows adapter so single-flight,
    // cancellation and retry behaviour can be tested without installing anything.
    internal sealed class WebViewRuntimeGate
    {
        private readonly object gate=new object();
        private Task<bool> active;
        private DateTime retryAt=DateTime.MinValue;
        internal Task<bool> Ensure(Func<RuntimePresence> probe,Func<CancellationToken,Task<bool>> install,Func<DateTime> clock,CancellationToken cancellation)
        {
            lock(gate)
            {
                if(active!=null && !active.IsCompleted)return active;
                active=Task.Run(async ()=>
                {
                    try
                    {
                        cancellation.ThrowIfCancellationRequested();
                        var presence=probe();
                        if(presence==RuntimePresence.Present || presence==RuntimePresence.Configured)return true;
                        if(presence!=RuntimePresence.Missing)return false;
                        lock(gate)
                        {
                            if(clock()<retryAt)return false;
                            retryAt=clock().AddMinutes(5);
                        }
                        await install(cancellation).ConfigureAwait(false);
                        cancellation.ThrowIfCancellationRequested();
                        return probe()==RuntimePresence.Present;
                    }
                    catch(OperationCanceledException){return false;}
                    catch(Exception ex){Log.Error(LogEvent.WebViewMaintenanceError, ex);return false;}
                });
                return active;
            }
        }
    }

    internal static class WebViewRuntimeMaintenance
    {
        // Evergreen services the shared browser Runtime through Microsoft's updater.
        // The app-local Core/WinForms/Loader DLLs are SDK dependencies and must stay
        // together with the tested Local Radio release. Never hot-swap those DLLs.
        private const string Bootstrapper="https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        private const string RuntimeKey=@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        private const int MaximumDownload=16*1024*1024;
        private static readonly WebViewRuntimeGate Coordinator=new WebViewRuntimeGate();
        internal static Task<bool> EnsureAvailableAsync(CancellationToken cancellation)
        {return Coordinator.Ensure(ProbeRuntime,InstallMissingAsync,()=>DateTime.UtcNow,cancellation);}

        internal static bool IsInstalledVersion(string value)
        {Version version;return Version.TryParse(value,out version) && version>new Version(0,0,0,0);}
        internal static bool TrustedDownload(Uri uri)
        {
            if(uri==null || uri.Scheme!=Uri.UriSchemeHttps || uri.Port!=443 || !String.IsNullOrEmpty(uri.UserInfo))return false;
            string host=uri.IdnHost;
            return host.Equals("microsoft.com",StringComparison.OrdinalIgnoreCase) || host.EndsWith(".microsoft.com",StringComparison.OrdinalIgnoreCase);
        }
        private static RuntimePresence ProbeRuntime()
        {
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return RuntimePresence.Unavailable;
            if(!String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER")))
            {Log.Record(LogEvent.WebViewRuntimeConfigured);return RuntimePresence.Configured;}
            bool inaccessible=false;
            // Read both per-user/per-machine registrations and registry views.
            // An unreadable registration is not evidence that installation is missing.
            foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
            foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64})
            {
                try
                {
                    using(var root=RegistryKey.OpenBaseKey(hive,view))
                    using(var key=root.OpenSubKey(RuntimeKey,false))
                        if(key!=null && IsInstalledVersion(key.GetValue("pv") as string))return RuntimePresence.Present;
                }
                catch(Exception ex){inaccessible=true;Log.Error(LogEvent.WebViewMaintenanceError, ex);}
            }
            return inaccessible?RuntimePresence.Unavailable:RuntimePresence.Missing;
        }
        private static async Task<bool> InstallMissingAsync(CancellationToken cancellation)
        {
            string directory=null;
            try
            {
                directory=Path.Combine(NgData.FilePath("RuntimeSetup"),Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);string installer=Path.Combine(directory,"MicrosoftEdgeWebview2Setup.exe");
                using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(45));
                    await DownloadAsync(installer,timeout.Token).ConfigureAwait(false);
                }
                cancellation.ThrowIfCancellationRequested();
                // Deny writes/deletion while trust is checked and the installer starts.
                using(var held=new FileStream(installer,FileMode.Open,FileAccess.Read,FileShare.Read))
                {
                    VerifyMicrosoftSignature(installer,held);
                    cancellation.ThrowIfCancellationRequested();
                    using(var process=Process.Start(InstallerStartInfo(installer)))
                    {
                        if(process==null)return false;
                        var watch=Stopwatch.StartNew();
                        while(!process.WaitForExit(500))
                        {
                            if(cancellation.IsCancellationRequested || watch.Elapsed>TimeSpan.FromMinutes(2))
                            {Log.Record(LogEvent.WebViewInstallerDeferred, LogLevel.Warning);return false;}
                        }
                        Log.Record(LogEvent.WebViewInstallerExited, code: process.ExitCode);
                        // Availability, not just a successful installer exit code,
                        // is the authoritative check in Coordinator.Ensure.
                        return process.ExitCode==0 || process.ExitCode==3010;
                    }
                }
            }
            catch(OperationCanceledException){Log.Record(LogEvent.WebViewInstallerCancelled, LogLevel.Warning);return false;}
            catch(Exception ex){Log.Error(LogEvent.WebViewMaintenanceError, ex);return false;}
            finally
            {
                if(directory!=null)
                {
                    try{File.Delete(Path.Combine(directory,"MicrosoftEdgeWebview2Setup.exe"));Directory.Delete(directory,false);}
                    catch(Exception ex){Log.Error(LogEvent.WebViewMaintenanceError, ex);}
                }
            }
        }
        internal static ProcessStartInfo InstallerStartInfo(string path)
        {
            // No shell, runas verb, scheduled task or policy modification. Microsoft
            // selects a per-user or per-machine install from the inherited context.
            return new ProcessStartInfo(path,"/silent /install")
            {UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Path.GetDirectoryName(path)};
        }
        private static async Task DownloadAsync(string path,CancellationToken cancellation)
        {
            using(var handler=new HttpClientHandler {AllowAutoRedirect=false})
            using(var client=new HttpClient(handler))
            {
                client.Timeout=TimeSpan.FromSeconds(45);var uri=new Uri(Bootstrapper);
                for(int redirects=0;redirects<=5;redirects++)
                {
                    if(!TrustedDownload(uri))throw new InvalidDataException("Untrusted WebView2 download address.");
                    using(var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancellation).ConfigureAwait(false))
                    {
                        int status=(int)response.StatusCode;
                        if(status>=300 && status<400)
                        {
                            var location=response.Headers.Location;
                            if(location==null)throw new InvalidDataException("Missing WebView2 redirect.");
                            uri=location.IsAbsoluteUri?location:new Uri(uri,location);continue;
                        }
                        response.EnsureSuccessStatusCode();
                        if(response.Content.Headers.ContentLength>MaximumDownload)throw new InvalidDataException("WebView2 bootstrapper is too large.");
                        using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        {
                            byte[] buffer=new byte[65536];int count,total=0;
                            while((count=await input.ReadAsync(buffer,0,buffer.Length,cancellation).ConfigureAwait(false))>0)
                            {
                                total+=count;if(total>MaximumDownload)throw new InvalidDataException("WebView2 bootstrapper exceeded size limit.");
                                await output.WriteAsync(buffer,0,count,cancellation).ConfigureAwait(false);
                            }
                            if(total<1024)throw new InvalidDataException("WebView2 bootstrapper is incomplete.");
                        }
                        return;
                    }
                }
                throw new InvalidDataException("Too many WebView2 redirects.");
            }
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        private struct TrustFile
        {internal uint Size;[MarshalAs(UnmanagedType.LPWStr)]internal string Path;internal IntPtr Handle,KnownSubject;}
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        private struct TrustData
        {
            internal uint Size;internal IntPtr Policy,Sip;internal uint Ui,Revocation,Choice;internal IntPtr File;
            internal uint StateAction;internal IntPtr State,Url;internal uint Flags,Context;internal IntPtr SignatureSettings;
        }
        [DllImport("wintrust.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref TrustData data);
        private static void VerifyMicrosoftSignature(string path,FileStream held)
        {
            var action=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            var file=new TrustFile {Size=(uint)Marshal.SizeOf(typeof(TrustFile)),Path=path,Handle=held.SafeFileHandle.DangerousGetHandle()};
            IntPtr memory=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TrustFile)));Marshal.StructureToPtr(file,memory,false);
            var data=new TrustData {Size=(uint)Marshal.SizeOf(typeof(TrustData)),Ui=2,Revocation=1,Choice=1,File=memory,StateAction=1};
            try
            {
                int status=WinVerifyTrust(new IntPtr(-1),ref action,ref data);
                if(status!=0)throw new InvalidDataException("WebView2 installer signature verification failed: "+status.ToString("X8"));
                using(var signed=X509Certificate.CreateFromSignedFile(path))
                using(var certificate=new X509Certificate2(signed))
                    if(!String.Equals(certificate.GetNameInfo(X509NameType.SimpleName,false),"Microsoft Corporation",StringComparison.Ordinal))
                        throw new InvalidDataException("Unexpected WebView2 installer publisher.");
            }
            finally
            {
                try{data.StateAction=2;WinVerifyTrust(new IntPtr(-1),ref action,ref data);}
                finally{Marshal.DestroyStructure(memory,typeof(TrustFile));Marshal.FreeHGlobal(memory);}
            }
        }
    }
}

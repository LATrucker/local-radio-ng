using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    internal static class NgUpdater
    {
        public const string CurrentVersion = "1.1.0";
        internal static string DisplayVersion => FormatDisplayVersion(Version.Parse(CurrentVersion));

        private const string AppName = "Local Radio NG";
        private const string UpdateDirectoryPrefix = "LocalRadioNG-Update-";
        private const string RunnerReadyFile = "runner.ready";
        private const string RunnerJsonLibrary = "Newtonsoft.Json.dll";
        private static string UpdateParent => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string source, string destination, int flags);
        private const string Repository = "LATrucker/local-radio-ng";
        internal const string RepositoryUrl = "https://github.com/" + Repository;
        // The desktop check supplies the banner with the same verified release metadata.
        internal static volatile Release Available;
        private const string LatestRelease = "https://api.github.com/repos/" + Repository + "/releases/latest";

        internal sealed class Release
        {
            internal Version Version { get; }
            internal string Tag { get; }
            internal string DownloadUrl { get; }
            internal long Size { get; }
            internal string Digest { get; }
            internal bool Portable { get; }
            internal string Notes { get; }
            internal string PageUrl => RepositoryUrl + "/releases/tag/" + Tag;

            internal Release(Version version, string tag, string downloadUrl, long size, string digest, bool portable, string notes)
            {
                Version = version;
                Tag = tag;
                DownloadUrl = downloadUrl;
                Size = size;
                Digest = digest;
                Portable = portable;
                Notes = notes;
            }
        }

        internal static async Task<Release> FindUpdateAsync(CancellationToken cancellationToken)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("LocalRadioNG/" + CurrentVersion);
                client.Timeout = TimeSpan.FromSeconds(6);

                using (HttpResponseMessage response = await GetLatestReleaseResponseAsync(client, cancellationToken).ConfigureAwait(false))
                {
                    Log.Record(LogEvent.UpdateHttpResponse,
                        response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound ? LogLevel.Info : LogLevel.Warning, status: (int)response.StatusCode);
                    if (response.StatusCode == HttpStatusCode.NotFound)
                        return null;
                    response.EnsureSuccessStatusCode();
                    var release = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                    cancellationToken.ThrowIfCancellationRequested();
                    bool portable = File.Exists(Path.Combine(NgData.ApplicationDirectory, "LocalRadioNG.portable"));
                    return ReadRelease(release, portable);
                }
            }
        }

        private static async Task<HttpResponseMessage> GetLatestReleaseResponseAsync(HttpClient client, CancellationToken token)
        {
            try { return await client.GetAsync(LatestRelease, token).ConfigureAwait(false); }
            catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) && !token.IsCancellationRequested)
            {
                // Retry a transient connection failure once without prompting during an automatic check.
                await Task.Delay(750, token).ConfigureAwait(false);
                // Only retry negotiation failures with TLS 1.2. Never override
                // certificate validation or the checks for release assets.
                if (Log.NetworkCause(ex)?.Status==WebExceptionStatus.SecureChannelFailure)
                {
                    Log.Record(LogEvent.TlsRetry);
                    using (var retry = new HttpClient(new HttpClientHandler
                        { SslProtocols = System.Security.Authentication.SslProtocols.Tls12 }))
                    {
                        retry.DefaultRequestHeaders.UserAgent.ParseAdd("LocalRadioNG/" + CurrentVersion);
                        retry.Timeout=client.Timeout;
                        return await retry.GetAsync(LatestRelease,token).ConfigureAwait(false);
                    }
                }
                return await client.GetAsync(LatestRelease, token).ConfigureAwait(false);
            }
        }

        internal static Release ReadRelease(JObject release, bool portable)
        {
            string tag = (string)release["tag_name"];
            if (!TryParseTag(tag, out Version version) || version <= Version.Parse(CurrentVersion))
                return null;

            // Pick the release asset for this installation type and require a checksum for the downloaded file.
            string variant = portable ? "Portable-" : "Setup-";
            string extension = portable ? ".zip" : ".exe";
            string name = "LocalRadioNG-" + variant + version.ToString(3) + extension;
            string url = "https://github.com/" + Repository + "/releases/download/" + tag + "/" + name;
            var asset = (release["assets"] as JArray)?.FirstOrDefault(candidate =>
                (string)candidate["name"] == name && (string)candidate["browser_download_url"] == url);
            string digest = (string)asset?["digest"];
            long size = (long?)asset?["size"] ?? 0;
            return size > 0 && Regex.IsMatch(digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z")
                ? new Release(version, tag, url, size, digest, portable, ReadNotes(release["body"]))
                : null;
        }

        private static string ReadNotes(JToken body)
        {
            if (body?.Type != JTokenType.String) return "";
            string text = (string)body;
            // Keep the dialog responsive and display the GitHub text without executing HTML.
            if (text.Length > 24000) text = text.Substring(0, 24000) + "\n…";
            return text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        }

        internal static Form CreateUpdateDialog(Release release, Func<string, string, string> translate)
        {
            var dialog = new Form
            {
                Text = translate("updateTitle", "Local Radio NG update"),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                AutoScaleMode = AutoScaleMode.Font,
                ClientSize = new Size(596, 410),
                Padding = new Padding(18),
                Font = new Font("Segoe UI", 9F),
                BackColor = ServerWindowAppearance.WindowBackground
            };
            var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 6; i++)
                layout.RowStyles.Add(i == 3 ? new RowStyle(SizeType.Percent, 100F) : new RowStyle(SizeType.AutoSize));
            var title = new Label
            {
                Text = String.Format(translate("updateVersionAvailable", "Local Radio NG {0} is available"),
                    FormatDisplayVersion(release.Version)),
                AutoSize = true, Font = new Font(dialog.Font.FontFamily, 15F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 6)
            };
            var version = new Label
            {
                Text = String.Format(translate("updateInstalledVersion", "Installed version {0}"), DisplayVersion),
                AutoSize = true, ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : ServerWindowAppearance.Muted,
                Margin = new Padding(0, 0, 0, 15)
            };
            string notesLabel = translate("updateNotes", "Release notes");
            var notes = new TextBox
            {
                ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, WordWrap = true,
                Dock = DockStyle.Fill, BackColor = SystemColors.Window, ForeColor = SystemColors.WindowText,
                AccessibleName = notesLabel, Margin = new Padding(0),
                Text = String.IsNullOrWhiteSpace(release.Notes)
                    ? translate("updateNoNotes", "GitHub has no release notes for this version.")
                    : FormatNotes(release.Notes)
            };
            var notesHeading = new Label { Text = notesLabel, AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
            // Use the canonical page for the verified tag, independent of URLs in the release notes.
            var releaseLink = new LinkLabel
            {
                Text = translate("updateOpenRelease", "View release on GitHub") + " ↗",
                AutoSize = true, Margin = new Padding(0, 10, 0, 0)
            };
            if (!SystemInformation.HighContrast) ServerWindowAppearance.StyleLink(releaseLink);
            releaseLink.LinkClicked += (sender, args) =>
            {
                try
                {
                    using (Process.Start(new ProcessStartInfo(release.PageUrl) { UseShellExecute = true })) { }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
                {
                    MessageBox.Show(dialog, release.PageUrl, AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            var later = new Button
            {
                Text = translate("updateLater", "Remind me later"), DialogResult = DialogResult.Cancel,
                AutoSize = true, MinimumSize = new Size(136, 34), Margin = new Padding(8, 0, 0, 0)
            };
            var install = new Button
            {
                Text = translate("updateInstall", "Install update"), DialogResult = DialogResult.OK,
                AutoSize = true, MinimumSize = new Size(136, 34), Margin = new Padding(0)
            };
            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
                AutoSize = true, Margin = new Padding(0, 14, 0, 0)
            };
            ServerWindowAppearance.StyleButton(later);
            ServerWindowAppearance.StyleButton(install, primary: true);
            actions.Controls.Add(later);
            actions.Controls.Add(install);
            layout.Controls.Add(title, 0, 0);
            layout.Controls.Add(version, 0, 1);
            layout.Controls.Add(notesHeading, 0, 2);
            layout.Controls.Add(notes, 0, 3);
            layout.Controls.Add(releaseLink, 0, 4);
            layout.Controls.Add(actions, 0, 5);
            dialog.Controls.Add(layout);
            dialog.CancelButton = later;
            dialog.AcceptButton = later;
            dialog.ActiveControl = later;
            return dialog;
        }

        private static string FormatNotes(string notes)
        {
            // Improve Markdown headings and bullets while keeping the release
            // body as selectable plain text, including any code or URLs.
            notes = Regex.Replace(notes, @"(?m)^#{1,6}[ \t]+", "");
            notes = Regex.Replace(notes, @"(?m)^([ \t]*)[-*+][ \t]+", "$1• ");
            return notes.Replace("\n", Environment.NewLine);
        }

        internal static async Task<bool> OfferUpdateAsync(IWin32Window owner, Release release,
            Func<string, string, string> translate, CancellationToken cancellationToken)
        {
            using (var dialog = CreateUpdateDialog(release, translate))
                if (dialog.ShowDialog(owner) != DialogResult.OK) return false;

            // The desktop app runs elevated. Inherit Program Files permissions
            // so ordinary user processes cannot replace the runner or download.
            string directory = Path.Combine(UpdateParent, UpdateDirectoryPrefix + Guid.NewGuid().ToString("N"));
            string payload = Path.Combine(directory, release.Portable ? "release.zip" : "release.exe");
            bool started = false;
            try
            {
                Directory.CreateDirectory(directory);
                if (!DownloadWithDialog(owner, release, payload, translate, cancellationToken)) return false;
                cancellationToken.ThrowIfCancellationRequested();

                var start = new ProcessStartInfo(PrepareUpdateRunner(directory), "--apply-update")
                {
                    WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true
                };
                using (var parent = Process.GetCurrentProcess())
                    start.EnvironmentVariables["LRNG_PARENT_PID"] = parent.Id.ToString();
                start.EnvironmentVariables["LRNG_INSTALL_DIR"] = NgData.ApplicationDirectory;
                start.EnvironmentVariables["LRNG_UPDATE_DIGEST"] = release.Digest;
                start.EnvironmentVariables["LRNG_UPDATE_KIND"] = release.Portable ? "portable" : "setup";
                start.EnvironmentVariables["LRNG_UPDATE_LANGUAGE"] = Settings.Language ?? "";
                start.EnvironmentVariables["LRNG_UPDATE_TAG"] = release.Tag;
                using (var worker = Process.Start(start))
                {
                    if (worker == null) throw new IOException("The update runner did not start.");
                    try
                    {
                        await WaitForUpdateRunnerAsync(worker, directory, cancellationToken);
                        started = true;
                    }
                    finally
                    {
                        if (!started && !worker.HasExited)
                        {
                            try { worker.Kill(); worker.WaitForExit(2000); }
                            catch (InvalidOperationException) { }
                        }
                    }
                }
                return true;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                Log.Error(LogEvent.UpdateError, ex);
                MessageBox.Show(owner, translate("updateDownloadFailed", "The update could not be downloaded or started."),
                    AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            finally
            {
                if (!started) DeleteUpdateDirectory(directory);
            }
        }

        internal static string PrepareUpdateRunner(string directory)
        {
            // The updater runs outside the install directory so it can replace the app and its libraries.
            // OverlayLanguages needs Newtonsoft.Json before the progress window can be created.
            string executable = typeof(NgUpdater).Assembly.Location;
            string runner = Path.Combine(directory, "LocalRadioNG.UpdateRunner.exe");
            File.Copy(executable, runner);
            string config = executable + ".config";
            if (File.Exists(config)) File.Copy(config, runner + ".config");
            File.Copy(typeof(JObject).Assembly.Location, Path.Combine(directory, RunnerJsonLibrary));
            return runner;
        }

        internal static async Task WaitForUpdateRunnerAsync(Process worker, string directory, CancellationToken token)
        {
            string readyFile = Path.Combine(directory, RunnerReadyFile);
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed < TimeSpan.FromSeconds(10))
            {
                token.ThrowIfCancellationRequested();
                if (worker.HasExited)
                    throw new IOException("The update runner exited during startup with code " + worker.ExitCode + ".");
                if (File.Exists(readyFile)) return;
                await Task.Delay(50, token);
            }
            throw new IOException("The update runner did not report that it was ready.");
        }

        internal static int ApplyDownloadedUpdate()
        {
            string staging = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            string stagingName = Path.GetFileName(staging);
            if (!String.Equals(Path.GetDirectoryName(staging), UpdateParent, StringComparison.OrdinalIgnoreCase) ||
                !stagingName.StartsWith(UpdateDirectoryPrefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(stagingName.Substring(UpdateDirectoryPrefix.Length), "N", out _) ||
                (File.GetAttributes(staging) & FileAttributes.ReparsePoint) != 0)
                return 1;

            // The updater runs before normal startup and must initialise WinForms itself.
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string language = Environment.GetEnvironmentVariable("LRNG_UPDATE_LANGUAGE") ?? "en-GB";
            string Translate(string key, string fallback) => OverlayLanguages.Get(language, "radio-" + key, fallback);
            string tag = Environment.GetEnvironmentVariable("LRNG_UPDATE_TAG");
            if (!TryParseTag(tag, out Version targetVersion)) return 1;
            bool portable = Environment.GetEnvironmentVariable("LRNG_UPDATE_KIND") == "portable";
            string payload = Path.Combine(staging, portable ? "release.zip" : "release.exe");
            string installDirectory = Environment.GetEnvironmentVariable("LRNG_INSTALL_DIR");
            if (String.IsNullOrWhiteSpace(installDirectory)) return 1;
            string directory = Path.GetFullPath(installDirectory);
            string executable = Path.Combine(directory, "LocalRadioNG.exe");
            if (!File.Exists(executable) || !File.Exists(payload) ||
                portable != File.Exists(Path.Combine(directory, "LocalRadioNG.portable")) ||
                !Int32.TryParse(Environment.GetEnvironmentVariable("LRNG_PARENT_PID"), out int pid) || pid <= 0)
                return 1;

            Log.SetUpdateInstallationDirectory(directory);
            string version = FormatDisplayVersion(targetVersion);
            int result = 1;
            using (var dialog = new UpdateProgressDialog(version, Translate, canCancel: false))
            {
                // Acknowledge startup only once the dependencies, target and update window are ready.
                File.WriteAllText(Path.Combine(staging, RunnerReadyFile), "");
                if (!WaitForParent(pid))
                {
                    Log.Record(LogEvent.UpdateShutdownTimeout, LogLevel.Error);
                    Log.Flush();
                    MessageBox.Show(Translate("updateInstallFailed", "Local Radio NG could not apply the update."),
                        AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    CleanUpdateRunner(staging, payload);
                    return 1;
                }
                dialog.Shown += async (sender, args) =>
                {
                    try { result = await ApplyDownloadedUpdateAsync(staging, payload, executable, version, portable, dialog, Translate); }
                    finally { dialog.Complete(); }
                };
                dialog.ShowDialog();
            }
            return result;
        }

        private static async Task<int> ApplyDownloadedUpdateAsync(string staging, string payload, string executable,
            string version, bool portable, UpdateProgressDialog dialog,
            Func<string, string, string> translate)
        {
            string directory = Path.GetDirectoryName(executable);
            int result = 1;
            try
            {
                // Hold the verified bytes open without write or delete sharing
                // until they have been consumed by the installer or ZIP reader.
                using (var input = File.Open(payload, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    dialog.SetPhase(translate("updateVerifying", "Verifying the downloaded package"));
                    await Task.Run(() => VerifyDigest(input, Environment.GetEnvironmentVariable("LRNG_UPDATE_DIGEST")));
                    input.Position = 0;
                    if (portable)
                    {
                        dialog.SetPhase(translate("updateUnpacking", "Extracting the portable update"));
                        // Marshal file counts to the dialog while the worker replaces the files.
                        var progress = new Progress<(int Done, int Total)>(copy =>
                        {
                            if (copy.Done == 0)
                                dialog.SetPhase(translate("updateReplacingFiles", "Replacing program files"));
                            dialog.SetProgress((double)copy.Done / copy.Total,
                                String.Format(translate("updateFileProgress", "{0:N0} of {1:N0} files"), copy.Done, copy.Total));
                        });
                        await Task.Run(() => InstallPortable(input, directory, progress));
                    }
                    else
                    {
                        dialog.SetPhase(translate("updateRunningSetup", "Installing the update"));
                        await Task.Run(() => RunInstaller(payload, directory, staging));
                    }
                }
                if (FileVersionInfo.GetVersionInfo(executable).ProductVersion != version)
                    throw new InvalidDataException("The installed program does not match the downloaded update version.");
                Log.Record(LogEvent.UpdateInstalled);
                result = 0;
            }
            catch (Exception ex)
            {
                Log.Error(LogEvent.UpdateInstallError, ex);
                MessageBox.Show(dialog, translate("updateInstallFailed", "Local Radio NG could not apply the update."),
                    AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                Log.Flush();
                CleanUpdateRunner(staging, payload);
                if (File.Exists(executable))
                {
                    try
                    {
                        dialog.SetPhase(translate("updateRestarting", "Restarting Local Radio NG"));
                        await Task.Run(() =>
                        {
                            using (Process.Start(new ProcessStartInfo(executable)
                            { WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = true })) { }
                        });
                    }
                    catch (Exception ex)
                    {
                        result = 1;
                        Log.Error(LogEvent.UpdateRestartError, ex);
                        Log.Flush();
                        MessageBox.Show(dialog, translate("updateRestartFailed",
                            "Local Radio NG could not restart. Please open it again."),
                            AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
            return result;
        }

        private static void CleanUpdateRunner(string staging, string payload)
        {
            TryRemoveDownload(payload);
            TryRemoveDownload(Path.Combine(staging, RunnerReadyFile));
            TryRemoveDownload(Application.ExecutablePath + ".config");
            // Windows can keep both the runner and its managed dependency locked until exit.
            const int deleteOnReboot = 4;
            MoveFileEx(Path.Combine(staging, RunnerJsonLibrary), null, deleteOnReboot);
            MoveFileEx(Application.ExecutablePath, null, deleteOnReboot);
            MoveFileEx(staging, null, deleteOnReboot);
        }

        private static bool WaitForParent(int pid)
        {
            // The original process can exit before the runner has started.
            Process parent;
            try { parent = Process.GetProcessById(pid); }
            catch (ArgumentException) { return true; }
            using (parent) return parent.WaitForExit(30000);
        }

        private static void RunInstaller(string payload, string directory, string staging)
        {
            // NSIS requires an unquoted /D= value as the final argument.
            var start = new ProcessStartInfo(payload, "/NGUPDATE /D=" + directory)
            { WorkingDirectory = staging, UseShellExecute = true };
            using (var installer = Process.Start(start))
            {
                if (installer == null) throw new IOException("The installer did not start.");
                installer.WaitForExit();
                if (installer.ExitCode != 0)
                    throw new IOException("The installer exited with code " + installer.ExitCode + ".");
            }
        }

        private static void DeleteUpdateDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void VerifyDigest(Stream input, string digest)
        {
            using (var sha256 = SHA256.Create())
            {
                string actual = "sha256:" + BitConverter.ToString(sha256.ComputeHash(input)).Replace("-", "");
                if (!actual.Equals(digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The update checksum is invalid.");
            }
        }

        private static void InstallPortable(Stream input, string directory, IProgress<(int Done, int Total)> progress)
        {
            // Validate and extract everything before replacing any installed file.
            const long maximumExtractedBytes = 3L * 1024 * 1024 * 1024;
            string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string work = Path.Combine(root, ".ng-update-" + Guid.NewGuid().ToString("N"));
            string unpacked = Path.Combine(work, "content");
            string backup = Path.Combine(work, "backup");
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var installed = new List<string>();
            var backedUp = new List<string>();
            bool recoveryIncomplete = false;
            string[] preserved = { "settings", "favourites", "logs", "web/lib/cache", "web/custom.js", "web/stations" };
            try
            {
                using (var archive = new ZipArchive(input, ZipArchiveMode.Read, true))
                {
                    long size = 0;
                    foreach (var entry in archive.Entries)
                    {
                        string name = entry.FullName.Replace('\\', '/');
                        if (String.IsNullOrEmpty(entry.Name)) continue;
                        if (name.Split('/').Any(segment => String.IsNullOrEmpty(segment) ||
                            segment == "." || segment == ".." || segment.EndsWith(".") ||
                            segment.EndsWith(" ") || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                            throw new InvalidDataException("Invalid update archive path.");
                        if (preserved.Any(prefix => name.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))) continue;
                        // Portable releases have flat program files and only these application subtrees.
                        if (name.Contains("/") && !new[] { "web/", "plugins/" }.Any(prefix =>
                            name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) continue;
                        if (!name.Contains("/") && !IsPortableProgramFile(name)) continue;
                        if (!paths.Add(name) || entry.Length < 0 || entry.Length > maximumExtractedBytes - size)
                            throw new InvalidDataException("Invalid or oversized update archive.");
                        size += entry.Length;
                        string target = Path.Combine(unpacked, name);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        using (var source = entry.Open())
                        using (var output = File.Open(target, FileMode.CreateNew, FileAccess.Write))
                            source.CopyTo(output);
                    }
                }
                if (!paths.Contains("LocalRadioNG.exe") || !paths.Contains("LocalRadioNG.portable") ||
                    !paths.Contains("web/index.html") || !paths.Contains("web/settings/index.html"))
                    throw new InvalidDataException("The ZIP is not a Local Radio NG portable release.");

                progress?.Report((0, paths.Count));
                foreach (string name in paths)
                {
                    string target = Path.GetFullPath(Path.Combine(root, name));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Invalid update destination.");
                    // Preserve linked files and directories rather than following
                    // them outside the standalone installation during an update.
                    for (string part = target; part.Length > root.Length; part = Path.GetDirectoryName(part))
                    {
                        if ((File.Exists(part) || Directory.Exists(part)) &&
                            (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("The update destination contains a link.");
                    }
                    if (File.Exists(target))
                    {
                        string previous = Path.Combine(backup, name);
                        Directory.CreateDirectory(Path.GetDirectoryName(previous));
                        File.Move(target, previous);
                        backedUp.Add(name);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Move(Path.Combine(unpacked, name), target);
                    installed.Add(name);
                    progress?.Report((installed.Count, paths.Count));
                }
            }
            catch
            {
                try
                {
                    foreach (string name in installed.AsEnumerable().Reverse()) File.Delete(Path.Combine(root, name));
                    foreach (string name in backedUp.AsEnumerable().Reverse())
                        File.Move(Path.Combine(backup, name), Path.Combine(root, name));
                }
                catch (IOException) { recoveryIncomplete = true; }
                catch (UnauthorizedAccessException) { recoveryIncomplete = true; }
                throw;
            }
            finally
            {
                // Leave the backup available if Windows prevented the rollback.
                if (!recoveryIncomplete) DeleteUpdateDirectory(work);
            }
        }

        private static bool IsPortableProgramFile(string name)
        {
            string extension = Path.GetExtension(name).ToLowerInvariant();
            return extension == ".exe" || extension == ".dll" || extension == ".config" ||
                name.Equals("LocalRadioNG.portable", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("README-Portable.txt", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("LICENSE.md", StringComparison.OrdinalIgnoreCase);
        }

        private static bool DownloadWithDialog(IWin32Window owner, Release release, string path,
            Func<string, string, string> translate, CancellationToken stop)
        {
            using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop))
            using (var dialog = new UpdateProgressDialog(FormatDisplayVersion(release.Version), translate, canCancel: true))
            {
                const double bytesPerMiB = 1024 * 1024;
                cancellation.CancelAfter(TimeSpan.FromMinutes(15));
                bool cancelledByUser = false;
                bool downloaded = false;
                Exception failure = null;
                dialog.CancelRequested += () =>
                {
                    cancelledByUser = true;
                    cancellation.Cancel();
                };
                dialog.SetPhase(translate("updateDownloading", "Downloading Local Radio NG"),
                    translate("updateConnecting", "Connecting to GitHub…"));
                dialog.Shown += async (sender, args) =>
                {
                    try
                    {
                        var progress = new Progress<long>(received =>
                        {
                            if (cancelledByUser) return;
                            double fraction = (double)received / release.Size;
                            dialog.SetProgress(fraction, String.Format("{0:0.0} / {1:0.0} MiB  ·  {2:P0}",
                                received / bytesPerMiB, release.Size / bytesPerMiB, fraction));
                        });
                        await Task.Run(() => DownloadAsync(release.DownloadUrl, path, release.Size, progress, cancellation.Token));
                        cancellation.Token.ThrowIfCancellationRequested();
                        dialog.SetPhase(translate("updateVerifying", "Verifying the downloaded package"));
                        await Task.Run(() =>
                        {
                            using (var input = File.OpenRead(path)) VerifyDigest(input, release.Digest);
                        });
                        cancellation.Token.ThrowIfCancellationRequested();
                        downloaded = true;
                    }
                    catch (OperationCanceledException) when (cancelledByUser || stop.IsCancellationRequested)
                    {
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                    finally
                    {
                        dialog.Complete();
                    }
                };
                dialog.ShowDialog(owner);
                if (failure != null)
                    throw failure;
                return downloaded;
            }
        }

        private sealed class UpdateProgressDialog : Form
        {
            private readonly Label phase;
            private readonly Label detail;
            private readonly UpdateMeter meter;
            private readonly Button cancel;
            private readonly string cancelling;
            private bool finished;

            internal event Action CancelRequested;

            internal UpdateProgressDialog(string version, Func<string, string, string> translate, bool canCancel)
            {
                Text = translate("updateTitle", "Local Radio NG update");
                StartPosition = canCancel ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                ShowInTaskbar = !canCancel;
                ControlBox = canCancel;
                MinimizeBox = false;
                MaximizeBox = false;
                AutoScaleMode = AutoScaleMode.Font;
                Font = new Font("Segoe UI", 9F);
                BackColor = ServerWindowAppearance.WindowBackground;
                ClientSize = new Size(500, canCancel ? 208 : 172);
                Padding = new Padding(18);

                var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 5, Dock = DockStyle.Fill };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var title = new Label
                {
                    Text = String.IsNullOrEmpty(version) ? AppName : AppName + " " + version,
                    AutoSize = true, Font = new Font(Font.FontFamily, 15F, FontStyle.Bold),
                    Margin = new Padding(0, 0, 0, 12)
                };
                phase = new Label { AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
                meter = new UpdateMeter
                {
                    Dock = DockStyle.Top, Height = 10, Margin = new Padding(0, 4, 0, 0),
                    AccessibleName = translate("updateProgress", "Update progress")
                };
                detail = new Label
                {
                    Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4),
                    ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : ServerWindowAppearance.Muted
                };
                layout.Controls.Add(title, 0, 0);
                layout.Controls.Add(phase, 0, 1);
                layout.Controls.Add(meter, 0, 2);
                layout.Controls.Add(detail, 0, 3);

                if (canCancel)
                {
                    cancelling = translate("updateCancelling", "Cancelling the update…");
                    cancel = new Button
                    {
                        Text = translate("updateCancel", "Cancel"), AutoSize = true, Anchor = AnchorStyles.Right,
                        MinimumSize = new Size(112, 32), Margin = new Padding(0)
                    };
                    ServerWindowAppearance.StyleButton(cancel);
                    cancel.Click += (sender, args) => RequestCancellation();
                    layout.Controls.Add(cancel, 0, 4);
                }
                FormClosing += (sender, args) =>
                {
                    if (finished || args.CloseReason != CloseReason.UserClosing) return;
                    args.Cancel = true;
                    RequestCancellation();
                };
                Controls.Add(layout);
            }

            internal void SetPhase(string text, string description = "")
            {
                phase.Text = text;
                detail.Text = description;
                meter.SetValue(null);
            }

            internal void SetProgress(double fraction, string description)
            {
                detail.Text = description;
                meter.SetValue(fraction);
            }

            private void RequestCancellation()
            {
                if (cancel == null || !cancel.Enabled) return;
                cancel.Enabled = false;
                SetPhase(cancelling);
                CancelRequested?.Invoke();
            }

            internal void Complete()
            {
                finished = true;
                meter.Stop();
                Close();
            }
        }

        // Draw the same accent as the desktop controls. Animate only while the
        // current operation cannot report a measurable fraction.
        private sealed class UpdateMeter : Control
        {
            private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 30 };
            private double? fraction;
            private int position;

            internal UpdateMeter()
            {
                DoubleBuffered = true;
                AccessibleRole = AccessibleRole.ProgressBar;
                timer.Tick += (sender, args) =>
                {
                    position += 5;
                    if (position > Width) position = -Width / 4;
                    Invalidate();
                };
            }

            internal void SetValue(double? value)
            {
                fraction = value;
                if (value.HasValue) timer.Stop();
                else if (!timer.Enabled)
                {
                    position = -Width / 4;
                    timer.Start();
                }
                Invalidate();
            }

            internal void Stop() => timer.Stop();

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using (var track = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Window : ServerWindowAppearance.Line))
                using (var fill = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Highlight : ServerWindowAppearance.Accent))
                {
                    e.Graphics.FillRectangle(track, ClientRectangle);
                    if (fraction.HasValue)
                        e.Graphics.FillRectangle(fill, 0, 0, (float)(Width * fraction.Value), Height);
                    else
                        e.Graphics.FillRectangle(fill, position, 0, Width / 4, Height);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) timer.Dispose();
                base.Dispose(disposing);
            }
        }

        internal static string FormatDisplayVersion(Version version)
        {
            return version.ToString(3);
        }

        internal static bool TryParseTag(string tag, out Version version)
        {
            version = null;
            return tag != null && tag.StartsWith("v", StringComparison.Ordinal) &&
                Version.TryParse(tag.Substring(1), out version) && version.Build >= 0 &&
                version.Revision < 0 && tag == "v" + version.ToString(3);
        }

        private static async Task DownloadAsync(
            string url, string path, long expectedSize, IProgress<long> progress, CancellationToken cancellationToken)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("LocalRadioNG/" + CurrentVersion);
                using (HttpResponseMessage response = await client.GetAsync(
                    url, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                {
                    response.EnsureSuccessStatusCode();
                    using (Stream input = await response.Content.ReadAsStreamAsync())
                    using (var output = new FileStream(
                        path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true))
                    {
                        var buffer = new byte[81920];
                        int read;
                        var updateFrequency = Stopwatch.StartNew();
                        progress.Report(0);
                        while ((read = await input.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) != 0)
                        {
                            if (read > expectedSize - output.Length)
                                throw new InvalidDataException("The update download is larger than advertised.");
                            await output.WriteAsync(buffer, 0, read, cancellationToken);
                            if (updateFrequency.ElapsedMilliseconds >= 100)
                            {
                                progress.Report(output.Length);
                                updateFrequency.Restart();
                            }
                        }
                        if (output.Length != expectedSize)
                            throw new InvalidDataException("The update download is incomplete.");

                        progress.Report(output.Length);
                    }
                }
            }
        }

        private static void TryRemoveDownload(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // A running installer still holds the previous download.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}

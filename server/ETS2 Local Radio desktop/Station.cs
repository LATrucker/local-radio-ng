using System;
using System.Diagnostics;
using Capture;
using Capture.Hook;
using Capture.Interface;

namespace ETS2_Local_Radio_server
{
    static class Station
    {
        public static CaptureProcess CaptureProcess = null;

        // Legacy HTTP calls remain supported; the injected adapter supplies full metadata.
        public static void SetStation(string name, string signal, string logoPath = null, string city = null)
        {
            OverlayDesign.Legacy(name, signal, logoPath, city);
        }

        private static readonly object CaptureAttachGate=new object();
        // Serialize attach and detach so two updates cannot replace the capture process concurrently.
        public static void AttachProcess(string name, bool prepareOnly)
        {
            lock(CaptureAttachGate)AttachProcessCore(name,prepareOnly);
        }
        private static void AttachProcessCore(string name,bool prepareOnly)
        {
            if (CaptureProcess != null)
            {
                if(!CaptureProcess.TryStop(2000)){Log.Record(LogEvent.OverlayHookBusy, LogLevel.Warning);return;}
                CaptureProcess.Dispose();CaptureProcess=null;
            }

            try
            {
                Process[] processes = Process.GetProcessesByName(name);
                foreach (Process p in processes)
                {
                    if (p.MainWindowHandle == IntPtr.Zero)
                    {
                        continue;
                    }

                    if (HookManager.IsHooked(p.Id))
                    {
                        continue;
                    }

                    CaptureConfig cc = new CaptureConfig()
                    {
                        Direct3DVersion = Direct3DVersion.AutoDetect,
                        ShowOverlay = true
                    };

                    var captureInterface = new CaptureInterface();
                    CaptureProcess = new CaptureProcess(p, cc, captureInterface, !prepareOnly);
                    break;
                }

                if (CaptureProcess != null) Log.Record(LogEvent.OverlayHookReady, game: name == "amtrucks" ? "ats" : "ets2");
            }
            catch (Exception e)
            {
                Log.Error(LogEvent.OverlayHookError, e);
            }
        }
    }
}

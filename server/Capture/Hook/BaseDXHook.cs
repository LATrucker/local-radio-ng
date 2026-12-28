using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using EasyHook;
using System.IO;
using System.Runtime.Remoting;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using Capture.Interface;
using System.Threading;

namespace Capture.Hook
{
    internal abstract class BaseDXHook: SharpDX.Component, IDXHook
    {
        protected readonly ClientCaptureInterfaceEventProxy InterfaceEventProxy = new ClientCaptureInterfaceEventProxy();

        public BaseDXHook(CaptureInterface ssInterface)
        {
            this.Interface = ssInterface;
            this.Timer = new Stopwatch();
            this.Timer.Start();
            this.FPS = new FramesPerSecond();

            Interface.ScreenshotRequested += InterfaceEventProxy.ScreenshotRequestedProxyHandler;
            Interface.DisplayText += InterfaceEventProxy.DisplayTextProxyHandler;
            InterfaceEventProxy.ScreenshotRequested += new ScreenshotRequestedEvent(InterfaceEventProxy_ScreenshotRequested);
            InterfaceEventProxy.DisplayText += new DisplayTextEvent(InterfaceEventProxy_DisplayText);
            InterfaceEventProxy.DrawOverlay += InterfaceEventProxy_DrawOverlay;
            // Subscribe remotely only after the local receiver can accept the first frame.
            Interface.DrawOverlay += InterfaceEventProxy.DrawOverlayProxyHandler;
        }

        ~BaseDXHook()
        {
            Dispose(false);
        }

        void InterfaceEventProxy_DisplayText(DisplayTextEventArgs args)
        {
            TextDisplay = new TextDisplay()
            {
                Text = args.Text,
                Duration = args.Duration
            };
        }

        protected virtual void InterfaceEventProxy_ScreenshotRequested(ScreenshotRequest request)
        {
            
            this.Request = request;
        }

        protected readonly object OverlayGate=new object();
        internal readonly Common.SongTitleTimeline TitleTimeline=new Common.SongTitleTimeline();
        private long latestOverlaySequence=Int64.MinValue;
        private string lastOverlayAcknowledgement="";

        private void InterfaceEventProxy_DrawOverlay(DrawOverlayEventArgs args)
        {
            lock(OverlayGate)
            {
                var incoming=args.Overlay as Common.Overlay;
                var existing=Overlays==null?null:Overlays.FirstOrDefault() as Common.Overlay;
                if(incoming!=null && !String.IsNullOrEmpty(incoming.RequestId))
                {
                    if(incoming.CommandSequence<latestOverlaySequence)return;
                    if(incoming.Hidden)TitleTimeline.Hide();
                    latestOverlaySequence=incoming.CommandSequence;
                    lastOverlayAcknowledgement="";
                    bool reuse=existing!=null && (!String.IsNullOrEmpty(incoming.FrameKey) && incoming.FrameKey==existing.FrameKey);
                    bool hideOnly=existing!=null && incoming.Hidden && String.IsNullOrEmpty(incoming.FrameKey);
                    if(reuse || hideOnly)
                    {
                        existing.Hidden=incoming.Hidden;
                        existing.RequestId=incoming.RequestId;
                        existing.CommandSequence=incoming.CommandSequence;
                        if(reuse)
                        {
                            // Matching frame keys guarantee identical artwork. Move the card and its title together.
                            var oldImages=existing.Elements.OfType<Common.ImageElement>().ToArray();
                            var newImages=incoming.Elements.OfType<Common.ImageElement>().ToArray();
                            for(int i=0;i<Math.Min(oldImages.Length,newImages.Length);i++)
                                oldImages[i].Location=newImages[i].Location;
                            existing.SongTitleDurationMilliseconds=incoming.SongTitleDurationMilliseconds;
                            existing.SongTitleDeadlineUtcTicks=incoming.SongTitleDeadlineUtcTicks;
                            existing.SongTitleScrollSpeedPercent=incoming.SongTitleScrollSpeedPercent;
                            existing.SongTitleScrollPixelsPerSecond=incoming.SongTitleScrollPixelsPerSecond;
                        }
                        // Empty-key hides are control commands, not a different GPU image.
                        existing.AcknowledgementFrameKey=incoming.FrameKey;
                        return;
                    }
                    incoming.AcknowledgementFrameKey=incoming.FrameKey;
                }
                if(Overlays!=null)foreach(var old in Overlays)foreach(var element in old.Elements)
                {var disposable=element as IDisposable;if(disposable!=null)disposable.Dispose();}
                Overlays=new List<Common.IOverlay>();
                if(args.Overlay!=null)Overlays.Add(args.Overlay);
                IsOverlayUpdatePending=true;
            }
        }

        private DateTime nextSurfaceReport=DateTime.MinValue;
        private int surfaceReportBusy;
        protected bool NeedsSurfaceReport {get{return DateTime.UtcNow>=nextSurfaceReport && System.Threading.Interlocked.CompareExchange(ref surfaceReportBusy,0,0)==0;}}
        protected void ReportSurface(int width,int height)
        {
            if(!NeedsSurfaceReport || System.Threading.Interlocked.Exchange(ref surfaceReportBusy,1)!=0)return;
            nextSurfaceReport=DateTime.UtcNow.AddSeconds(1);
            System.Threading.ThreadPool.QueueUserWorkItem(unused=>{
                try {Interface.ReportOverlaySurface(width,height);}catch{}
                finally {System.Threading.Interlocked.Exchange(ref surfaceReportBusy,0);}
            });
        }

        protected sealed class OverlayFrameReceipt
        {
            public string RequestId,FrameKey,SongTitleKey;
            public long Sequence;
            public bool Visible;
        }

        protected OverlayFrameReceipt SnapshotOverlayFrame(List<Common.IOverlay> overlays,bool imageDrawn)
        {
            var frame=overlays==null?null:overlays.FirstOrDefault() as Common.Overlay;
            if(frame==null || String.IsNullOrEmpty(frame.RequestId) || (!frame.Hidden && !imageDrawn))return null;
            string titleKey=!frame.Hidden && TitleTimeline.AwaitingPresentation
                ? frame.Elements.OfType<Common.ImageElement>().FirstOrDefault(image=>!String.IsNullOrEmpty(image.SongTitleKey))?.SongTitleKey : null;
            return new OverlayFrameReceipt {RequestId=frame.RequestId,Sequence=frame.CommandSequence,
                FrameKey=frame.AcknowledgementFrameKey??frame.FrameKey,Visible=!frame.Hidden,SongTitleKey=titleKey};
        }

        protected void CompleteOverlayPresent(OverlayFrameReceipt receipt,bool succeeded)
        {
            if(!succeeded || receipt==null)return;
            string key=receipt.RequestId+"|"+receipt.Sequence+"|"+receipt.FrameKey+"|"+receipt.Visible;
            lock(OverlayGate)
            {
                if(receipt.Sequence!=latestOverlaySequence)return;
                // Start the hold after the first actual present, not when the host sent the packet.
                if(receipt.SongTitleKey!=null)TitleTimeline.Presented(receipt.SongTitleKey);
                if(lastOverlayAcknowledgement==key)return;
                lastOverlayAcknowledgement=key;
            }
            // Never block the render thread or hold its lock while calling the host.
            System.Threading.ThreadPool.QueueUserWorkItem(unused => {
                try {Interface.ReportOverlayPresented(receipt.RequestId,receipt.Sequence,receipt.FrameKey,receipt.Visible);}
                catch {lock(OverlayGate){if(lastOverlayAcknowledgement==key)lastOverlayAcknowledgement="";}}
            });
        }

        protected Stopwatch Timer { get; set; }

        /// <summary>
        /// Frames Per second counter, FPS.Frame() must be called each frame
        /// </summary>
        protected FramesPerSecond FPS { get; set; }

        protected TextDisplay TextDisplay { get; set; }

        protected List<Common.IOverlay> Overlays { get; set; }
 
        protected bool IsOverlayUpdatePending { get; set; }

        int _processId = 0;
        protected int ProcessId
        {
            get
            {
                if (_processId == 0)
                {
                    _processId = RemoteHooking.GetCurrentProcessId();
                }
                return _processId;
            }
        }

        protected virtual string HookName
        {
            get
            {
                return "BaseDXHook";
            }
        }

        protected void Frame()
        {
            FPS.Frame();
            if (TextDisplay != null && TextDisplay.Display) 
                TextDisplay.Frame();
        }

        protected void DebugMessage(string message)
        {
//#if DEBUG
            try
            {
                Interface.Message(MessageType.Debug, HookName + ": " + message);
            }
            catch (RemotingException)
            {
                // Ignore remoting exceptions
            }
            catch (Exception)
            {
                // Ignore all other exceptions
            }
//#endif
        }

        protected IntPtr[] GetVTblAddresses(IntPtr pointer, int numberOfMethods)
        {
            return GetVTblAddresses(pointer, 0, numberOfMethods);
        }

        protected IntPtr[] GetVTblAddresses(IntPtr pointer, int startIndex, int numberOfMethods)
        {
            List<IntPtr> vtblAddresses = new List<IntPtr>();

            IntPtr vTable = Marshal.ReadIntPtr(pointer);
            for (int i = startIndex; i < startIndex + numberOfMethods; i++)
                vtblAddresses.Add(Marshal.ReadIntPtr(vTable, i * IntPtr.Size)); // using IntPtr.Size allows us to support both 32 and 64-bit processes

            return vtblAddresses.ToArray();
        }

        protected static void CopyStream(Stream input, Stream output)
        {
            int bufferSize = 32768;
            byte[] buffer = new byte[bufferSize];
            while (true)
            {
                int read = input.Read(buffer, 0, buffer.Length);
                if (read <= 0)
                {
                    return;
                }
                output.Write(buffer, 0, read);
            }
        }

        /// <summary>
        /// Reads data from a stream until the end is reached. The
        /// data is returned as a byte array. An IOException is
        /// thrown if any of the underlying IO calls fail.
        /// </summary>
        /// <param name="stream">The stream to read data from</param>
        protected static byte[] ReadFullStream(Stream stream)
        {
            if (stream is MemoryStream)
            {
                return ((MemoryStream)stream).ToArray();
            }
            else
            {
                byte[] buffer = new byte[32768];
                using (MemoryStream ms = new MemoryStream())
                {
                    while (true)
                    {
                        int read = stream.Read(buffer, 0, buffer.Length);
                        if (read > 0)
                            ms.Write(buffer, 0, read);
                        if (read < buffer.Length)
                        {
                            return ms.ToArray();
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Process the capture based on the requested format.
        /// </summary>
        /// <param name="width">image width</param>
        /// <param name="height">image height</param>
        /// <param name="pitch">data pitch (bytes per row)</param>
        /// <param name="format">target format</param>
        /// <param name="pBits">IntPtr to the image data</param>
        /// <param name="request">The original requets</param>
        protected void ProcessCapture(int width, int height, int pitch, PixelFormat format, IntPtr pBits, ScreenshotRequest request)
        {
            if (request == null)
                return;

            if (format == PixelFormat.Undefined)
            {
                DebugMessage("Unsupported render target format");
                return;
            }

            // Copy the image data from the buffer
            int size = height * pitch;
            var data = new byte[size];
            Marshal.Copy(pBits, data, 0, size);

            // Prepare the response
            Screenshot response = null;

            if (request.Format == Capture.Interface.ImageFormat.PixelData)
            {
                // Return the raw data
                response = new Screenshot(request.RequestId, data)
                {
                    Format = request.Format,
                    PixelFormat = format,
                    Height = height,
                    Width = width,
                    Stride = pitch
                };
            }
            else 
            {
                // Return an image
                using (var bm = data.ToBitmap(width, height, pitch, format))
                {
                    System.Drawing.Imaging.ImageFormat imgFormat = System.Drawing.Imaging.ImageFormat.Bmp;
                    switch (request.Format)
                    {
                        case Capture.Interface.ImageFormat.Jpeg:
                            imgFormat = System.Drawing.Imaging.ImageFormat.Jpeg;
                            break;
                        case Capture.Interface.ImageFormat.Png:
                            imgFormat = System.Drawing.Imaging.ImageFormat.Png;
                            break;
                    }

                    response = new Screenshot(request.RequestId, bm.ToByteArray(imgFormat))
                    {
                        Format = request.Format,
                        Height = bm.Height,
                        Width = bm.Width
                    };
                }
            }

            // Send the response
            SendResponse(response);
        }

        protected void SendResponse(Screenshot response)
        {
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    Interface.SendScreenshotResponse(response);
                    LastCaptureTime = Timer.Elapsed;
                }
                catch (RemotingException)
                {
                    // Ignore remoting exceptions
                    // .NET Remoting will throw an exception if the host application is unreachable
                }
                catch (Exception e)
                {
                    DebugMessage(e.ToString());
                }
            });
        }

        protected void ProcessCapture(Stream stream, ScreenshotRequest request)
        {
            ProcessCapture(ReadFullStream(stream), request);
        }

        protected void ProcessCapture(byte[] bitmapData, ScreenshotRequest request)
        {
            try
            {
                if (request != null)
                {
                    Interface.SendScreenshotResponse(new Screenshot(request.RequestId, bitmapData)
                    {
                        Format = request.Format,
                    });
                }
                LastCaptureTime = Timer.Elapsed;
            }
            catch (RemotingException)
            {
                // Ignore remoting exceptions
                // .NET Remoting will throw an exception if the host application is unreachable
            }
            catch (Exception e)
            {
                DebugMessage(e.ToString());
            }
        }


        protected TimeSpan LastCaptureTime
        {
            get;
            set;
        }

        protected bool CaptureThisFrame
        {
            get
            {
                return ((Timer.Elapsed - LastCaptureTime) > CaptureDelay) || Request != null;
            }
        }
        protected TimeSpan CaptureDelay { get; set; }

        #region IDXHook Members

        public CaptureInterface Interface
        {
            get;
            set;
        }
        
        private CaptureConfig _config;
        public CaptureConfig Config
        {
            get { return _config; }
            set
            {
                _config = value;
                CaptureDelay = new TimeSpan(0, 0, 0, 0, (int)((1.0 / (double)_config.TargetFramesPerSecond) * 1000.0));
            }
        }

        private ScreenshotRequest _request;
        public ScreenshotRequest Request
        {
            get { return _request; }
            set { Interlocked.Exchange(ref _request, value);  }
        }

        protected HashSet<Hook> Hooks = new HashSet<Hook>();
        internal void RegisterHook(Hook hook){Hooks.Add(hook);}
        public abstract void Hook();

        public abstract void Cleanup();

        #endregion

        #region IDispose Implementation

        protected override void Dispose(bool disposeManagedResources)
        {
            Exception failure=null;
            if(disposeManagedResources)
            {
                // Disable calls before freeing resources that a render callback may use.
                foreach(var hook in Hooks.ToArray())try{hook.Deactivate();}catch(Exception ex){failure=ex;}
                if(Hooks.Count>0)Thread.Sleep(100);
                foreach(var hook in Hooks.ToArray())try{hook.Dispose();Hooks.Remove(hook);}catch(Exception ex){failure=ex;}
                if(Hooks.Count>0)throw new InvalidOperationException("Hooks still active; resources retained",failure);
                lock(OverlayGate)try{Cleanup();}catch(Exception ex){failure=ex;}
                try
                {
                    Interface.ScreenshotRequested-=InterfaceEventProxy.ScreenshotRequestedProxyHandler;
                    Interface.DisplayText-=InterfaceEventProxy.DisplayTextProxyHandler;
                    Interface.DrawOverlay-=InterfaceEventProxy.DrawOverlayProxyHandler;
                    InterfaceEventProxy.DrawOverlay-=InterfaceEventProxy_DrawOverlay;
                    InterfaceEventProxy.ScreenshotRequested-=InterfaceEventProxy_ScreenshotRequested;
                    InterfaceEventProxy.DisplayText-=InterfaceEventProxy_DisplayText;
                }
                catch(RemotingException){}
            }
            base.Dispose(disposeManagedResources);
            if(failure!=null)throw new InvalidOperationException("Overlay hook cleanup failed",failure);
        }

        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Capture.Hook.Common;
using SharpDX.Direct3D11;
using SharpDX;
using System.Diagnostics;

namespace Capture.Hook.DX11
{
    internal class DXOverlayEngine: Component
    {
        public List<IOverlay> Overlays { get; set; }
        public bool DeferredContext
        {
            get
            {
                return _deviceContext.TypeInfo == DeviceContextType.Deferred;
            }
        }

        bool _initialised = false;
        bool _initialising = false;

        Device _device;
        DeviceContext _deviceContext;
        Texture2D _renderTarget;
        RenderTargetView _renderTargetView;
        DXSprite _spriteEngine;
        Dictionary<string, DXFont> _fontCache = new Dictionary<string, DXFont>();
        Dictionary<Element, DXImage> _imageCache = new Dictionary<Element, DXImage>();
        private readonly SongTitleTimeline titleTimeline;

        public DXOverlayEngine(SongTitleTimeline titleTimeline)
        {
            this.titleTimeline=titleTimeline;
            Overlays = new List<IOverlay>();
        }

        private void EnsureInitiliased()
        {
            if (!_initialised)
                throw new InvalidOperationException("DXOverlayEngine must be initialised.");
        }

        public bool Initialise(SharpDX.DXGI.SwapChain swapChain)
        {
            var device=swapChain.GetDevice<Device>();var target=swapChain.GetBackBuffer<Texture2D>(0);
            ToDispose(device);ToDispose(target);
            return Initialise(device,target);
        }

        public bool Initialise(Device device, Texture2D renderTarget)
        {
            if (_initialising)
                return false;

            _initialising = true;
            
            try
            {

                _device = device;
                _renderTarget = renderTarget;
                try
                {
                    _deviceContext = ToDispose(new DeviceContext(_device));
                }
                catch (SharpDXException)
                {
                    // Never overwrite game pipeline state when a private context is unavailable.
                    throw new InvalidOperationException("Overlay deferred context unavailable; game rendering preserved.");
                }

                _renderTargetView = ToDispose(new RenderTargetView(_device, _renderTarget));

                _spriteEngine = ToDispose(new DXSprite(_device, _deviceContext));
                if (!_spriteEngine.Initialize())
                    return false;

                // Initialise any resources required for overlay elements
                InitialiseElementResources();

                _initialised = true;
                return true;
            }
            finally
            {
                _initialising = false;
            }
        }

        void InitialiseElementResources()
        {
            foreach (var overlay in Overlays)
            {
                foreach (var element in overlay.Elements)
                {
                    var textElement = element as TextElement;
                    var imageElement = element as ImageElement;

                    if (textElement != null)
                    {
                        GetFontForTextElement(textElement);
                    }
                    else if (imageElement != null)
                    {
                        GetImageForImageElement(imageElement);
                    }
                }
            }
        }

        private void Begin()
        {
            SharpDX.Mathematics.Interop.RawViewportF[] viewportf = { new ViewportF(0, 0, _renderTarget.Description.Width, _renderTarget.Description.Height, 0, 1) };
            _deviceContext.Rasterizer.SetViewports(viewportf);
            _deviceContext.OutputMerger.SetTargets(_renderTargetView);
        }

        /// <summary>
        /// Draw the overlay(s)
        /// </summary>
        public bool LastFrameDrewImage {get;private set;}
        public void Draw()
        {
            LastFrameDrewImage=false;
            bool drewImage=false;
            bool drewTitle=false;
            EnsureInitiliased();

            Begin();

            foreach (var overlay in Overlays)
            {
                if (overlay.Hidden)
                    continue;

                foreach (var element in overlay.Elements)
                {
                    if (element.Hidden)
                        continue;

                    var textElement = element as TextElement;
                    var imageElement = element as ImageElement;

                    if (textElement != null)
                    {
                        DXFont font = GetFontForTextElement(textElement);
                        if (font != null && !String.IsNullOrEmpty(textElement.Text))
                            _spriteEngine.DrawString(textElement.Location.X, textElement.Location.Y, textElement.Text, textElement.Color, font);
                    }
                    else if (imageElement != null)
                    {
                        DXImage image = GetImageForImageElement(imageElement);
                        if (image != null)
                        {
                            Rectangle? source=null;
                            if (!String.IsNullOrEmpty(imageElement.SongTitleKey))
                            {
                                drewTitle=true;
                                int offset=titleTimeline.SourceOffset(imageElement,overlay as Overlay);
                                if(offset>=0 && imageElement.SongTitleStrip!=null)
                                {
                                    try
                                    {
                                        image=GetImageForImageElement(imageElement.SongTitleStrip);
                                        // Sample a fixed-width slice. Moving its source coordinate never crosses the row bounds.
                                        source=new Rectangle(offset,0,imageElement.SongTitleViewportWidth,imageElement.SongTitleViewportHeight);
                                    }
                                    catch(InvalidOperationException) { titleTimeline.Finish(); }
                                    catch(SharpDXException) { titleTimeline.Finish(); }
                                }
                            }
                            _spriteEngine.DrawImage(imageElement.Location.X, imageElement.Location.Y, imageElement.Scale, imageElement.Angle, imageElement.Tint, image,source);
                            drewImage=true;
                        }
                    }
                }
            }

            End();
            if(!drewTitle)titleTimeline.Hide();
            LastFrameDrewImage=drewImage;
        }

        private void End()
        {
            if (DeferredContext)
            {
                var commandList = _deviceContext.FinishCommandList(true);
                _device.ImmediateContext.ExecuteCommandList(commandList, true);
                commandList.Dispose();
            }
        }

        DXFont GetFontForTextElement(TextElement element)
        {
            DXFont result = null;

            string fontKey = String.Format("{0}{1}{2}{3}", element.Font.Name, element.Font.Size, element.Font.Style, element.AntiAliased);

            if (!_fontCache.TryGetValue(fontKey, out result))
            {
                result = ToDispose(new DXFont(_device, _deviceContext));
                result.Initialize(element.Font.Name, element.Font.Size, element.Font.Style, element.AntiAliased);
                _fontCache[fontKey] = result;
            }
            return result;
        }

        DXImage GetImageForImageElement(ImageElement element)
        {
            DXImage result = null;

            if (!_imageCache.TryGetValue(element, out result))
            {
                result = ToDispose(new DXImage(_device, _deviceContext));
                if(!result.Initialise(element.Bitmap))throw new InvalidOperationException("Overlay image resource not ready");
                _imageCache[element] = result;
            }

            return result;
        }

        /// <summary>
        /// Releases unmanaged and optionally managed resources
        /// </summary>
        /// <param name="disposing">true if disposing both unmanaged and managed</param>
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            _imageCache.Clear();_fontCache.Clear();_device=null;_initialised=false;
        }

        void SafeDispose(DisposeBase disposableObj)
        {
            if (disposableObj != null)
                disposableObj.Dispose();
        }
    }
}

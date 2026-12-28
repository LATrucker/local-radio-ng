using Capture.Hook.Common;
using SharpDX;
using SharpDX.Direct3D9;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Capture.Hook.DX9
{
    internal class DXOverlayEngine : Component
    {
        public List<IOverlay> Overlays { get; set; }

        bool _initialised = false;
        bool _initialising = false;

        Device _device;
        Sprite _sprite;
        Dictionary<string, Font> _fontCache = new Dictionary<string, Font>();
        Dictionary<Element, Texture> _imageCache = new Dictionary<Element, Texture>();
        private readonly SongTitleTimeline titleTimeline;

        public Device Device { get { return _device; } }

        public DXOverlayEngine(SongTitleTimeline titleTimeline)
        {
            this.titleTimeline=titleTimeline;
            Overlays = new List<IOverlay>();
        }

        private void EnsureInitiliased()
        {
            Debug.Assert(_initialised);
        }

        public bool Initialise(Device device)
        {
            Debug.Assert(!_initialised);
            if (_initialising)
                return false;

            _initialising = true;

            try
            {

                _device = device;

                _sprite = ToDispose(new Sprite(_device));

                // Initialise any resources required for overlay elements
                IntialiseElementResources();

                _initialised = true;
                return true;
            }
            finally
            {
                _initialising = false;
            }
        }

        private void IntialiseElementResources()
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
            _sprite.Begin(SpriteFlags.AlphaBlend);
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
                if(overlay.Hidden)continue;
                foreach (var element in overlay.Elements)
                {
                    if (element.Hidden)
                        continue;

                    var textElement = element as TextElement;
                    var imageElement = element as ImageElement;

                    if (textElement != null)
                    {
                        Font font = GetFontForTextElement(textElement);
                        if (font != null && !String.IsNullOrEmpty(textElement.Text))
                            font.DrawText(_sprite, textElement.Text, textElement.Location.X, textElement.Location.Y, new SharpDX.ColorBGRA(textElement.Color.R, textElement.Color.G, textElement.Color.B, textElement.Color.A));
                    }
                    else if (imageElement != null)
                    {
                        //Apply the scaling of the imageElement
                        var rotation = Matrix.RotationZ(imageElement.Angle);
                        var scaling = Matrix.Scaling(imageElement.Scale);
                        _sprite.Transform = rotation * scaling;

                        Texture image = GetImageForImageElement(imageElement);
                        if (image != null)
                        {
                            SharpDX.Mathematics.Interop.RawRectangle? source=null;
                            if (!String.IsNullOrEmpty(imageElement.SongTitleKey))
                            {
                                drewTitle=true;
                                int offset=titleTimeline.SourceOffset(imageElement,overlay as Overlay);
                                if (offset>=0 && imageElement.SongTitleStrip!=null)
                                {
                                    try
                                    {
                                        var strip=GetImageForImageElement(imageElement.SongTitleStrip);
                                        if(strip!=null)
                                        {
                                            image=strip;
                                            // Crop the texture instead of moving the destination. The row stays clipped to its own width.
                                            source=new SharpDX.Mathematics.Interop.RawRectangle(offset,0,
                                                offset+imageElement.SongTitleViewportWidth,imageElement.SongTitleViewportHeight);
                                        }
                                    }
                                    catch(SharpDXException) { titleTimeline.Finish(); }
                                }
                            }
                            _sprite.Draw(image, new SharpDX.ColorBGRA(imageElement.Tint.R, imageElement.Tint.G, imageElement.Tint.B, imageElement.Tint.A), source, null, new Vector3(imageElement.Location.X, imageElement.Location.Y, 0));
                            drewImage=true;
                        }

                        //Reset the transform for other elements
                        _sprite.Transform = Matrix.Identity;
                    }
                }
            }

            End();
            if(!drewTitle)titleTimeline.Hide();
            LastFrameDrewImage=drewImage;
        }

        private void End()
        {
            _sprite.End();
        }

        /// <summary>
        /// In Direct3D9 it is necessary to call OnLostDevice before any call to device.Reset(...) for certain interfaces found in D3DX (e.g. ID3DXSprite, ID3DXFont, ID3DXLine) - https://msdn.microsoft.com/en-us/library/windows/desktop/bb172979(v=vs.85).aspx
        /// </summary>
        public void BeforeDeviceReset()
        {
            try
            {
                foreach (var item in _fontCache)
                    item.Value.OnLostDevice();
                
                if (_sprite != null)
                    _sprite.OnLostDevice();
            }
            catch { }
        }

        Font GetFontForTextElement(TextElement element)
        {
            Font result = null;

            string fontKey = String.Format("{0}{1}{2}{3}", element.Font.Name, element.Font.Size, element.Font.Style, element.AntiAliased);

            if (!_fontCache.TryGetValue(fontKey, out result))
            {
                result = ToDispose(new Font(_device, new FontDescription { 
                    FaceName = element.Font.Name,
                    Italic = (element.Font.Style & System.Drawing.FontStyle.Italic) == System.Drawing.FontStyle.Italic,
                    Quality = (element.AntiAliased ? FontQuality.Antialiased : FontQuality.Default),
                    Weight = ((element.Font.Style & System.Drawing.FontStyle.Bold) == System.Drawing.FontStyle.Bold) ? FontWeight.Bold : FontWeight.Normal,
                    Height = (int)element.Font.SizeInPoints
                }));
                _fontCache[fontKey] = result;
            }
            return result;
        }

        Texture GetImageForImageElement(ImageElement element)
        {
            Texture result = null;

            if (!String.IsNullOrEmpty(element.Filename))
            {
                if (!_imageCache.TryGetValue(element, out result))
                {
                    result = ToDispose(SharpDX.Direct3D9.Texture.FromFile(_device, element.Filename));

                    _imageCache[element] = result;
                }
            }
            else if (!_imageCache.TryGetValue(element, out result))
            {
                // The host provided ready-to-upload PNG bytes. Only legacy Bitmap inputs need encoding.
                if(element.Image!=null)
                {
                    using(var encoded=new MemoryStream(element.Image,false))
                        result=ToDispose(Texture.FromStream(Device,encoded));
                }
                else if(element.Bitmap!=null)
                {
                    using(var encoded=new MemoryStream())
                    {
                        element.Bitmap.Save(encoded,System.Drawing.Imaging.ImageFormat.Png);
                        encoded.Position=0;
                        result=ToDispose(Texture.FromStream(Device,encoded));
                    }
                }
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

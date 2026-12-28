using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;

namespace Capture.Hook.Common
{
    [Serializable]
    public class Overlay: IOverlay
    {
        public const int DefaultSongTitleSpeed = 100;
        public const int SongTitlePixelsPerSecond = 56;
        public const int LegacySongTitlePixelsPerSecond = 70;
        public const int MinimumSongTitleSpeed = 50;
        // Keep the full upper end of the earlier scale, rounded to the next ten percent.
        public const int MaximumSongTitleSpeed = 190;
        public const int LegacyMaximumSongTitleSpeed = 150;

        public string RequestId {get;set;}
        public long CommandSequence {get;set;}
        public string FrameKey {get;set;}
        public string AcknowledgementFrameKey {get;set;}
        // A timed card may already be visible when a song arrives. Limit the animation to the remaining window.
        [field: OptionalField] public int SongTitleDurationMilliseconds {get;set;}
        [field: OptionalField] public long SongTitleDeadlineUtcTicks {get;set;}
        [field: OptionalField] public int SongTitleScrollSpeedPercent {get;set;}
        [field: OptionalField] public double SongTitleScrollPixelsPerSecond {get;set;}
        List<IOverlayElement> _elements = new List<IOverlayElement>();
        public virtual List<IOverlayElement> Elements
        {
            get { return _elements; }
            set { _elements = value; }
        }

        public virtual bool Hidden
        {
            get;
            set;
        }

        public virtual void Frame()
        {
            foreach (var element in Elements)
            {
                element.Frame();
            }
        }

        public virtual object Clone()
        {
            return MemberwiseClone();
        }
    }
}

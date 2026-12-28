using System;
using System.Diagnostics;

namespace Capture.Hook.Common
{
    // Kept by the hook so recreating a graphics engine or replacing its textures does not replay a title.
    internal sealed class SongTitleTimeline
    {
        private const double StartHold = 500;
        private const double EndHold = 300;
        private const double StaticHold = 250;
        private string currentKey;
        private double startedAt, travelTime;
        private bool moving, presented;
        internal bool AwaitingPresentation { get { return currentKey!=null && !presented; } }
        private static double Now { get { return Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency); } }

        internal int SourceOffset(ImageElement element, Overlay overlay)
        {
            double budget = -1;
            if (overlay != null && overlay.SongTitleDurationMilliseconds > 0)
                budget = overlay.SongTitleDeadlineUtcTicks == 0 ? overlay.SongTitleDurationMilliseconds :
                    Math.Max(0, (overlay.SongTitleDeadlineUtcTicks - DateTime.UtcNow.Ticks) / (double)TimeSpan.TicksPerMillisecond);
            // Older packets express the speed on the previous 70 px/s scale.
            double speed=overlay?.SongTitleScrollPixelsPerSecond ?? 0;
            if(speed<=0 && overlay?.SongTitleScrollSpeedPercent>0)
                speed=Overlay.LegacySongTitlePixelsPerSecond*Math.Min(Overlay.LegacyMaximumSongTitleSpeed,overlay.SongTitleScrollSpeedPercent)/100.0;
            return SourceOffset(element.SongTitleKey,element.SongTitleTravel,budget,Now,
                speed>0?(int)Math.Round(speed*100/Overlay.SongTitlePixelsPerSecond,MidpointRounding.AwayFromZero):0);
        }

        // A negative offset selects the pre-rendered static line with ellipsis.
        internal int SourceOffset(string key, int travel, double budget, double now, int speedPercent)
        {
            if (String.IsNullOrEmpty(key))
                return -1;
            // Timed cards use the same pace as permanent ones.
            int percent=speedPercent==0 ? Overlay.DefaultSongTitleSpeed :
                Math.Max(Overlay.MinimumSongTitleSpeed,Math.Min(Overlay.MaximumSongTitleSpeed,speedPercent));
            double duration=Math.Max(450,travel * 1000.0 / (Overlay.SongTitlePixelsPerSecond * percent / 100.0));
            if (!String.Equals(currentKey,key,StringComparison.Ordinal))
            {
                currentKey=key;
                presented=false;
                moving=travel>0 && (budget<0 || budget>=StartHold+EndHold+StaticHold+100);
            }
            if (!moving) return -1;
            if (travel<=0 || budget>=0 && budget<=StaticHold)
            {
                Finish();
                return -1;
            }
            if (!presented)
            {
                travelTime=duration;
                return 0;
            }
            double elapsed=now-startedAt;
            if (elapsed>=StartHold+travelTime+EndHold)
            {
                Finish();
                return -1;
            }
            // Keep the current position when the speed or viewport changes during a pass.
            if (duration!=travelTime)
            {
                if (elapsed>=StartHold+travelTime) elapsed+=duration-travelTime;
                else if (elapsed>StartHold) elapsed=StartHold+(elapsed-StartHold)*duration/travelTime;
                startedAt=now-elapsed;
                travelTime=duration;
            }
            double progress=Math.Max(0,Math.Min(1,(elapsed-StartHold)/travelTime));
            return (int)Math.Round(progress*travel);
        }

        internal void Presented(string key) { Presented(key,Now); }
        internal void Presented(string key,double now)
        {
            if (!AwaitingPresentation || currentKey!=key) return;
            presented=true;
            startedAt=now;
        }

        internal void Finish() { moving=false; }

        // Keep the key across visibility changes. Showing it again in the same session displays a static line.
        internal void Hide()
        {
            if (!presented) currentKey=null;
            Finish();
        }
    }
}

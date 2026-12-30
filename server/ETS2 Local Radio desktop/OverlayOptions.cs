using System;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using Capture.Hook.Common;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    [Flags]
    internal enum OverlayInformation
    {
        Name=1,Logo=2,Format=4,Location=8,Frequency=16,Callsign=32,Reception=64,Hd=128,Favourite=256,
        SongTitle=512,
        Default=Name|Logo|Format|Location|Frequency|Callsign|Reception|Hd|Favourite|SongTitle,
        All=Default,NameAndLogo=Name|Logo
    }

    // The sole persisted overlay options live in the existing settings.json.
    internal sealed class OverlayOptions
    {
        public string Mode="change", Position="legacy",Layout="wide";
        public int Size=100, MarginX=24, MarginY=24;
        // Thousandths of the gameplay surface, independent of resolution and DPI.
        internal const int PositionUnits=1000;
        public int PositionX=PositionUnits/2, PositionY=PositionUnits/4;
        internal bool LocalizeEts2Locations=true;
        internal bool LocalizeStationNames;
        public bool PositionChosen, SizeChosen;
        public bool ShowOnStationChange=true;
        public int DurationSeconds=5;
        public int SongTitleScrollSpeedPercent=Overlay.DefaultSongTitleSpeed;
        internal const string SongTitleSpeedKey="songTitleScrollPixelsPerSecond", LegacySongTitleSpeedKey="songTitleScrollSpeedPercent";
        internal double SongTitleScrollPixelsPerSecond=>SongTitleScrollSpeedPercent*Overlay.SongTitlePixelsPerSecond/100.0;
        internal const int MaximumInfoRow=10, MinimumInfoScale=50, MaximumInfoScale=200;
        internal struct InfoPlacement
        {
            internal OverlayInformation Field;
            internal int Row, Scale;
            internal InfoPlacement(OverlayInformation field,int row,int scale=100) {Field=field;Row=row;Scale=scale;}
        }

        // The layout is sorted by row. The list order controls left-to-right placement within a row.
        // Row zero is the dedicated side logo; unoccupied rows collapse in the renderer.
        private static readonly InfoPlacement[] DefaultInformation={
            new InfoPlacement(OverlayInformation.Name,1),new InfoPlacement(OverlayInformation.SongTitle,2),
            new InfoPlacement(OverlayInformation.Format,3),new InfoPlacement(OverlayInformation.Location,4),
            new InfoPlacement(OverlayInformation.Frequency,4),new InfoPlacement(OverlayInformation.Callsign,4),
            new InfoPlacement(OverlayInformation.Favourite,4),new InfoPlacement(OverlayInformation.Reception,4),
            new InfoPlacement(OverlayInformation.Hd,4),new InfoPlacement(OverlayInformation.Logo,0)
        };
        internal List<InfoPlacement> Information=new List<InfoPlacement>(DefaultInformation);

        internal JObject ToJson()
        {
            var fields=new JArray();
            foreach(var field in Information)
                fields.Add(new JObject { ["field"]=field.Field.ToString(), ["row"]=field.Row, ["scale"]=field.Scale });
            return JObject.FromObject(new {mode=Mode,position=Position,positionX=PositionX,positionY=PositionY,layout=Layout,
                informationMask=InformationMask,informationLayout=fields,size=Size,marginX=MarginX,marginY=MarginY,
                positionChosen=PositionChosen,sizeChosen=SizeChosen,showOnStationChange=ShowOnStationChange,durationSeconds=DurationSeconds,
                songTitleScrollPixelsPerSecond=SongTitleScrollPixelsPerSecond});
        }
        internal string ConfigurationKey {get{return ToJson().ToString(Newtonsoft.Json.Formatting.None)+"|"+LocalizeEts2Locations+"|"+LocalizeStationNames;}}
        public int InformationMask=(int)OverlayInformation.Default;
        internal bool Shows(OverlayInformation field){return (InformationMask&(int)field)!=0;}
        internal static bool IsLogoIndicator(OverlayInformation field)
        {return field==OverlayInformation.Favourite || field==OverlayInformation.Reception || field==OverlayInformation.Hd;}
        // Reset only the settings exposed by the information dialog.
        internal void ResetInformation()
        {
            var defaults=new OverlayOptions();
            InformationMask=defaults.InformationMask;
            Information=defaults.Information;
            SongTitleScrollSpeedPercent=defaults.SongTitleScrollSpeedPercent;
        }
        internal OverlayOptions Copy()
        {
            var value=(OverlayOptions)MemberwiseClone();
            value.Information=new List<InfoPlacement>(Information);
            return value;
        }
        internal InfoPlacement PlacementFor(OverlayInformation field)
        {return Information.Find(item=>item.Field==field);}
        internal void SetPlacement(OverlayInformation field,int row,int scale)
        {
            int index=Information.FindIndex(item=>item.Field==field);
            Information[index]=new InfoPlacement(field,row,scale);
        }
        internal bool MoveInformation(OverlayInformation field,OverlayInformation anchor,bool after)
        {
            // Reorder numbered fields while keeping each row's existing number of slots.
            var slots=Information.Select((placement,index)=>new {placement,index})
                .Where(slot=>slot.placement.Row>0 && !IsLogoIndicator(slot.placement.Field))
                .OrderBy(slot=>slot.placement.Row).ToArray();
            var order=slots.Select(slot=>slot.placement).ToList();
            int source=order.FindIndex(item=>item.Field==field),target=order.FindIndex(item=>item.Field==anchor);
            if(source<0 || target<0 || source==target)return false;
            int destination=target+(after?1:0)-(source<target?1:0);
            if(destination==source)return false;
            var moving=order[source];
            order.RemoveAt(source);order.Insert(destination,moving);
            for(int i=0;i<slots.Length;i++)
                Information[slots[i].index]=new InfoPlacement(order[i].Field,slots[i].placement.Row,order[i].Scale);
            return true;
        }

        private static int InfoNumber(JToken token,int fallback)
        {
            int result;
            return token?.Type==JTokenType.Integer && Int32.TryParse(token.ToString(),NumberStyles.Integer,CultureInfo.InvariantCulture,out result)
                ?result:fallback;
        }
        private void ReadInformation(JObject obj)
        {
            if(obj["informationLayout"] is JArray layout)
            {
                Information.Clear();
                foreach(var field in layout.OfType<JObject>())
                {
                    var match=Array.Find(DefaultInformation,p=>p.Field.ToString()==(string)(field["field"] as JValue));
                    if(match.Field==0 || Information.Exists(p=>p.Field==match.Field))continue;
                    int row=InfoNumber(field["row"],match.Row),scale=InfoNumber(field["scale"],match.Scale);
                    Information.Add(new InfoPlacement(match.Field,Math.Max(match.Field==OverlayInformation.Logo?0:1,Math.Min(MaximumInfoRow,row)),
                        Math.Max(MinimumInfoScale,Math.Min(MaximumInfoScale,scale))));
                }
                foreach(var field in DefaultInformation)
                    if(!Information.Exists(p=>p.Field==field.Field))Information.Add(field);
                return;
            }
            // Preserve an explicitly chosen format position when opening an old profile.
            string shape=Layout=="compact" || Layout=="slim"?Layout:"wide";
            string legacy=(string)((obj["formatPositions"] as JObject)?[shape] as JValue) ?? (string)(obj["formatPosition"] as JValue);
            if(legacy=="details")SetPlacement(OverlayInformation.Format,5,100);
            if(legacy=="logo" && shape=="compact")
            {
                SetPlacement(OverlayInformation.Logo,3,100);
                SetPlacement(OverlayInformation.Format,4,100);
                foreach(var field in DefaultInformation)
                    if(field.Row==4)SetPlacement(field.Field,5,100);
            }
        }
        internal void Validate()
        {
            if(Mode!="change" && Mode!="permanent" && Mode!="off")Mode="change";
            if(Position!="custom" && Position!="legacy" && Position!="top-left" && Position!="top-center" && Position!="top-right" && Position!="bottom-left" && Position!="bottom-center" && Position!="bottom-right")Position="legacy";
            PositionX=Math.Max(0,Math.Min(PositionUnits,PositionX));
            PositionY=Math.Max(0,Math.Min(PositionUnits,PositionY));
            Size=Math.Max(25,Math.Min(200,Size));DurationSeconds=Math.Max(2,Math.Min(15,DurationSeconds));
            SongTitleScrollSpeedPercent=Math.Max(Overlay.MinimumSongTitleSpeed,Math.Min(Overlay.MaximumSongTitleSpeed,SongTitleScrollSpeedPercent));
            if(Layout!="wide" && Layout!="compact" && Layout!="slim")Layout="wide";
            InformationMask&=(int)OverlayInformation.All;
            if(InformationMask==0)InformationMask=(int)OverlayInformation.Name;
            MarginX=Math.Max(0,Math.Min(512,MarginX));MarginY=Math.Max(0,Math.Min(512,MarginY));
        }
        internal static OverlayOptions Read(JToken token,bool legacyEnabled)
        {
            var value=new OverlayOptions {Mode=legacyEnabled?"change":"off"};
            var obj=token as JObject;if(obj==null)return value;
            Func<string,string,string> text=(k,f)=>obj[k]!=null && obj[k].Type==JTokenType.String?(string)obj[k]:f;
            Func<string,int,int> number=(k,f)=>{int parsed;return obj[k]!=null && obj[k].Type==JTokenType.Integer && Int32.TryParse(obj[k].ToString(),NumberStyles.Integer,CultureInfo.InvariantCulture,out parsed)?parsed:f;};
            value.Mode=text("mode",value.Mode);value.Position=text("position",value.Position);
            value.PositionX=number("positionX",value.PositionX);
            value.PositionY=number("positionY",value.PositionY);
            value.Layout=text("layout","wide");
            // Apply the new default only when a profile has no saved visibility selection.
            value.InformationMask=number("informationMask",(int)OverlayInformation.Default);
            if(value.Mode!="change" && value.Mode!="permanent" && value.Mode!="off")value.Mode=legacyEnabled?"change":"off";
            value.Size=number("size",100);value.MarginX=number("marginX",24);value.MarginY=number("marginY",24);
            value.PositionChosen=obj["positionChosen"]!=null && obj["positionChosen"].Type==JTokenType.Boolean && (bool)obj["positionChosen"];
            value.SizeChosen=obj["sizeChosen"]!=null && obj["sizeChosen"].Type==JTokenType.Boolean && (bool)obj["sizeChosen"];
            value.ReadInformation(obj);
            value.ShowOnStationChange=obj["showOnStationChange"]==null || obj["showOnStationChange"].Type!=JTokenType.Boolean || (bool)obj["showOnStationChange"];
            value.DurationSeconds=number("durationSeconds",5);
            double speed;
            var storedSpeed=obj[SongTitleSpeedKey];
            if(storedSpeed!=null&&(storedSpeed.Type==JTokenType.Integer||storedSpeed.Type==JTokenType.Float) &&
                Double.TryParse(storedSpeed.ToString(Newtonsoft.Json.Formatting.None),NumberStyles.Float,CultureInfo.InvariantCulture,out speed) &&
                !Double.IsNaN(speed) && !Double.IsInfinity(speed))
                value.SongTitleScrollSpeedPercent=(int)Math.Round(Math.Max(Overlay.MinimumSongTitleSpeed,
                    Math.Min(Overlay.MaximumSongTitleSpeed,speed*100/Overlay.SongTitlePixelsPerSecond)),MidpointRounding.AwayFromZero);
            else
            {
                int legacySpeed=number(LegacySongTitleSpeedKey,0);
                if(legacySpeed>0)
                {
                    // Convert the old percentage once, then save an absolute speed for later profiles.
                    legacySpeed=Math.Max(Overlay.MinimumSongTitleSpeed,Math.Min(Overlay.LegacyMaximumSongTitleSpeed,legacySpeed));
                    value.SongTitleScrollSpeedPercent=(int)Math.Round(legacySpeed*(double)Overlay.LegacySongTitlePixelsPerSecond/
                        Overlay.SongTitlePixelsPerSecond,MidpointRounding.AwayFromZero);
                }
            }
            value.Validate();return value;
        }
        internal string Key {get{return Position+"|"+PositionX+"|"+PositionY+"|"+Size+"|"+MarginX+"|"+MarginY+"|"+Layout+"|"+InformationMask+"|"+String.Join(",",Information.Select(item=>(int)item.Field+":"+item.Row+":"+item.Scale))+"|"+LocalizeEts2Locations+"|"+LocalizeStationNames;}}
    }

    // Session-only visibility policy. Browser state never owns this latch.
    internal sealed class OverlayVisibility
    {
        private readonly Dictionary<string,long> stationSelections=new Dictionary<string,long>(StringComparer.Ordinal);
        internal bool Suppressed {get;private set;}
        internal bool Temporary {get;private set;}
        // Keep the last revision per player, including after switching between WebView2 and the browser.
        internal bool TakeStationSelection(string source,long revision)
        {
            if(String.IsNullOrEmpty(source) || revision<=0)return false;
            if(stationSelections.TryGetValue(source,out long previous) && revision<=previous)return false;
            stationSelections[source]=revision;
            return true;
        }
        internal void StationChanged(OverlayOptions options,bool changed,bool ready)
        {if(options.Mode=="permanent" && Suppressed && options.ShowOnStationChange && changed && ready)Temporary=true;}
        internal void EndTemporary(){Temporary=false;}
        internal bool Allowed(OverlayOptions options,bool ready)
        {return options.Mode!="off" && (options.Mode!="permanent" || !Suppressed || Temporary) && ready;}
        internal bool Toggle(OverlayOptions options,bool currentlyVisible)
        {
            if(options.Mode=="off")return false;
            // In timed mode, hide only the current card. The next tune still opens a new one.
            Suppressed=options.Mode=="permanent" && currentlyVisible;Temporary=false;
            return !currentlyVisible;
        }
        internal bool Timed(OverlayOptions options){return options.Mode=="change" || Temporary;}
    }

    // Shared by preview and in-game placement. Inputs/outputs are actual render-surface pixels.
    internal struct OverlayPlacement
    {
        internal int X,Y,Width,Height;
        internal float Scale;
        internal static OverlayPlacement FromImage(OverlayOptions options,int surfaceWidth,int surfaceHeight,float dpi,int width,int height)
        {
            int spaceX=Math.Max(0,surfaceWidth-width),spaceY=Math.Max(0,surfaceHeight-height);
            int x,y;
            if(options.Position=="custom")
            {
                x=(int)Math.Round(surfaceWidth*(options.PositionX/(double)OverlayOptions.PositionUnits)-width/2.0);
                y=(int)Math.Round(surfaceHeight*(options.PositionY/(double)OverlayOptions.PositionUnits)-height/2.0);
            }
            else
            {
                bool centered=options.Position=="legacy" || options.Position.EndsWith("-center",StringComparison.Ordinal);
                int mx=centered?0:Math.Min((int)Math.Round(options.MarginX*dpi),spaceX/2);
                int my=options.Position=="legacy"?0:Math.Min((int)Math.Round(options.MarginY*dpi),spaceY/2);
                x=centered?spaceX/2:options.Position.EndsWith("right",StringComparison.Ordinal)?spaceX-mx:mx;
                y=options.Position=="legacy"?surfaceHeight/4:options.Position.StartsWith("bottom",StringComparison.Ordinal)?spaceY-my:my;
            }
            return new OverlayPlacement {X=Math.Max(0,Math.Min(spaceX,x)),Y=Math.Max(0,Math.Min(spaceY,y)),Width=width,Height=height,Scale=1};
        }
        internal static OverlayPlacement Calculate(OverlayOptions options,int surfaceWidth,int surfaceHeight,float dpi,int logicalHeight,int logicalWidth=860)
        {
            surfaceWidth=Math.Max(1,surfaceWidth);surfaceHeight=Math.Max(1,surfaceHeight);
            if(Single.IsNaN(dpi) || Single.IsInfinity(dpi) || dpi<.5f || dpi>4f)dpi=1f;
            float scale=options.Size/100f;
            // Preserve the historical 1:1 bitmap at 100%; DPI applies to logical edge margins.
            // Reduce margins first. Retain up to a small edge guard only when it fits.
            bool centered=options.Position=="legacy" || options.Position.EndsWith("-center",StringComparison.Ordinal);
            int mx=centered || options.Position=="custom"?0:(int)Math.Round(options.MarginX*dpi);
            int my=options.Position=="legacy" || options.Position=="custom"?0:(int)Math.Round(options.MarginY*dpi);
            mx=Math.Min(mx,Math.Max(0,(int)Math.Floor((surfaceWidth-logicalWidth*scale)/2)));
            my=Math.Min(my,Math.Max(0,(int)Math.Floor((surfaceHeight-logicalHeight*scale)/2)));
            scale=Math.Min(scale,Math.Min((surfaceWidth-2*mx)/(float)Math.Max(1,logicalWidth),(surfaceHeight-2*my)/(float)Math.Max(1,logicalHeight)));
            scale=Math.Max(.001f,scale);
            int width=Math.Min(surfaceWidth,(int)Math.Ceiling(logicalWidth*scale)),height=Math.Min(surfaceHeight,(int)Math.Ceiling(logicalHeight*scale));
            var placement=FromImage(options,surfaceWidth,surfaceHeight,dpi,width,height);
            placement.Scale=scale;
            return placement;
        }
    }
}

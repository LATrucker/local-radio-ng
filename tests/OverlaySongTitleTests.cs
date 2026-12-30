// Run beside disposable copies of LocalRadioNG.exe, Capture.dll and their runtime libraries.
using System;
using System.Drawing;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Capture.Hook.Common;
using Newtonsoft.Json.Linq;

internal static class OverlaySongTitleTests
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly Assembly Radio = Assembly.LoadFrom("LocalRadioNG.exe");
    private static readonly Type Options = TypeOf("OverlayOptions"), Design = TypeOf("OverlayDesign"), State = TypeOf("OverlayState");
    private static readonly Type Timeline = typeof(ImageElement).Assembly.GetType("Capture.Hook.Common.SongTitleTimeline",true);
    private const int Default = 511, SongTitle = 512;
    private const string Short = "Artist – Song";
    private const string Long = "Artist – This deliberately long song title travels across the card for a single pass so the final words become visible · End of title";

    private static void Main(string[] args)
    {
        if (!File.Exists(".overlay-test-only")) throw new InvalidOperationException("Use a disposable test directory.");
        CheckProfiles();
        CheckLayout();
        CheckPendingSongTitleLayout();
        CheckInformationLayout();
        CheckDragOrderAndLocalizedNames();
        CheckOverlayPlaybackSource();
        CheckInitialWorldOverlay();
        CheckLogoIndicators();
        CheckBlockWidth();
        CheckTimeline();
        CheckIncompleteIcyMetadata();
        CheckTritonNowPlaying();
        CheckOggMetadata();
        if (args.Length != 0) CheckIcy(args[0]);
        if (args.Length > 1) RecordPreview(args[1]);
        Console.WriteLine("Overlay song title checks passed.");
    }

    private static void CheckBlockWidth()
    {
        var state=Sample("Example Artist – Song");
        Set(state,"primaryName","Example Radio");
        Set(state,"locationPrimary","Seattle Metro, WA");
        Set(state,"formatPrimary","Dance and Electronic");
        Set(state,"isFavourite",true);
        var options=Call(Options,"Read",null,JObject.Parse(@"{layout:'compact',informationMask:1023,informationLayout:[
            {field:'Name',row:1},{field:'Format',row:1},{field:'SongTitle',row:1},{field:'Location',row:1},
            {field:'Frequency',row:1},{field:'Callsign',row:1}
        ]}"),true);
        using(var probe=new Bitmap(1,1))
        using(var graphics=Graphics.FromImage(probe))
        using(var logo=new Bitmap(60,60))
        {
            var card=Call(Design,"MeasureCard",null,graphics,state,options,logo);
            float width=Get<int>(card,"Width");
            var name=Item(card,"Name");var callsign=Item(card,"Callsign");
            Check(width>600 && width<=1500,"Block grows beyond its minimum when a configured row needs more room");
            Check(Math.Abs(Get<float>(name,"Y")+Get<float>(name,"Baseline")-
                Get<float>(callsign,"Y")-Get<float>(callsign,"Baseline"))<.01f,
                "All configured fields fit on the same baseline at card width "+width+": "+String.Join(", ",Items(card).Select(item=>
                    Get<object>(item,"Field")+"@"+Get<float>(item,"Y")+" ("+Get<float>(item,"Width")+")")));
            Check(Get<float>(callsign,"X")+Get<float>(callsign,"Width")<Get<RectangleF>(card,"LogoBounds").Left,
                "Additional width keeps the text clear of the logo");
        }
        Console.WriteLine("OK Block grows to keep a complete information row together");
    }

    private static void CheckOverlayPlaybackSource()
    {
        var current=Sample(Short);Set(current,"sourceId","embedded");Set(current,"playbackStartedAt",200L);
        var other=Sample(Short);Set(other,"sourceId","browser");Set(other,"playbackStartedAt",0L);
        bool Accept(bool recent=true)=>(bool)Call(Design,"ShouldAcceptSource",null,current,other,recent);
        Check(!Accept(),"An idle browser cannot overwrite the playing station");
        Set(other,"playbackStartedAt",150L);
        Check(!Accept(),"An older playback session cannot steal the overlay");
        Check(Accept(false),"A playing browser can take over after the old source disappears");
        Set(other,"playbackStartedAt",250L);
        Check(Accept(),"A more recent session owns the overlay");
        Set(other,"sourceId","embedded");Set(other,"playbackStartedAt",0L);
        Check(Accept(),"The active publisher can report that playback stopped");
        Console.WriteLine("OK inactive and stale players cannot replace active overlay metadata");
    }

    private static void CheckInitialWorldOverlay()
    {
        var runningGame=TypeOf("Main").GetField("currentGame",Flags);
        var visible=Design.GetField("visibleWanted",Flags);
        var deadline=Design.GetField("showUntil",Flags);
        lock(Design.GetField("Gate",Flags).GetValue(null))
        {
            foreach(var game in new[]{"ats","ets2"})
            {
                runningGame.SetValue(null,game);
                var options=New(Options);
                Set(options,"Mode","change");
                Design.GetField("options",Flags).SetValue(null,options);
                Design.GetField("optionsGame",Flags).SetValue(null,game);
                Call(Design,"SimulatorChanged",null,game);

                void Publish(string station,bool worldReady=true,string source="embedded",long playback=0,long selection=0,string world="0")
                {
                    var state=Sample("");
                    Set(state,"game",game);Set(state,"mode","station");Set(state,"stationId",station);
                    Set(state,"worldReady",worldReady);Set(state,"sourceId",source+game);
                    Set(state,"worldEpoch",source+":"+world);
                    Set(state,"playbackStartedAt",playback);Set(state,"stationSelection",selection);
                    if(station=="" || station.StartsWith("gap:",StringComparison.Ordinal))Set(state,"status","no-signal");
                    Call(Design,"Accept",null,state);
                }

                Publish("",worldReady:false);
                Publish("");
                Check(!(bool)visible.GetValue(null),game+": wait for the first displayable card");
                Publish("first station");
                Check((bool)visible.GetValue(null),game+": show the first station before audio starts");

                DateTime expires=DateTime.UtcNow.AddSeconds(5);
                Design.GetField("displayStarted",Flags).SetValue(null,true);
                deadline.SetValue(null,expires);
                string gap=game=="ats"?"gap:FM":"gap:ets2";
                Publish(gap);
                Publish("first station",playback:1);
                Check(expires.Equals(deadline.GetValue(null)),game+": keep the deadline through signal loss and recovery");

                void Expire()
                {
                    Design.GetField("displayStarted",Flags).SetValue(null,true);
                    deadline.SetValue(null,DateTime.UtcNow.AddSeconds(-1));
                    Call(Design,"CheckExpiry",null,new object[]{null});
                }

                Expire();
                Publish("first station",source:"browser",playback:2);
                Check(!(bool)visible.GetValue(null),game+": switching player cannot reopen the expired overlay");
                Publish("second station",source:"browser",playback:3,selection:1);
                Check((bool)visible.GetValue(null),game+": a manual tune can still reopen the overlay");

                Call(Design,"Toggle",null);
                Check(!(bool)visible.GetValue(null),game+": manual toggle hides this timed card");
                Publish("second station",source:"browser",playback:3,selection:1);
                Check(!(bool)visible.GetValue(null),game+": replaying the old tune keeps the card hidden");
                Publish(game=="ats"?"AM station":"third station",source:"browser",selection:2);
                Check((bool)visible.GetValue(null),game+": the next manual tune shows even after a toggle");
                if(game=="ats")
                {
                    Call(Design,"Toggle",null);
                    Publish("gap:FM",source:"browser",selection:3);
                    Check((bool)visible.GetValue(null),"ATS: a manual band change with no signal shows a card");
                }

                Expire();
                Publish("",worldReady:false,source:"browser");
                Publish("",source:"browser",world:"1");
                Check(!(bool)visible.GetValue(null),game+": portal waits for a displayable card");
                Publish("Event Radio",source:"browser",world:"1");
                Check((bool)visible.GetValue(null),game+": the overlay shows on portal entry without a manual tune");
                Expire();
                Publish("Event Radio",source:"browser",world:"1");
                Check(!(bool)visible.GetValue(null),game+": a portal does not rearm on a heartbeat in the same world");
                Publish("Home Radio",source:"browser",world:"2");
                Check((bool)visible.GetValue(null),game+": the overlay shows on returning through the portal");

                Publish("",worldReady:false,source:"browser",world:"2");
                Call(Design,"SimulatorChanged",null,"none");
                Call(Design,"SimulatorChanged",null,game);
                Publish(gap,source:"browser");
                Check((bool)visible.GetValue(null),game+": a new simulator run can start with a reception gap");
                Publish("",worldReady:false,source:"browser");
            }
            runningGame.SetValue(null,"none");
            Call(Design,"SimulatorChanged",null,"none");
        }
        Console.WriteLine("OK first world card, expiry, portal entry and exit, manual toggle, band changes and simulator restarts");
    }

    private static void CheckDragOrderAndLocalizedNames()
    {
        var options=New(Options);
        var fields=Radio.GetType("ETS2_Local_Radio_server.OverlayInformation",true);
        object field(string name)=>Enum.Parse(fields,name);
        Check((bool)Call(Options,"MoveInformation",options,field("Name"),field("Frequency"),true),"Move a field across rows");
        Check(!(bool)Call(Options,"MoveInformation",options,field("Hd"),field("SongTitle"),false),"The logo's status indicators stay attached");
        Check(!(bool)Call(Options,"MoveInformation",options,field("Logo"),field("SongTitle"),false),"The side logo keeps its dedicated slot");
        var state=Sample(Short);
        Set(state,"primaryName","Радио Тест");Set(state,"localizedName","Радио Тест (Radio Test)");
        using(var probe=new Bitmap(1,1))
        using(var graphics=Graphics.FromImage(probe))
        {
            var card=Call(Design,"MeasureCard",null,graphics,state,options,null);
            var name=Item(card,"Name");var freq=Item(card,"Frequency");
            Check(Get<float>(name,"X")>Get<float>(freq,"X"),"The moved name follows the frequency on its row");
            Check(Get<string>(name,"Text")=="Радио Тест","Existing profiles show the original name");
            Set(options,"LocalizeStationNames",true);
            name=Item(Call(Design,"MeasureCard",null,graphics,state,options,null),"Name");
            Check(Get<string>(name,"Text")=="Радио Тест (Radio Test)","The opt-in renders the supplied localized name");
            Set(state,"localizedName",null);
            name=Item(Call(Design,"MeasureCard",null,graphics,state,options,null),"Name");
            Check(Get<string>(name,"Text")=="Радио Тест","Missing translations fall back to the original name");
        }
        Console.WriteLine("OK drag order, fixed logo indicators and optional station-name localization");
    }

    private static void CheckProfiles()
    {
        Call(TypeOf("NgData"),"MigrateProgramData",null);
        var defaults=New(Options);
        Check(Get<int>(defaults,"InformationMask")== (Default|SongTitle),"Fresh profile starts with titles");
        Check(Get<int>(Call(Options,"Read",null,new JObject(),true),"InformationMask")== (Default|SongTitle),"A missing visibility setting enables titles");
        var old=Call(Options,"Read",null,JObject.Parse("{informationMask:511}"),true);
        Check(Get<int>(old,"InformationMask")==Default,"Existing profile keeps old bits");
        Check(Get<int>(old,"SongTitleScrollSpeedPercent")==100,"An older profile without a saved speed starts at the new 100%");
        Check(Get<int>(Call(Options,"Read",null,JObject.Parse("{songTitleScrollSpeedPercent:80}"),true),"SongTitleScrollSpeedPercent")==100,
            "The former 80% pace is now 100%");
        Check(Get<int>(Call(Options,"Read",null,JObject.Parse("{songTitleScrollSpeedPercent:150}"),true),"SongTitleScrollSpeedPercent")==188,
            "Migration preserves the previous upper speed to the nearest percent");
        Check(Get<int>(Call(Options,"Read",null,JObject.Parse("{songTitleScrollPixelsPerSecond:10}"),true),"SongTitleScrollSpeedPercent")==50,"Saved speed is clamped at the lower end");
        Check(Get<int>(Call(Options,"Read",null,JObject.Parse("{songTitleScrollPixelsPerSecond:200}"),true),"SongTitleScrollSpeedPercent")==190,"Saved speed is clamped at the upper end");
        var settings=TypeOf("Settings");
        Set(defaults,"SongTitleScrollSpeedPercent",80);
        Call(settings,"SetOverlayOptions",null,"shared",defaults);
        Call(settings,"SaveOverlayOptions",null);
        Call(settings,"Load",null);
        foreach (string game in new[]{"ats","ets2"})
        {
            var shared=Call(settings,"OptionsForGame",null,game);
            Check(Get<int>(shared,"InformationMask")== (Default|SongTitle), "Shared title for " + game);
            Check(Get<int>(shared,"SongTitleScrollSpeedPercent")==80,"Shared speed for " + game);
        }
        Call(settings,"SetSeparateOverlayProfiles",null,true);
        Call(settings,"SetOverlayOptions",null,"ats",OptionsFor("slim","details",Default));
        var etsOptions=OptionsFor("compact","logo",Default|SongTitle);
        Set(etsOptions,"SongTitleScrollSpeedPercent",140);
        Call(settings,"SetOverlayOptions",null,"ets2",etsOptions);
        Call(settings,"SaveOverlayOptions",null);
        Call(settings,"Load",null);
        Check(Get<int>(Call(settings,"OptionsForGame",null,"ats"),"InformationMask")==Default,"ATS saved independently");
        var ets=Call(settings,"OptionsForGame",null,"ets2");
        Check(Get<int>(ets,"InformationMask")== (Default|SongTitle),"ETS2 title survives a reload");
        Check(Get<int>(ets,"SongTitleScrollSpeedPercent")==140 &&
            Get<int>(Call(settings,"OptionsForGame",null,"ats"),"SongTitleScrollSpeedPercent")==100,"Both game profiles retain independent speeds");
        var artworkKey=Options.GetProperty("Key",Flags);
        var configKey=Options.GetProperty("ConfigurationKey",Flags);
        var originalArt=(string)artworkKey.GetValue(ets);
        var originalConfig=(string)configKey.GetValue(ets);
        Set(ets,"SongTitleScrollSpeedPercent",120);
        Check((string)artworkKey.GetValue(ets)==originalArt && (string)configKey.GetValue(ets)!=originalConfig,
            "A speed change sends controls and reuses artwork");
        Call(Options,"ResetInformation",ets);
        Check(Get<int>(ets,"InformationMask")== (Default|SongTitle) && Get<int>(ets,"SongTitleScrollSpeedPercent")==100 &&
            Get<string>(ets,"Layout")=="compact","Reset restores title visibility and speed while preserving layout");
        // A nested legacy placement must be read before the shared layout can supply inherited values.
        File.WriteAllText(Path.Combine("settings","settings.json"),
            "{overlayOptions:{separateGames:true,songTitleScrollSpeedPercent:80,games:{ats:{layout:'slim',formatPosition:'details',songTitleScrollSpeedPercent:100},ets2:{layout:'compact'}}}}");
        Call(settings,"Load",null);
        var ats=Call(settings,"OptionsForGame",null,"ats");
        Check(Get<int>(ats,"SongTitleScrollSpeedPercent")==125,"Legacy per-game speed overrides the migrated shared speed");
        Check(Get<int>(Call(settings,"OptionsForGame",null,"ets2"),"SongTitleScrollSpeedPercent")==100,"A missing per-game speed inherits the migrated shared speed");
        var information=(JArray)((JObject)Call(Options,"ToJson",ats))["informationLayout"];
        Check((int)information.Single(item=>(string)item["field"]=="Format")["row"]==5,"Older ATS placement survives shared layout inheritance");
        Call(Options,"ResetInformation",ats);
        Call(settings,"SetOverlayOptions",null,"ats",ats);
        Call(settings,"SaveOverlayOptions",null);
        Call(settings,"SaveOverlayOptions",null);
        var saved=JObject.Parse(File.ReadAllText(Path.Combine("settings","settings.json")));
        Check(((JArray)saved["overlayOptions"]["games"]["ats"]["informationLayout"]).Count==10,"Repeated saves replace ordered layout entries");
        Console.WriteLine("OK title defaults, saved visibility, speed validation, reset and profile persistence");
    }

    private static void CheckLayout()
    {
        using(var measuring=new Bitmap(1,1))
        using(var g=Graphics.FromImage(measuring))
        {
            g.PageUnit=GraphicsUnit.Pixel;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var state=Sample(Long);
            foreach(string shape in new[]{"wide","compact","slim"})
            foreach(string position in shape=="compact"?new[]{"name","logo","details","auto"}:new[]{"name","details","auto"})
            foreach(int mask in new[]{Default|SongTitle, (Default & ~1)|SongTitle, SongTitle})
            {
                var options=OptionsFor(shape,position,mask);
                var measuredCard=Call(Design,"MeasureCard",null,g,state,options,null);
                var song=Item(measuredCard,"SongTitle");
                float songY=Get<float>(song,"Y"),songEnd=songY+Get<float>(song,"Height");
                Check(songEnd>songY && songEnd<Get<int>(measuredCard,"Height"),"Title fits the card");
                if ((mask&1)==0) Check(song==Items(measuredCard).First(),"Song takes first position if name is hidden");
                else
                {
                    var name=Item(measuredCard,"Name");
                    Check(songY>=Get<float>(name,"Y")+Get<float>(name,"Height"),"Title follows station name");
                }
                if ((mask&4)!=0) Check(songEnd<=Get<float>(Item(measuredCard,"Format"),"Y"),"Title remains above the format slot");
                if ((mask&8)!=0) Check(songEnd<=Get<float>(Item(measuredCard,"Location"),"Y"),"Title remains above details");
                if (shape=="compact" && (mask&2)!=0 && position=="logo")
                {
                    var logo=Item(measuredCard,"Logo");
                    Check(songEnd<=Get<float>(logo,"Y") && Get<float>(Item(measuredCard,"Format"),"Y")>=Get<float>(logo,"Y")+Get<float>(logo,"Height"),"Legacy format stays under logo");
                }
                if(position=="details" && (mask&4)!=0)Check(Get<float>(Item(measuredCard,"Location"),"Y")<Get<float>(Item(measuredCard,"Format"),"Y"),"Legacy format stays below details");
            }
            var disabled=OptionsFor("wide","name",Default);
            var enabled=OptionsFor("wide","name",Default|SongTitle);
            Check(Item(Call(Design,"MeasureCard",null,g,state,disabled,null),"SongTitle")==null,"Disabled row collapses");
            Check(Get<string>(Item(Call(Design,"MeasureCard",null,g,Sample(""),enabled,null),"SongTitle"),"Text")=="","The enabled row reserves space while the song title is empty");
            var stopped=Sample(Long); Set(stopped,"status","hidden");
            Check(Get<string>(Item(Call(Design,"MeasureCard",null,g,stopped,enabled,null),"SongTitle"),"Text")=="","The enabled row has no stale title during inactive playback");
            Check(Equals(Call(Design,"ImageSignature",null,state,disabled),Call(Design,"ImageSignature",null,Sample(Short),disabled)),
                "Changing titles does not affect disabled artwork");
            Check(!Equals(Call(Design,"ImageSignature",null,state,enabled),Call(Design,"ImageSignature",null,Sample(Short),enabled)),
                "Changing titles invalidates enabled artwork");
        }
        var wide=OptionsFor("wide","name",Default|SongTitle);
        var first=Render(Long,wide,false,null,out var card);
        var same=Render(Long,wide,false,first,out _);
        var vr=Render(Long,wide,true,null,out _);
        var shortTitle=Render(Short,wide,false,null,out _);
        Check(ReferenceEquals(Get<byte[]>(first,"ScrollPng"),Get<byte[]>(same,"ScrollPng")),"Renderer reuses encoded song artwork");
        Check(Get<byte[]>(shortTitle,"ScrollPng")==null && Get<int>(shortTitle,"Travel")==0,"Short text has no scroll texture");
        var bounds=Get<Rectangle>(first,"Bounds");
        Check(Get<Rectangle>(vr,"Bounds").Y==card.Height-bounds.Bottom,"VR title aligns with vertically flipped card");
        using (var strip=Image.FromStream(new MemoryStream(Get<byte[]>(first,"ScrollPng"))))
            Check(strip.Width-bounds.Width==Get<int>(first,"Travel") && strip.Height==bounds.Height,"Scroll ranges have exact viewport dimensions");
        Console.WriteLine("OK measured layout, per-profile row visibility, cached artwork, clipping dimensions and VR placement");
    }

    private static void CheckPendingSongTitleLayout()
    {
        using(var probe=new Bitmap(1,1))
        using(var graphics=Graphics.FromImage(probe))
        foreach(string shape in new[]{"wide","compact","slim"})
        foreach(int row in new[]{2,4})
        {
            var options=Call(Options,"Read",null,JObject.Parse($@"{{layout:'{shape}',informationMask:1023,
                informationLayout:[{{field:'SongTitle',row:{row},scale:115}}]}}"),true);
            var pending=Call(Design,"MeasureCard",null,graphics,Sample(""),options,null);
            var following=Call(Design,"MeasureCard",null,graphics,Sample(Long),options,null);
            Check(Get<int>(pending,"Width")==Get<int>(following,"Width") && Get<int>(pending,"Height")==Get<int>(following,"Height"),
                "Incoming titles leave the card size fixed in "+shape);
            var waiting=Item(pending,"SongTitle");var loaded=Item(following,"SongTitle");
            Check(Get<float>(waiting,"Width")==Get<float>(loaded,"Width") && Get<float>(waiting,"Y")==Get<float>(loaded,"Y"),
                "The viewport for the upcoming title is placed before metadata arrives");
            Check(Get<float>(Item(pending,"Callsign"),"Y")==Get<float>(Item(following,"Callsign"),"Y"),
                "The title arriving cannot move the callsign row");
            Check(Render("",options,false,null,out _)==null,"An empty slot does not create an animation texture");
        }
        Console.WriteLine("OK reserved live title viewport keeps all three overlay shapes stable");
    }

    private static void CheckInformationLayout()
    {
        var defaults=New(Options);
        var state=Sample(Long);
        using(var probe=new Bitmap(1,1))
        using(var g=Graphics.FromImage(probe))
        {
            var layout=Call(Design,"MeasureCard",null,g,state,defaults,null);
            var name=Item(layout,"Name");var format=Item(layout,"Format");var city=Item(layout,"Location");
            var frequency=Item(layout,"Frequency");var call=Item(layout,"Callsign");
            Check(Get<float>(name,"X")==Get<float>(format,"X") && Get<float>(format,"X")==Get<float>(city,"X"),"Default rows share the left edge");
            Check(Get<float>(name,"Y")<Get<float>(format,"Y") && Get<float>(format,"Y")<Get<float>(city,"Y"),"Default rows are name, format and details");
            Check(Get<float>(city,"X")<Get<float>(frequency,"X") && Get<float>(frequency,"X")<Get<float>(call,"X"),"Default details order");
            var configured=Call(Options,"Read",null,JObject.Parse(@"{
                informationMask:1023, layout:'compact', informationLayout:[
                    {field:'Frequency',row:1,scale:150},{field:'Location',row:1,scale:75},{field:'Callsign',row:1,scale:100},
                    {field:'Logo',row:2,scale:60},{field:'SongTitle',row:3,scale:135},
                    {field:'Name',row:5,scale:140},{field:'Format',row:6,scale:110},
                    {field:'Frequency',row:5,scale:51},{field:'Reception',row:999,scale:999},{field:'Invalid',row:1,scale:100}
                ]}"),true);
            var json=(JObject)Call(Options,"ToJson",configured);
            Check(((JArray)json["informationLayout"]).Count==10,"Unknown fields and duplicates are ignored");
            Check((int)json["informationLayout"][7]["row"]==10 && (int)json["informationLayout"][7]["scale"]==200,"Rows and scales are clamped");
            Check(JToken.DeepEquals(json,Call(Options,"ToJson",Call(Options,"Read",null,json,true)) as JToken),"Custom information survives serialization");
            layout=Call(Design,"MeasureCard",null,g,state,configured,null);
            city=Item(layout,"Location");frequency=Item(layout,"Frequency");
            Check(Get<float>(city,"X")>Get<float>(frequency,"X"),"Custom order within a row");
            float baseline(object item)=>Get<float>(item,"Y")+Get<float>(item,"Baseline");
            Check(Math.Abs(baseline(city)-baseline(frequency))<.01f,"Mixed font sizes share a baseline");
            Check(Get<float>(frequency,"Size")>Get<float>(city,"Size"),"Individual information font sizes are applied");
            var song=Item(layout,"SongTitle");name=Item(layout,"Name");
            Check(Get<float>(song,"Y")<Get<float>(name,"Y") && Get<float>(song,"Size")>17,"The live title can move and resize");
            var copy=Call(Options,"Copy",configured);
            Call(Options,"ResetInformation",copy);
            Check(JToken.DeepEquals(json,Call(Options,"ToJson",configured) as JToken),"Profile copies own their layout lists");
            Check(JToken.DeepEquals(((JObject)Call(Options,"ToJson",copy))["informationLayout"],((JObject)Call(Options,"ToJson",defaults))["informationLayout"]),"Reset restores rows and sizes");
            Set(state,"game","ets2");Set(state,"locationPrimary","София");Set(state,"locationLocalized","София (Sofia)");
            Check(Get<string>(Item(Call(Design,"MeasureCard",null,g,state,configured,null),"Location"),"Text")=="София (Sofia)","ETS2 localized place name survives custom layout");
        }
        Console.WriteLine("OK information order, shared baseline, per-field sizes, reset, migration and JSON persistence");
    }

    private static void CheckLogoIndicators()
    {
        var state=Sample(Long);
        Set(state,"isFavourite",true);
        using(var probe=new Bitmap(1,1))
        using(var g=Graphics.FromImage(probe))
        foreach(string shape in new[]{"wide","compact","slim"})
        foreach(string game in new[]{"ats","ets2"})
        foreach(int row in new[]{0,3})
        foreach(var size in new[]{new Size(50,150),new Size(145,48)})
        using(var logo=new Bitmap(size.Width,size.Height))
        {
            Set(state,"game",game);
            var options=Call(Options,"Read",null,JObject.Parse($@"{{layout:'{shape}',informationLayout:[
                {{field:'Logo',row:{row},scale:180}},{{field:'Reception',row:1,scale:200}},
                {{field:'Hd',row:8,scale:150}},{{field:'Favourite',row:3,scale:50}}]}}"),true);
            var measured=Call(Design,"MeasureCard",null,g,state,options,logo);
            var logoBounds=Get<RectangleF>(measured,"LogoBounds");
            var indicators=Get<IEnumerable>(measured,"Indicators").Cast<object>().ToArray();
            var names=indicators.Select(item=>Get<object>(item,"Field").ToString());
            Check(names.SequenceEqual(game=="ats"?new[]{"Favourite","Reception","Hd"}:new[]{"Favourite","Reception"}),"Status indicators stay together in display order");
            Check(!Items(measured).Any(item=>names.Contains(Get<object>(item,"Field").ToString())),"Legacy rows never contain status indicators");
            float right=logoBounds.Left;
            for(int i=indicators.Length-1;i>=0;i--)
            {
                var indicator=indicators[i];
                float x=Get<float>(indicator,"X"),width=Get<float>(indicator,"Width");
                float center=Get<float>(indicator,"Y")+Get<float>(indicator,"Height")/2;
                float gap=i==indicators.Length-1?(shape=="slim"?28:42):(shape=="slim"?4:6);
                Check(x>=Get<float>(measured,"TextX") && Math.Abs(right-x-width-gap)<.01f,"The fitted logo has a wider gap than the spaces between the icons");
                if(row!=0)Check(Math.Abs(center-logoBounds.Top-logoBounds.Height/2)<.01f,"Custom inline logos keep their indicators");
                right=x;
            }
            if(row==0)Check(right>=Get<float>(measured,"TextX")+Get<float>(measured,"TextWidth"),"Text cannot overlap the side group");
            var noLogo=Call(Design,"MeasureCard",null,g,state,options,null);
            Check(Get<RectangleF>(noLogo,"LogoBounds").IsEmpty && Get<IEnumerable>(noLogo,"Indicators").Cast<object>().Count()==indicators.Length,"Indicators survive a missing bitmap");
            Set(options,"InformationMask",Default&~(2|256));
            var hiddenLogo=Call(Design,"MeasureCard",null,g,state,options,logo);
            Check(Get<RectangleF>(hiddenLogo,"LogoBounds").IsEmpty && Get<IEnumerable>(hiddenLogo,"Indicators").Cast<object>().Count()==indicators.Length-1,"Hidden fields leave the remaining indicators visible");
            if(row==0)
            {
                Set(options,"InformationMask",Default&~32);
                var hiddenCallsign=Call(Design,"MeasureCard",null,g,state,options,logo);
                Check(IndicatorsMatchLocation(measured) && IndicatorsMatchLocation(hiddenCallsign),"Side indicators share the place-name baseline");
                Set(options,"InformationMask",Default);
                var callField=Enum.Parse(Radio.GetType("ETS2_Local_Radio_server.OverlayInformation",true),"Callsign");
                Call(Options,"SetPlacement",options,callField,1,50);
                var movedCallsign=Call(Design,"MeasureCard",null,g,state,options,logo);
                Check(IndicatorsMatchLocation(movedCallsign),"Moving the callsign leaves indicators aligned to the place name");
            }
        }
        Console.WriteLine("OK logo and status placement in all three shapes, both games, and legacy custom rows and scales");
    }

    private static bool IndicatorsMatchLocation(object layout)
    {
        var place=Item(layout,"Location");
        float baseline=Get<float>(place,"Y")+Get<float>(place,"Baseline");
        return Get<IEnumerable>(layout,"Indicators").Cast<object>().All(item=>Get<float>(item,"Y")>=0 &&
            Math.Abs(Get<float>(item,"Y")+Get<float>(item,"Baseline")-baseline)<.01f);
    }

    private static IEnumerable<object> Items(object layout)=>Get<IEnumerable>(layout,"Items").Cast<object>();
    private static object Item(object layout,string field)=>Items(layout).FirstOrDefault(item=>Get<object>(item,"Field").ToString()==field);

    private static void CheckTimeline()
    {
        var timeline=New(Timeline);
        var offsetFor=Timeline.GetMethod("SourceOffset",Flags,null,new[]{typeof(string),typeof(int),typeof(double),typeof(double),typeof(int)},null);
        int At(string key,int travel,double budget,double now,int speed=100) =>
            (int)offsetFor.Invoke(timeline,new object[]{key,travel,budget,now,speed});
        void Present(string key,double now) => Timeline.GetMethod("Presented",Flags,null,new[]{typeof(string),typeof(double)},null)
            .Invoke(timeline,new object[]{key,now});
        Check(At("short",0,-1,0)==-1,"Short title starts static");
        Present("short",5);
        Check(At("short",180,-1,40)==-1,"Resize does not start a previously static title");
        Check(At("long",180,2000,100)==0 && At("long",180,2000,300)==0,"Hidden or failed presents do not consume the hold");
        Present("long",400);
        Check(At("long",180,1600,899)==0,"Hold begins at first present");
        Check(At("long",180,1400,1020)>0,"Title advances after hold");
        int resized=At("long",240,1300,1060);
        Check(resized>0 && resized<240,"Changed viewport preserves the scroll progress");
        Check(At("long",240,500,1910)<100,"The timed window does not speed up the title");
        Check(At("long",240,250,2200)==-1,"Return to ellipsis before timed hide");
        Call(Timeline,"Hide",timeline);
        Check(At("long",240,2000,2500)==-1,"Same title stays static on redisplay");
        Check(At("new session",240,2000,2600)==0,"A new playback identity starts fresh");
        Call(Timeline,"Hide",timeline);
        Check(At("new session",240,2000,3000)==0,"An unseen title can still scroll when shown");
        Check(At("late",240,350,3100)==-1,"A late title reserves the remaining time for static text");
        foreach(var speed in new[]{0,50,100,150})
        {
            string key="speed "+speed;
            At(key,210,-1,0,speed);Present(key,0);
            int expected=speed==50?28:speed==150?84:56;
            Check(At(key,210,-1,1500,speed)==expected,"Scroll distance matches speed "+speed);
        }
        At("change pace",210,-1,0);Present("change pace",0);
        Check(At("change pace",210,-1,1500)==56 && At("change pace",210,-1,1500,50)==56,"Changing speed keeps the visible position");
        Check(At("change pace",210,-1,2500,50)==84,"The running title adopts the new speed");
        Check(At("change pace",210,-1,7100,50)==210,"Tail is visible in the end hold");
        Check(At("change pace",210,-1,7310,50)==-1,"A completed pass returns to the static title");
        At("very long",840,-1,0);Present("very long",0);
        Check(At("very long",840,-1,7500)==392,"Very long titles retain the selected pace");
        Console.WriteLine("OK scroll speeds and holds, live speed change, timed fallback and replay rules");
    }

    private static void CheckIcy(string baseAddress)
    {
        var uri=new Uri(new Uri(baseAddress),"titles.mp3");
        var request=(HttpWebRequest)WebRequest.Create(uri);
        request.Proxy=null;
        request.Headers.Add("Icy-MetaData","1");
        using(var response=request.GetResponse())
        using(var stream=response.GetResponseStream())
        {
            int interval=Int32.Parse(response.Headers["icy-metaint"]);
            var reader=TypeOf("RadioNowPlaying");
            string Read() => ((Task<string>)Call(reader,"ReadTitleAsync",null,stream,interval,CancellationToken.None)).GetAwaiter().GetResult();
            Check(Read()=="Test Artist - Short Title" && Read()=="Test Artist - Short Title","Read repeated short titles over ICY");
            Check(Read().EndsWith("End of title",StringComparison.Ordinal) && Read().EndsWith("End of title",StringComparison.Ordinal),"Read consecutive long titles over ICY");
            Check(Read()=="Test Artist - Next Title","Read transition to a new title");
        }
        Console.WriteLine("OK loaded real MP3/ICY fixture through the existing title reader");
    }

    private static void CheckIncompleteIcyMetadata()
    {
        using(var stream=new MemoryStream())
        {
            const int interval=1024;
            foreach(var metadata in new[]{"StreamTitle='';", "StreamTitle='-';", "StreamTitle='Ρεύμα\r\nΑργυρός';",
                "StreamTitle = \"O'Connor &amp; The Band – Live\";"})
            {
                stream.Write(new byte[interval],0,interval);
                var payload=System.Text.Encoding.UTF8.GetBytes(metadata);
                int blocks=(payload.Length+15)/16;
                stream.WriteByte((byte)blocks);
                stream.Write(payload,0,payload.Length);
                stream.Write(new byte[blocks*16-payload.Length],0,blocks*16-payload.Length);
            }
            stream.Position=0;
            var read=(Task<string>)Call(TypeOf("RadioNowPlaying"),"ReadTitleAsync",null,stream,interval,CancellationToken.None);
            Check(read.GetAwaiter().GetResult()=="Ρεύμα Αργυρός","Empty placeholders do not hide the next valid multiline title");
            read=(Task<string>)Call(TypeOf("RadioNowPlaying"),"ReadTitleAsync",null,stream,interval,CancellationToken.None);
            Check(read.GetAwaiter().GetResult()=="O'Connor & The Band – Live","Quoted ICY metadata preserves apostrophes and decodes HTML entities");
        }
    }

    private static void CheckTritonNowPlaying()
    {
        var reader = TypeOf("RadioNowPlaying");
        string Mount(string address) => (string)Call(reader,"StreamTheWorldMount",null,new Uri(address));
        const string redirect = "https://playerservices.streamtheworld.com/api/livestream-redirect/";
        const string relay = "http://84.32.44.251/index.php?u=";
        Check(Mount(redirect+"KBIEFMAAC_SC")=="KBIEFMAAC","Direct StreamTheWorld URL resolves to the title mount");
        Check(Mount(relay+redirect+"KPURFMAAC_SC")=="KPURFMAAC","Relay uses the nested provider URL");
        Check(Mount(relay+Uri.EscapeDataString(redirect+"KPURFMAAC_SC"))=="KPURFMAAC","Encoded relay destinations resolve identically");
        Check(Mount("https://edge.live.streamtheworld.com/KBIEFMAAC_SC")=="KBIEFMAAC","A CDN URL identifies the same mount");
        Check(Mount("https://playerservices.streamtheworld.com.example.invalid/api/livestream-redirect/KBIEFMAAC_SC")==null &&
            Mount(redirect+"KBIEFMAAC_SC/extra")==null,"Reject unrelated hosts and invalid mount paths");

        const string xml = @"<nowplaying-info-list>
            <nowplaying-info mountName=""KBIEFMAAC"" timestamp=""1760000000"" type=""track"">
                <property name=""cue_time_start"">1760000000450</property>
                <property name=""cue_time_duration"">181000</property>
                <property name=""cue_title""><![CDATA[Demo & Title]]></property>
                <property name=""track_artist_name"">Zoë &amp; Band</property>
            </nowplaying-info>
        </nowplaying-info-list>";
        var start = DateTimeOffset.FromUnixTimeMilliseconds(1760000000450);
        string Read(string document, string mount, DateTimeOffset time)
        {
            using (var input=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(document)))
                return (string)Call(reader,"ReadTritonTitle",null,input,mount,time);
        }
        Check(Read(xml,"KBIEFMAAC",start.AddSeconds(1))=="Zoë & Band – Demo & Title","Read the provider's track artist and title fields");
        Check(Read(xml,"KBIEFMAAC",start.AddSeconds(181))==null,"An expired title falls back to ICY");
        Check(Read(xml,"KBIEFMAAC",start.AddMilliseconds(-1))==null,"Do not announce a future track");
        Check(Read(xml,"KPURFMAAC",start.AddSeconds(1))==null &&
            Read("<nowplaying-info-list/>","KPURFMAAC",start)==null,"Ignore missing tracks and other mounts");
        Console.WriteLine("OK StreamTheWorld relay and direct URLs, Triton XML, and track freshness");
    }

    private static void CheckOggMetadata()
    {
        var encoding = System.Text.Encoding.UTF8;
        foreach (var header in new[] {"OpusTags", "\u0003vorbis"})
        {
            byte[] metadata;
            using (var packet = new MemoryStream())
            using (var writer = new BinaryWriter(packet))
            {
                writer.Write(encoding.GetBytes(header));
                writer.Write(4);
                writer.Write(encoding.GetBytes("Test"));
                writer.Write(3);
                foreach (var field in new[] {"COMMENT="+new String('x',245), "ARTIST=Björk", "TITLE=Jóga"})
                {
                    var bytes = encoding.GetBytes(field);
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                }
                metadata = packet.ToArray();
            }
            using (var stream = new MemoryStream())
            {
                for (int page = 0; page < 2; page++)
                {
                    var pageHeader = new byte[27];
                    Array.Copy(encoding.GetBytes("OggS"),pageHeader,4);
                    pageHeader[5] = page==0?(byte)2:(byte)1;
                    pageHeader[26] = 1;
                    stream.Write(pageHeader,0,pageHeader.Length);
                    int count = page==0 ? 255 : metadata.Length-255;
                    stream.WriteByte((byte)count);
                    stream.Write(metadata,page*255,count);
                }
                stream.Position = 0;
                var read = (Task<string>)Call(TypeOf("RadioNowPlaying"),"ReadOggTitleAsync",null,stream,CancellationToken.None);
                Check(read.GetAwaiter().GetResult()=="Björk – Jóga","Ogg comment metadata can span pages");
                stream.SetLength(40);
                stream.Position = 0;
                read = (Task<string>)Call(TypeOf("RadioNowPlaying"),"ReadOggTitleAsync",null,stream,CancellationToken.None);
                Check(read.GetAwaiter().GetResult()==null,"An incomplete Ogg page has no title");
            }
        }
        Console.WriteLine("OK Ogg Vorbis and Opus comments, Unicode and incomplete packets");
    }

    private static object Render(string text,object options,bool vr,object previous,out Size card)
    {
        object title;
        using(var image=RenderFrame(text,options,vr,previous,out title))card=image.Size;
        return title;
    }

    private static Bitmap RenderFrame(string text,object options,bool vr,object previous,out object title)
    {
        var method=Array.Find(Design.GetMethods(Flags),m=>m.Name=="RenderForSurface" && m.GetParameters().Length==10);
        var arguments=new object[]{Sample(text),null,1280,720,1f,options,true,vr,previous,null};
        var image=(Bitmap)method.Invoke(null,arguments);
        title=arguments[9];
        return image;
    }

    // Record the real title textures and timeline into a reproducible preview without a game or Direct3D device.
    private static void RecordPreview(string folder)
    {
        Directory.CreateDirectory(folder);
        object timeline=New(Timeline);
        var offsetFor=Timeline.GetMethod("SourceOffset",Flags,null,new[]{typeof(string),typeof(int),typeof(double),typeof(double),typeof(int)},null);
        var presented=Timeline.GetMethod("Presented",Flags,null,new[]{typeof(string),typeof(double)},null);
        using(var card=RenderFrame(Long,OptionsFor("wide","name",Default|SongTitle),false,null,out var song))
        using(var stillData=new MemoryStream(Get<byte[]>(song,"StaticPng")))
        using(var scrollData=new MemoryStream(Get<byte[]>(song,"ScrollPng")))
        using(var still=Image.FromStream(stillData))
        using(var strip=Image.FromStream(scrollData))
        using(var frame=new Bitmap(920,320,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(frame))
        {
            var row=Get<Rectangle>(song,"Bounds");
            row.Offset((frame.Width-card.Width)/2,(frame.Height-card.Height)/2);
            int travel=Get<int>(song,"Travel");
            const double budget=3600;
            string key=Get<string>(song,"Key");
            for(int i=0;i<120;i++)
            {
                double time=i*40.0;
                int offset=(int)offsetFor.Invoke(timeline,new object[]{key,travel,Math.Max(0,budget-time),time,100});
                g.Clear(Color.FromArgb(51,64,78));
                g.DrawImageUnscaled(card,(frame.Width-card.Width)/2,(frame.Height-card.Height)/2);
                var source=new Rectangle(Math.Max(0,offset),0,row.Width,row.Height);
                g.DrawImage(offset<0?still:strip,row,source,GraphicsUnit.Pixel);
                frame.Save(Path.Combine(folder,i.ToString("D4")+".png"),ImageFormat.Png);
                if(i==0)presented.Invoke(timeline,new object[]{key,time});
            }
        }
    }
    private static object Sample(string text)
    {
        var value=New(State);
        Set(value,"game","ats"); Set(value,"stationId","test"); Set(value,"playbackSession","fixture:1");
        Set(value,"status","playing"); Set(value,"primaryName","Test Radio"); Set(value,"songTitle",text);
        Set(value,"formatPrimary","Pop"); Set(value,"locationPrimary","Test City"); Set(value,"callsign","CALL");
        Set(value,"frequency","94.9"); Set(value,"bandLabel","FM"); Set(value,"signalLevel",(int?)4); Set(value,"hdNumber",2);
        return value;
    }
    private static object OptionsFor(string shape,string position,int mask)
    {
        return Call(Options,"Read",null,new JObject { ["layout"]=shape, ["formatPosition"]=position, ["informationMask"]=mask },true);
    }
    private static Type TypeOf(string name) => Radio.GetType("ETS2_Local_Radio_server."+name,true);
    private static object New(Type type) => Activator.CreateInstance(type,true);
    private static T Get<T>(object value,string field) => (T)value.GetType().GetField(field,Flags).GetValue(value);
    private static void Set(object value,string field,object data) => value.GetType().GetField(field,Flags).SetValue(value,data);
    private static object Call(Type type,string method,object target,params object[] args) => type.GetMethod(method,Flags).Invoke(target,args);
    private static void Check(bool success,string detail) {if(!success)throw new InvalidOperationException(detail);}
}

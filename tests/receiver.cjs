"use strict";
// Exercise the real session, tuning and distance code without contacting a station.
const assert=require("node:assert/strict"), fs=require("node:fs"), path=require("node:path"), vm=require("node:vm");
const read=name=>fs.readFileSync(path.join(__dirname,"../web",name),"utf8");
const source=[read("config.js"),read("lib/js/reception-model.js"),read("lib/js/settings-core.js"),read("lib/js/main.js")].join("\n");
function fixture(game="ats"){
    const timings=[], animations=[], blocked=new Set();
    function media(){
        return {paused:true, volume:0, play(){this.paused=false;return Promise.resolve();},
            pause(){this.paused=true;},load(){},removeAttribute(name){delete this[name];}};
    }
    const programme=media(), white=media();
    const env=vm.createContext({
        performance,URL,console,controlRemote:false,conn:null,
        setTimeout(){return 1;},clearTimeout(){},addEventListener(){},
        __LR_ENGINE:{noReception:"Kein Sender empfangbar"},
        CustomEvent: class {constructor(type,options){this.detail=options.detail;}},
        dispatchEvent(event){timings.push(event.detail);},
        document:{addEventListener(){},createElement:media,getElementById(id){return id==="player"?programme:id==="whitenoise"?white:null;}},
        $(item){
            const api={animate(to,ms,curve,complete){
                animations.push([item,to.volume,ms]);Object.assign(item,to);if(complete)complete(); return api;
            }};
            for(const method of ["ready","off","on","text","attr","removeAttr","css","addClass","removeClass","stop"])
                api[method]=()=>api;
            return api;
        }
    });
    env.window=env;
    const run=script=>vm.runInContext(script,env);
    run(source);
    env.g_game=game;env.g_radio_world_ready=true;env.g_skinConfig.radius=100;
    env.LRSettingsPlayer={allowed:()=>true,ambiguous:()=>false,receptionAllowed:s=>!blocked.has(env.stationSignalLevel(s)),hasReceptionFilter:()=>blocked.size>0};
    env.country_properties={test:{}};
    env.cities=[{gameName:"Test",country:"test",x:0,y:0,z:0}];
    env.stations={test:["High","Low","HD-HD2","Medium"].map((name,i)=>({
        name,frequency:[102.9,93.1,100.1,710][i],url:"https://radio.invalid/"+i,
        band:i===3?"AM":"FM"
    }))};
    const liveWorldCheck=env.updateRadioWorldState;
    run(`
        identifyTelemetryGame=()=>null; selectServerGameOnLiveTelemetry=()=>{};
        updateRadioWorldState=()=>g_radio_world_ready;
        publishRadioOverlayMetadata=refreshStations=notifyStationSelection=scrollToStation=preloadStations=()=>{};
        prepareRadioProgrammePlayer=()=>document.getElementById("player");
        loadStreamNormally=(url,p)=>{radioState.audio.radioAudioSession.player=p;};
        radioState.telemetry.firstWorldEntered=true;
    `);
    const tick=(x,z=0)=>env.refresh({TruckValues:{Positioning:{HeadPositionInWorldSpace:{X:x,Y:0,Z:z}}}});
    const audio=run("radioState.audio");
    return {env,programme,blocked,timings,animations,tick,run,audio,liveWorldCheck};
}
// Cover the manual tune revision through the real player and overlay transport.
for (const game of ["ats", "ets2"]) {
    const {env,programme,tick,run,audio}=fixture(game);
    const requests=[];
    env.__localRadioOverlayTest=true;
    env.location=new URL("http://127.0.0.1:8331/");
    env.document.head={appendChild(){}};
    env.XMLHttpRequest=class {
        open(){}
        setRequestHeader(){}
        send(body){requests.push({request:this,state:JSON.parse(body)});}
    };
    run(fs.readFileSync(path.join(__dirname,"../server/ETS2 Local Radio desktop/OverlayBridge.js"),"utf8"));
    const overlay=env.LocalRadioOverlayDesign;
    const reply=(status)=>{
        const {request,state}=requests.shift();
        request.status=status;
        request.onloadend();
        return state;
    };
    tick(30);
    assert.ok(env.g_current_station);
    assert.equal(overlay.getState().stationSelection,undefined,"Initial automatic tuning does not count as a manual selection");
    const picked=env.stations.test.find(station=>station!==env.g_current_station &&
        (game!=="ats" || station.name==="HD-HD2"));
    assert.ok(picked);
    env.setRadioStation(picked.url,"test",0,picked,{manualSelection:true});
    assert.equal(overlay.getState().stationSelection,1,"The overlay can show while the chosen stream loads");
    overlay.tick();
    env.failRadioAudioSession(audio.radioAudioSession,"media");
    overlay.tick();
    assert.equal(reply(500).stationSelection,1);
    overlay.tick();
    assert.equal(reply(200).stationSelection,1,"Failed delivery must retry the same tune revision");
    assert.equal(overlay.getState().stationSelection,undefined);
    env.setRadioStation(picked.url,"test",0,picked,{manualSelection:true});
    assert.equal(overlay.getState().stationSelection,undefined,"Retuning the same station is not a switch");
    audio.radioAudioSession.phase="playing";
    programme.paused=false;
    assert.equal(overlay.getState().stationSelection,undefined,"Resumed audio does not rearm the overlay");
    tick(160);
    assert.equal(overlay.getState().stationSelection,undefined,"Reception gaps do not count as a switch");
    tick(30);
    assert.equal(overlay.getState().stationSelection,undefined,"Automatic recovery does not count as a switch");
    const other=env.stations.test.find(station=>station!==env.g_current_station);
    env.setRadioStation(other.url,"test",0,other,{manualSelection:true});
    assert.equal(overlay.getState().stationSelection,2);
    overlay.tick();
    assert.equal(reply(200).stationSelection,2);

    const worlds=[
        ["christmas",game==="ats"?-159808:-159999,game==="ats"?124170:123949],
        ["halloween",game==="ats"?-137800:-138442,game==="ats"?98283.6:97740.6],
        ["future-event",5000,3500]
    ];
    env.cities=env.cities.concat(worlds.map(([area,x,z])=>({gameName:area,country:area,x,y:0,z})));
    for (const [area] of worlds) {
        env.country_properties[area]={};
        env.stations[area]=[{name:area,band:"FM",frequency:94.9,url:`https://radio.invalid/${area}`}];
    }
    let revision=env.getOverlayWorldRevision();
    for (const [area,x,z] of worlds) {
        tick(x,z);
        assert.equal(env.g_current_station,env.stations[area][0]);
        assert.ok(overlay.getState().worldEpoch.endsWith(`:${++revision}`),`${area}: a portal updates the epoch`);
        assert.equal(overlay.getState().stationSelection,undefined,"Portal entry has its own signal");
        tick(x+10,z);
        assert.equal(env.getOverlayWorldRevision(),revision,"Driving within a world does not update the epoch");
    }
    tick(30);
    assert.ok(overlay.getState().worldEpoch.endsWith(`:${++revision}`),"Returning to the main map updates the epoch");
    assert.equal(overlay.getState().stationSelection,undefined);

    if(game==="ats") {
        env.setRadioStation(env.stations.test[1].url,"test",0,env.stations.test[1]);
        assert.equal(env.switchAmFmStation(),true);
        assert.equal(overlay.getState().bandLabel,"AM");
        assert.equal(overlay.getState().stationSelection,3);
        tick(160);
        assert.equal(overlay.getState().stationSelection,undefined,"Automatic signal loss is not a manual tune");
        env.nextStation(1);
        assert.equal(overlay.getState().stationId,"gap:FM");
        assert.equal(overlay.getState().stationSelection,4,"The manually selected static band can show its card");
        env.nextStation(1);
        assert.equal(overlay.getState().stationId,"gap:AM");
        assert.equal(overlay.getState().stationSelection,5);
    }
    console.log(`OK ${game.toUpperCase()} overlay tune revisions, stream failures, reception recovery and portal state`);
}
// Test a direct handoff to another area without crossing a reception gap first.
for (const [game, band, noise, handoffPosition] of [
    ["ets2", undefined, true, 90], ["ets2", undefined, false, 90],
    ["ets2", "dab", true, 130], ["ats", "FM", false, 130], ["ats", "HD", true, 130]
]) {
    const scenario = `${game.toUpperCase()} ${band || "legacy"} (noise ${noise ? "on" : "off"})`;
    for (const paused of [false, true]) {
        const {env,programme,tick,audio}=fixture(game);
        const old = {name:"First",band,frequency:93.1,url:"https://radio.invalid/first"};
        if (band === "HD") old.hdSubchannel = 2;
        const next = {name:"Next",band:game === "ats" ? "FM" : band,frequency:99.1,url:"https://radio.invalid/next"};
        env.g_skinConfig.whitenoise = noise;
        env.stations = {test:[old],next:[next]};
        env.cities.push({gameName:"Next",country:"next",x:130,y:0,z:0});
        env.country_properties.next = {};
        tick(10);
        assert.equal(env.g_current_station,old);
        const session = audio.radioAudioSession;
        if (paused) env.togglePlay();
        else env.failRadioAudioSession(session,"timeout");
        assert.equal(programme.paused,true);
        assert.equal(session.phase,paused ? "paused" : "failed");
        assert.equal(env.g_reception_user_paused,paused);
        tick(10);
        assert.equal(audio.radioAudioSession,session,`${scenario}: keep the current station while reception is unchanged`);
        tick(handoffPosition);
        assert.equal(env.g_current_station,paused ? old : next,`${scenario}: ${paused ? "keep an explicit pause" : "tune the next area after a stream failure"}`);
        assert.equal(env.g_reception_user_paused,paused);
        assert.equal(audio.radioAudioSession.phase,paused ? "paused" : "loading");
    }
    console.log(`OK ${scenario}: failed-stream handoff and explicit pause`);
}
{
    const {env,programme,timings,animations,tick,audio,blocked}=fixture();
    tick(160);
    assert.equal(env.receptionGapDisplay().name,"Kein Sender empfangbar");
    const noise=audio.gapPlayer;
    assert.equal(noise.loop,true);assert.equal(noise.paused,false);
    tick(150);assert.equal(audio.gapPlayer,noise);
    env.nextStation(1);assert.equal(audio.gap.band,"AM");
    assert.ok(noise.paused);assert.match(audio.gapPlayer.src,/am_whitestatic/);
    env.togglePlay();assert.equal(audio.gapPlayer,null);
    tick(60);assert.equal(env.g_current_station,null);
    tick(120);env.togglePlay();assert.ok(!audio.gapPlayer.paused);
    env.nextStation(-1);assert.equal(audio.gap.band,"FM");
    for(let i=0;i<=5;i++)blocked.add(i);
    tick(80);assert.equal(env.g_current_station,null);
    const lastNoise=audio.gapPlayer;
    blocked.clear();tick(60);
    assert.equal(env.g_current_station.name,"Low");
    assert.ok(!lastNoise.paused,"Noise stays on while loading");
    const session=audio.radioAudioSession;
    session.phase="playing";programme.paused=false;
    env.handoffStartedStream(session,programme);
    assert.ok(animations.some(([player,to,ms])=>player===lastNoise&&to===0&&ms===1400));
    assert.ok(animations.some(([player,to,ms])=>player===programme&&to>0&&ms===1400));
    assert.equal(audio.gapPlayer,null);assert.ok(lastNoise.paused);
    assert.ok(timings.some(d=>d.phase==="signal-found"&&d.stationRef>0));
    assert.ok(!JSON.stringify(timings).includes("radio.invalid"));
    tick(160);assert.equal(audio.gap.band,"FM");
    env.g_favourites={test:["High"]};tick(40);
    assert.equal(env.g_current_station.name,"High","A favourite takes priority over dial order");
    console.log("OK ATS band cycling, pause, quality, frequency and favourite selection, delayed crossfade");
}
{
    const {env,tick}=fixture();
    const list=env.stations.test;
    delete list[3].band; // The AM dial frequency is maintained separately from the name.
    list.unshift({name:"Unclassified 600",url:"https://radio.invalid/legacy"});
    tick(40);
    const tune=(index)=>env.setRadioStation(list[index].url,"test",0,list[index]);
    const shortcut=id=>env.processCommand({id,action:"switchBand"});
    tune(2); // Low FM.
    shortcut("am");
    assert.equal(env.g_current_station.name,"Medium");
    assert.equal(env.getReceptionAudioLevels(env.g_current_station,.7).am,true);
    shortcut("am"); // SSE can replay the previous command after reconnecting.
    assert.equal(env.g_current_station.name,"Medium");
    env.g_favourites={test:["Unclassified 600","Low"]};
    shortcut("fm");
    assert.equal(env.g_current_station.name,"Low");
    env.LRSettingsPlayer.allowed=station=>station.name!=="Medium";
    shortcut("blocked-am");
    assert.equal(env.g_current_station.name,"Low","Without an eligible AM station the FM station stays tuned");
    tune(0);
    shortcut("unknown-band");
    assert.equal(env.g_current_station.name,"Unclassified 600");
    env.LRSettingsPlayer.allowed=()=>true;
    tune(2);
    env.g_game="ets2";
    shortcut("ets2");
    assert.equal(env.g_current_station.name,"Low");
    console.log("OK ATS AM/FM shortcut uses recorded band or frequency, keeps filters and ignores duplicate and ETS2 commands");
}
{
    const {env,tick,run,programme}=fixture();
    const [highFm,lowFm,hd,strongAm]=env.stations.test;
    const lowAm={name:"First AM",frequency:610,radius:0.65,url:"https://radio.invalid/am-first"};
    const weather={name:"Weather",band:"WX",frequency:162.4,url:"https://radio.invalid/weather"};
    env.stations.test.push(lowAm,weather);
    tick(40);
    const chosen=()=>env.g_current_station;
    const tune=station=>env.setRadioStation(station.url,"test",0,station);
    const flip=()=>assert.equal(env.switchAmFmStation(),true);
    assert.ok(env.getStoredStationReception("test",lowAm).whitenoise>
        env.getStoredStationReception("test",strongAm).whitenoise);

    tune(highFm);
    flip();assert.equal(chosen(),lowAm,"AM without a favourite uses its first frequency, even with a stronger station");
    flip();assert.equal(chosen(),lowFm,"FM without a favourite uses its first frequency");

    env.g_favourites={test:[hd.name,weather.name,highFm.name]};
    run(`radioState.favourites.preferredNames.set("test", ${JSON.stringify(hd.name)})`);
    flip();assert.equal(chosen(),lowAm,"An FM-side favourite cannot take the AM leg");
    run("radioState.audio.stationSwitching=false");
    programme.paused=false;
    tick(40);
    assert.equal(chosen(),lowAm,"An already available HD favourite must wait for the return flip");
    flip();assert.equal(chosen(),hd,"Returns to the preferred HD favourite on the FM leg");
    flip();assert.equal(chosen(),lowAm,"A currently tuned HD station can switch to AM");
    env.LRSettingsPlayer.allowed=station=>station!==hd;
    flip();assert.equal(chosen(),highFm,"Disabled HD is skipped in favour of an eligible FM favourite");

    env.g_favourites={test:[strongAm.name]};
    run(`radioState.favourites.preferredNames.set("test", ${JSON.stringify(strongAm.name)})`);
    flip();assert.equal(chosen(),strongAm,"The AM favourite outranks the first AM frequency");
    flip();assert.equal(chosen(),lowFm,"An AM-only favourite does not replace the first FM frequency");
    tune(weather);
    assert.equal(env.switchAmFmStation(),false,"WX remains outside the shortcut");
    console.log("OK AM/FM/HD favourites, lowest available frequencies, no return bounce and separate filter rules");
}
{
    const {env,tick,audio}=fixture();
    const fm=env.stations.test[0], am=env.stations.test[3];
    const wx={name:"Weather Radio",type:"NOAA",frequency:162.55,hdSubchannel:2,url:"https://radio.invalid/wx"};
    env.stations.test.push(wx);
    const amNoise=env.document.createElement("audio");
    env.g_am_whitenoise_player=amNoise;
    const transitions=[];
    env.startAmTransitionNoise=()=>transitions.push("AM");
    env.startFmTransitionNoise=()=>transitions.push("FM");
    env.g_volume=0.6;
    tick(55);
    const tune=station=>env.setRadioStation(station.url,"test",0,station);
    tune(am);
    assert.equal(transitions.at(-1),"AM");
    assert.equal(audio.loadingReception.noise,amNoise);
    tune(wx);
    assert.equal(env.g_current_station,wx);
    assert.equal(env.LRPolicy.atsBand(wx),"WX");
    assert.equal(transitions.at(-1),"FM");
    assert.equal(audio.loadingReception.noise,env.document.getElementById("whitenoise"));
    assert.equal(amNoise.paused,true);
    assert.deepEqual(env.getReceptionAudioLevels(wx,0.8),env.getReceptionAudioLevels(fm,0.8));
    console.log("OK an AM-to-WX retune stops AM static and uses the analogue FM tuning and reception mix");
}
{
    const headers=(game,fix)=>({getResponseHeader:name=>name==="X-LocalRadio-Simulator"?game:fix});
    const packet=(timestamp,paused,x)=>({SdkActive:true,Timestamp:timestamp,Paused:paused,
        TruckValues:{Positioning:{HeadPositionInWorldSpace:{X:x,Y:1,Z:0}}}});
    for (const game of ["ats","ets2"]) {
        const {env,run,liveWorldCheck}=fixture(game);
        env.city_properties={};
        env.updateRadioWorldState=liveWorldCheck;
        run("g_radio_world_ready=false; radioState.telemetry.firstWorldEntered=false");
        const position=()=>run("radioState.telemetry.lastTruckX");
        const menu=packet(0,true,0);
        env.refresh(menu,"success",headers(game,"none"));
        assert.equal(env.g_radio_world_ready,false,"A newly started game has no cached world");
        for(const invalid of ["0,0"," ,0","bad,50","30,0,20"]) {
            env.refresh(menu,"success",headers(game,invalid));
            assert.equal(env.g_radio_world_ready,false);
        }
        run("radioState.telemetry.waitingForSources=true");
        env.refresh(menu,"success",headers(game,"40,0"));
        assert.equal(env.g_radio_world_ready,false,"Wait for the selected game's station catalogue");
        run("radioState.telemetry.waitingForSources=false");
        env.refresh(menu,"success",headers(game,"40,0"));
        assert.equal(env.g_radio_world_ready,true);
        assert.equal(position(),40);
        assert.ok(env.g_current_station);
        if(game==="ats")assert.equal(env.g_current_station.name,"Low");
        const station=env.g_current_station;
        env.refresh(null,"success",headers(game,"40,0"));
        assert.equal(env.g_current_station,station);
        assert.equal(position(),40);
        env.refresh(packet(102,false,52),"success",headers(game,"40,0"));
        assert.equal(position(),52,"Live telemetry supersedes the retained fix");
        const revision=env.getOverlayWorldRevision();
        env.refresh(packet(103,true,52),"success",headers(game,"52,0"));
        env.refresh(packet(104,false,54),"success",headers(game,"54,0"));
        assert.equal(env.getOverlayWorldRevision(),revision,"An ordinary pause does not reload the world");
        const unloaded=packet(105,true,54);
        unloaded.GameState={GameLoaded:false};
        env.refresh(unloaded,"success",headers(game,"54,0"));
        assert.equal(env.getOverlayWorldRevision(),revision,"The cached position cannot announce a world reload");
        env.refresh(packet(106,false,54),"success",headers(game,"54,0"));
        assert.equal(env.getOverlayWorldRevision(),revision+1,"A reported reload counts even at the same position");
        env.refresh(packet(107,false,56),"success",headers(game,"56,0"));
        assert.equal(env.getOverlayWorldRevision(),revision+1,"Further telemetry keeps the same world");
        env.refresh(menu,"success",headers("none","40,0"));
        assert.equal(env.g_radio_world_ready,false);
        assert.equal(position(),null);
        assert.equal(env.g_current_station,null);
    }
    console.log("OK newly opened ATS and ETS2 playback owners restore the menu fix and prefer live telemetry on resume");
}
{
    const {env,tick}=fixture();
    const [high,low,hd,am]=env.stations.test;
    high.radius=2;
    am.radius=3;
    tick(42);
    assert.ok(env.getStoredStationReception("test",am).whitenoise<env.getStoredStationReception("test",low).whitenoise);
    assert.equal(env.g_current_station,low,"The first receivable FM frequency wins even when AM is stronger");
    env.g_favourites={test:[am.name]};
    assert.equal(env.bestReceivableStation().station,am,"An AM favourite still has priority");
    env.g_favourites={};
    env.LRSettingsPlayer.allowed=station=>station!==low;
    assert.equal(env.bestReceivableStation().station,high,"A filtered FM station cannot win");
    env.LRSettingsPlayer.allowed=station=>station===am;
    assert.equal(env.bestReceivableStation().station,am,"AM remains available when the FM side is empty");
    console.log("OK ATS frequency-order fallback, allowed bands and mixed-band favourites");
}
{
    const {env,run,tick}=fixture();
    const r=env.LRReception;
    assert.equal(r.range(env.g_skinConfig),.75);
    assert.equal(r.range({radio:{"hd-range-factor":.61}}),.61);
    assert.equal(r.channel({name:"Example-HD1"}),0);assert.equal(r.channel({hdSubchannel:3}),3);
    assert.equal(r.channel({name:"ABC HD4"}),4);
    assert.ok(!r.dropouts(.64));assert.ok(r.dropouts(.94).minDuration>r.dropouts(.72).maxDuration);
    assert.ok(r.dropouts(.94).maxDelay<r.dropouts(.72).minDelay);
    const city=r.dropouts(.89,3), road=r.dropouts(.89,20);
    assert.ok(road.maxDelay<city.minDelay,"Equal weak reception drops out more often outside cities");
    assert.ok(city.maxDelay<r.dropouts(.89,1).maxDelay);
    assert.equal(city.minDuration,road.minDuration);
    assert.equal(city.maxDuration,road.maxDuration);
    assert.deepEqual(r.dropouts(.89,0),road,"Missing or inactive telemetry uses 1:20");
    const edge=r.dropouts(.95,20);
    assert.ok(edge.minDelay>=edge.maxDuration/2);
    assert.equal(r.analogueMix(.2,"FM").program,1);assert.equal(r.analogueMix(1,"FM").program,0);
    tick(140);run("g_reception_user_paused=true");
    const signal=i=>env.getStoredStationReception("test",env.stations.test[i]);
    tick(76);assert.ok(signal(1).available);assert.ok(!signal(2).available);
    tick(74);assert.ok(signal(2).available);assert.equal(env.stationSignalLevel(signal(2)),1);
    const mix=env.getReceptionAudioLevels(env.stations.test[2],signal(2).whitenoise);
    assert.equal(mix.noise,0);assert.equal(mix.program,1);
    tick(20);assert.equal(env.stationSignalLevel(signal(2)),5);
    console.log("OK HD range, signal scale, digital silence vs FM, explicit range override and dropout progression");
}
{
    const {env,programme,run,audio}=fixture();
    const hd=run("radioState.hd"), telemetry=run("radioState.telemetry");
    let now=1000, sequence=0;
    const timers=new Map();
    env.performance={now:()=>now};
    env.setTimeout=(callback,delay)=>{timers.set(++sequence,{callback,delay});return sequence;};
    env.clearTimeout=id=>timers.delete(id);
    run("Math.random = () => 0.5");
    const poll=(x,scale)=>env.refresh({CommonValues:{Scale:scale},
        TruckValues:{Positioning:{HeadPositionInWorldSpace:{X:x,Y:0,Z:0}}}});
    const fire=id=>{
        const {callback,delay}=timers.get(id);
        now+=delay;
        timers.delete(id);
        callback();
    };

    poll(67,3);
    const station=env.stations.test[2];
    env.setRadioStation(station.url,"test",0,station);
    const session=audio.radioAudioSession;
    session.phase="playing";
    audio.stationSwitching=false;
    programme.paused=false;
    poll(67,3);
    const cityTimer=hd.dropoutTimer;
    const cityDelay=timers.get(cityTimer).delay;
    const signal=()=>env.getStoredStationReception("test",station);
    assert.deepEqual(hd.dropoutSettings,env.LRReception.dropouts(signal().whitenoise,3));

    now+=cityDelay/2;
    poll(67,20);
    assert.equal(telemetry.atsMapScale,20);
    assert.ok(!timers.has(cityTimer));
    assert.equal(timers.get(hd.dropoutTimer).delay,hd.dropoutWait.duration/2);
    assert.ok(hd.dropoutWait.duration<cityDelay);
    const roadTimer=hd.dropoutTimer;
    poll(67,undefined);
    assert.equal(hd.dropoutTimer,roadTimer,"An unchanged signal and retained scale preserve the timer");

    const bars=env.stationSignalLevel(signal());
    const roadDelay=hd.dropoutWait.duration;
    poll(69,20);
    assert.equal(env.stationSignalLevel(signal()),bars);
    assert.ok(hd.dropoutWait.duration<roadDelay,"Weakening within the same bar shortens the wait");
    fire(hd.dropoutTimer);
    assert.equal(programme.muted,true);
    assert.equal(audio.radioAudioSession,session,"A dropout leaves the stream connection open");
    fire(hd.restoreTimer);
    assert.equal(programme.muted,false);
    const next=hd.dropoutTimer;
    poll(20,20);
    assert.equal(hd.dropoutTimer,null);
    assert.ok(!timers.has(next),"Returning to strong coverage cancels the next outage");
    env.clearEndedRadioWorld();
    assert.equal(telemetry.atsMapScale,null);
    console.log("OK HD dropouts use the live ATS map scale, retain timer progress and recover in strong coverage");
}
{
    const {env,tick,audio}=fixture("ets2");
    tick(210);env.nextStation(1);assert.equal(env.receptionGapDisplay().band,"");
    env.g_skinConfig.whitenoise=false;env.updateGapAudio();assert.equal(audio.gapPlayer,null);
    tick(20);assert.ok(env.g_current_station);
    console.log("OK ETS2 recovery without ATS band controls, noise opt-out");
}
{
    const {env}=fixture();
    const station=env.stations.test[3];
    station.coverage={local:Array(8).fill(0.25),distant:Array(8).fill(0.60),fringe:Array(8).fill(1)};
    function at(distance) {
        const signal=env.getStationReception(station,"test",distance,0);
        return [signal.available,Number(env.calculateReception(signal.whitenoise))];
    }
    for (const [distance,level] of [[20,4],[32,3],[56,3],[59,2],[60,2],[78,2],[81,1],[98,1],[99,0]]) {
        assert.deepEqual(at(distance),[true,level],`AM at ${distance}% of fringe radius`);
    }
    assert.deepEqual(at(101),[false,0]);
    delete station.coverage;
    assert.deepEqual(at(80),[true,2]);
    assert.deepEqual(at(89),[true,2]);
    assert.deepEqual(at(94),[true,1]);
    assert.deepEqual(at(99.5),[true,0]);
    assert.ok(env.LRReception.analogueMix(1,"AM").noise<env.LRReception.analogueMix(1,"FM").noise);
    console.log("OK AM Distant and Fringe contours, legacy coverage and static gain ceiling");
}
{
    const {env}=fixture();
    const station=env.stations.test[0];
    station.coverage={local:Array(8).fill(0.55),distant:Array(8).fill(0.80),fringe:Array(8).fill(1)};
    const signal=distance=>env.getStationReception(station,"test",distance,0);
    const balance=distance=>{
        const {program,noise}=env.LRReception.analogueMix(signal(distance).whitenoise,"FM");
        return .4+20*Math.log10(program/noise);
    };
    assert.ok(balance(80)>=19.99,"The Distant contour still has clearly audible FM programme");
    assert.ok(balance(90)>4,"FM programme remains above static halfway through the fringe");
    assert.ok(balance(98)<-10);
    assert.equal(signal(101).available,false);
    for (const distance of [25,55,66,80,89,95,99]) {
        const noise=signal(distance).whitenoise;
        assert.ok(Math.abs(env.LRReception.contourDistance(noise,55,80,100,true)-distance)<1e-8);
    }
    const legacyAtDistant=env.LRReception.contourNoise(80,55,80,100,false);
    assert.equal(legacyAtDistant,Math.sqrt(.65));
    assert.equal(env.getFmFadeSettings(4),null);
    console.log("OK ATS FM Distant and Fringe audio and shared map thresholds");
}
{
    const {env,programme,tick,audio}=fixture();
    const [main,,hd]=env.stations.test;
    const booster={callsign:"KEXM-FM2",tower:"160;0;0",radius:.85,
        coverage:{n:.8,e:.7,s:.8,w:1}};
    Object.assign(main,{callsign:"KEXM-FM",tower:"0;0;0",radius:1,boosters:[booster,
        {tower:";0;0",radius:1},{tower:"900;0;0",radius:0}]});
    Object.assign(hd,{callsign:"KEXM-HD",frequency:main.frequency,tower:main.tower,radius:1,boosters:[booster]});
    const signal=(station,x)=>env.getStationReception(station,"test",x,0);
    assert.equal(signal(main,160).whitenoise,0);
    assert.equal(signal(hd,160).whitenoise,0);
    assert.equal(signal(main,222).available,false,"The booster keeps its own directional limits");
    assert.equal(signal(main,900).available,false,"Invalid booster records do not extend reception");
    assert.equal(signal(main,214).available,true);
    assert.equal(signal(hd,214).available,false,"The HD range factor applies to the booster too");

    tick(10);
    env.setRadioStation(main.url,"test",0,main,{manualSelection:true});
    const session=audio.radioAudioSession;
    const selection=env.getOverlayStationSelection(main,"test");
    session.phase="playing";
    audio.stationSwitching=false;
    programme.paused=false;
    for (const x of [70,80,95,115,160,100,80,50,10]) {
        tick(x);
        assert.equal(env.g_current_station,main);
        assert.equal(env.g_current_url,main.url);
        assert.equal(audio.radioAudioSession,session);
        assert.equal(env.getOverlayStationSelection(main,"test"),selection);
        const best=env.getStoredStationReception("test",main);
        assert.equal(best.whitenoise,signal(main,x).whitenoise,"HD and booster sites cannot interfere with their own carrier");
    }
    console.log("OK ATS booster handoff preserves the stream, station selection and per-site FM/HD coverage");
}
{
    function fadeDelay(band,scale,moving=true) {
        const {env,run}=fixture();
        let delay;
        env.setTimeout=(callback,wait)=>{delay=wait;return 1;};
        run("Math.random = () => .5");
        const telemetry=run("radioState.telemetry");
        telemetry.atsMapScale=scale;
        telemetry.playerMoving=moving;
        if(band==="AM")env.updateAmFades(.76);
        else env.updateFmFades(.76);
        return delay;
    }
    for (const band of ["FM","AM"]) {
        const city=fadeDelay(band,3), road=fadeDelay(band,20);
        assert.ok(road>0 && road<city);
        assert.ok(Math.abs(city/road-Math.sqrt(20/3))<1e-8);
    }
    assert.equal(fadeDelay("AM",20,false),fadeDelay("AM",3,false));
    assert.equal(fadeDelay("FM",20,false),undefined);
    console.log("OK ATS FM and AM use the local scale for moving weak-signal fades");
}
// Sweep both receivers through all bars. Compare both audio gains to the
// map's curve and check the nominal ratio for a -16 LUFS programme.
for (const band of ["FM","AM","legacy"]) {
    const {env}=fixture(band==="legacy"?"ets2":"ats");
    const station=env.stations.test[band==="AM"?3:1];
    let last={noise:0,program:1};
    env.g_volume=.30;
    for (let i=0;i<=10000;i++){
        const r=i/10000, level=Number(env.calculateReception(r));
        const mix=env.LRReception.analogueMix(r,band);
        const live=env.getReceptionAudioLevels(station,r);
        assert.equal(live.program,mix.program*.30);
        assert.equal(live.noise,mix.noise*.30);
        assert.ok(mix.program>=0 && mix.program<=last.program+1e-9);
        assert.ok(mix.noise<=1 && mix.noise>=last.noise-1e-9);
        const balance=(band==="AM"?3.6:.4)+20*Math.log10(mix.program/mix.noise);
        if(level===0)assert.ok(balance<=-29.999);
        if(level===1)assert.ok(balance<=(band==="AM"?3.001:band==="FM"?12.001:-9.999));
        if(level===2&&band==="AM")assert.ok(balance>=2.999&&balance<=12.001);
        if(level===2&&band==="FM")assert.ok(balance>=11.999&&balance<=20.001);
        last=mix;
    }
    env.g_volume=0;
    assert.equal(env.getReceptionAudioLevels(station,.88).noise,0);
    env.g_volume=.30;env.g_skinConfig.whitenoise=false;
    const clean=env.getReceptionAudioLevels(station,.97);
    assert.equal(clean.program,.30);assert.equal(clean.noise,0);
    console.log("OK",band,"10001 samples, bar thresholds, master volume and opt-out");
}

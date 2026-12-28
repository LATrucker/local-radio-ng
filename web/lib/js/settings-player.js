// No settings window, message bridge or secondary audio engine is created here.
(function (root) {
    "use strict";
    const path="/api/settings-manager/";
    let timer,active=null;
    const cache=new Map();
    function headers() {
        const engine=root.__LR_ENGINE||{};
        return {"X-LR-Client":engine.client||"","X-LR-Epoch":engine.epoch||"",
            "X-LocalRadio-Settings":"2.4","Content-Type":"application/json"};
    }
    async function request(url,body) {
        const r=await fetch(path+url,{method:body?"POST":"GET",headers:headers(),
            cache:"no-store",signal:AbortSignal.timeout(7500),body:body?JSON.stringify(body):undefined});
        if(!r.ok)throw Error("Settings HTTP "+r.status);
        return r.json();
    }
    function refresh() {
        if(!active || active.game!==g_game || !radioState.telemetry.runtimeInitialised)return;
        radioState.catalogue.stationListSignature="";
        const current=currentStationRecord();
        // Leave the stream playing unless the new rules exclude the station it is using.
        const signal = current && getStoredStationReception(g_current_country,current);
        if(current && (!isStationAllowed(current,g_current_country) ||
            (g_radio_world_ready && current.url && signal && !receptionAllowed(signal)))){
            if(g_radio_world_ready){
                applyStationModeNoSignal();
            }else stopOfflineManualPlayback();
        }
        if (radioState.audio.gap) recoverReception();
        refreshStations();
        publishRadioOverlayMetadata(true);
    }
    function allowed(s,area,favourite) {
        if(!active || active.game!==g_game)return true;
        const row=active.index.lookup(s,area);
        if(active.filter.excluded(row))return false;
        // Disabled ATS bands apply to favourites too. Streamless separators remain visible.
        if(g_game==="ats"&&s.url&&active.filter.bands.has(row?.broadcastBand||LRPolicy.atsBand(s)))return false;
        // An explicit exclusion takes priority over favourites, which are exempt from format filters.
        if(g_game!=="ats"||favourite||!row||active.catalog?.games?.ats?.genreFilters===false)return true;
        return !active.filter.blocked(row.pairs);
    }
    function hasReceptionFilter() {
        return !!active && active.game===g_game && active.filter.blockedReception.size>0;
    }
    function receptionAllowed(signal) {
        // Zero bars inside the coverage contour can be filtered like any other
        // level. Availability and unmeasured signals are handled by the tuner.
        if(!hasReceptionFilter() || !g_radio_world_ready || !signal?.available)return true;
        return !active.filter.blockedReception.has(stationSignalLevel(signal));
    }
    function install(ctx,raw,catalog) {
        ctx.catalog=catalog;ctx.raw=raw;
        ctx.filter=LRPolicy.canonical(raw,catalog);
        for(const row of ctx.index.rows) {
            Object.defineProperty(row,"pairs",{configurable:true,value:LRPolicy.formats(row.format,catalog)});
        }
    }
    async function poll(ctx) {
        // Fetch only changed rules and ignore replies for a game or inventory that is no longer active.
        if(ctx!==active||ctx.game!==g_game)return;
        const q=new URLSearchParams({game:ctx.game,revision:ctx.revision||"",catalog:ctx.catalogRevision||""});
        try {
            const r=await request("runtime?"+q);
            if(ctx!==active||ctx.game!==g_game)return;
            let changed=!!r.policy,cat=ctx.catalog;
            if(ctx.catalogRevision!==r.catalogRevision){
                changed=true;
                try {cat=r.catalog?RadioFormats.setCatalog(r.catalog):null;}catch{cat=null;}
                ctx.catalogRevision=r.catalogRevision;
            }
            if(changed){
                install(ctx,r.policy||ctx.raw,cat);
                ctx.revision=r.revision;
                cache.set(ctx.game,ctx.raw);
                refresh();
            }
            if(!ctx.sent || ctx.sent!==r.inventory){
                // Publish the exact station list the player uses so settings edits can refer to its revision.
                const out=await request("inventory?game="+ctx.game,{rows:ctx.index.rows});
                ctx.sent=out.revision;
            }
        } catch(e) {console.warn("Local Radio settings",e.message);}
        finally { if(ctx===active)timer=setTimeout(()=>poll(ctx),4500); }
    }
    function reset() {clearTimeout(timer);active=null;}
    function start(game,source,places) {
        reset();
        try {
            const ctx={game,index:LRPolicy.inventory(game,source,places)};
            install(ctx,cache.get(game)||{},RadioFormats.isReady()?RadioFormats.getCatalog():null);
            active=ctx;
            const job=poll(ctx);
            // Do not block playback on server or inventory failures.
            return Promise.race([job,new Promise(resolve=>setTimeout(resolve,1300))]);
        } catch(e){console.warn("Settings inventory",e.message);return Promise.resolve();}
    }
    function ambiguous(area,name) {
        return !!active && active.game===g_game && active.index.ambiguous(area,name);
    }
    root.LRSettingsPlayer={allowed,hasReceptionFilter,receptionAllowed,start,reset,refresh,ambiguous};
})(window);

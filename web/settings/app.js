// Browser settings use the local server as their persistence layer.
(async function () {
"use strict";
const $=id=>document.getElementById(id);
const {key,clean,canonical,formats}=LRPolicy;
const pages=["overview","stations","categories","favorites","events"];
const languageChoices=[["de","Deutsch"],["en-GB","English (UK)"],["en-US","English (US)"],
    ["es","Español"],["fr","Français"],["it","Italiano"],["pl","Polski"]];
const languages=[...new Set(languageChoices.map(([locale])=>locale.split("-")[0]))];
const games=["ats","ets2"], maxBytes=32*1024*1024;
const requiredLists=new Map();
const bundles={}, lists={}, catalogNames=Object.create(null), favIndex=new Map();
const logoSources=new Map();
let placeLocale="en",placeNames;
let model,baseline,game,lang,english="en-GB",meta={},revision,catalog,catalogRev,generation=0,genreNotice,favouriteManager;
let simulator, gameOverride, combined, categoryFilter="";
let eventsReading=false, snapshots={}, favouriteInventoryCache;
let libraryGame=new URLSearchParams(location.search).get("game")==="ets2"?"ets2":"ats";
const fileGame=()=>game==="both"?libraryGame:game;
const scopedArea=(g,area)=>game==="both"?g+":"+area:area;
const rawArea=id=>game==="both"?id.slice(id.indexOf(":")+1):id;
const areaGame=id=>game==="both"?id.slice(0,id.indexOf(":")):game;
// The editor targets a single file even in the combined catalogue. Keep game
// prefixes on transient area keys so station edits always reach the right file.
function favouriteInventory(){
    const scope=fileGame(),view=lists[scope]||emptyList;
    if(game!=="both")return view;
    if(favouriteInventoryCache?.base===view&&favouriteInventoryCache.scope===scope)return favouriteInventoryCache;
    const scoped={base:view,scope,rows:view.rows.map(row=>({...row,source:row,area:scopedArea(scope,row.area)}))};
    indexList(scoped,"both");
    scoped.loaded=view.loaded;scoped.failed=view.failed;
    return favouriteInventoryCache=scoped;
}
const searchPickers=new Map();
let ready=false,disconnected=false,saveError="",writing=false,change=0,confirmed=0,timer;
let fav={},favRev="",favFile="",favBusy=false,favError=false,favRead=0,checking=false;
let favouriteGenreOrder=[],preferredFavourites={};
let selection=new Set(),shown=60,expanded=new Set(),queryTimer,toastTimer;
function t(id,vars={}) {
    let message=String(bundles[lang]?.[id]||bundles.en?.[id]||id);
    if(lang==="en")message=message.replace(/\bfavou?rites?\b(?!\.json\b|\/)/gi,word=>{
        const spelling=english==="en-US"?word.toLowerCase().replace("favourite","favorite"):word.toLowerCase().replace("favorite","favourite");
        return word[0]===word[0].toUpperCase()?spelling[0].toUpperCase()+spelling.slice(1):spelling;
    });
    return message.replace(/\{(\w+)\}/g,(m,k)=>vars[k]??m);
}
const fmt=n=>n.toLocaleString(lang);
const base="/api/settings-manager/";
const page=()=>pages.includes(location.hash.slice(1))?location.hash.slice(1):"overview";
// Use the saved active profile internally so existing per-game rules survive removal of the profile controls.
const profile=()=>model.profiles.find(p=>p.id===model.activeProfileId);
const rules=(g=game)=>profile().games[g==="both"?"ats":g];
const emptyList={rows:[],byKey:new Map(),byId:new Map(),areas:new Map()};
const activeGames=()=>game==="both"?games:[game];
function current(){
    if(game!=="both")return lists[game]||emptyList;
    if(combined)return combined;
    // Explicit station IDs are unique within each game. Prefix view IDs without changing saved rules.
    combined={rows:games.flatMap(g=>(lists[g]?.rows||[]).map(r=>({...r,id:g+":"+r.id,
        alias:r.alias?g+":"+r.alias:undefined,source:r})))};
    indexList(combined,"both");
    combined.loaded=games.every(g=>lists[g]?.loaded);
    combined.failed=games.some(g=>lists[g]?.failed);
    return combined;
}
const dirty=()=>change!==confirmed;
const languageOf=tag=>languages.includes(String(tag).slice(0,2).toLowerCase())?tag.slice(0,2).toLowerCase():"en";
function node(tag,text,cls) {
    const n=document.createElement(tag);
    if(text!=null)n.textContent=text;
    if(cls)n.className=cls;
    return n;
}
function button(text,action,cls,id) {
    const b=node("button",text,cls);
    b.type="button";b.onclick=action;
    if(id)b.dataset.focus=id;
    return b;
}
const selected=el=>[...el.selectedOptions].map(item=>item.value);
function option(el,values,value) {
    el.replaceChildren(...values.map(([id,text])=>new Option(text,id)));
    if(el.multiple){const active=new Set(value);for(const item of el.options)item.selected=active.has(item.value);}
    else if(values.some(([id])=>id===value))el.value=value;
    searchPickers.get(el.id)?.();
}
function focusBack(fn){
    // Keep keyboard focus and the scroll position when a refresh replaces the current controls.
    const who=document.activeElement?.dataset.focus;
    const pos=window.scrollY;
    fn();
    if(who) {
        const target=Array.from(document.querySelectorAll("[data-focus]")).find(x=>x.dataset.focus===who);
        target?.focus({preventScroll:true});
        window.scrollTo(0,pos);
    }
}
function check(text,on,click,id){
    const label=node("label",null,"choice"), c=node("input");
    c.type="checkbox";c.checked=on;c.setAttribute("aria-label",text);
    if(id)c.dataset.focus=id;
    c.onchange=()=>click(c.checked);
    label.append(c,document.createTextNode(text));
    return label;
}
function categoryGenreMatches(query,name,genres){
    if(!query||clean(name).includes(query))return genres;
    return genres.filter(([,genre])=>clean(genre).includes(query));
}
function categoryHeader({id,name,open,expandable,onToggle,count,checked,mixed,onChange,onStations}){
    const line=node("div",null,"cathead");
    const title=expandable?button((open?"▾ ":"▸ ")+name,onToggle,null,"cat"+id):node("span",name,"category-title");
    if(expandable)title.setAttribute("aria-expanded",open);
    line.append(title);
    if(count)line.append(node("small",count));
    if(onChange){
        const master=check(name,checked,onChange,"toggle"+id).firstChild;
        master.indeterminate=mixed;
        line.append(master);
    }
    if(onStations){
        const view=button(t("showCategoryStations"),onStations,"category-stations");
        view.setAttribute("aria-label",t("showCategoryStations")+" · "+name);
        line.append(view);
    }
    return line;
}
function notify(text,undo){
    clearTimeout(toastTimer);
    $("toast").firstElementChild.textContent=text;
    $("undo").hidden=!undo;$("undo").textContent=t("undo");
    $("undo").onclick=()=>{$("toast").hidden=true;undo();};
    $("toast").hidden=false;
    toastTimer=setTimeout(()=>$("toast").hidden=true,undo?11000:4000);
}
function ask(title,message,action,input=null,{scope="settings",okText=t("ok"),defaultValue=""}={}){
    if($("dialog").open)return;
    // A confirmation applies only to the same selection and data the user reviewed.
    const snapshot=()=>scope==="library"?[]:scope==="favourites"?[game,favRev,favFile,current()]:
        [game,model.activeProfileId,generation,current(),catalogRev,change];
    const start=snapshot();
    $("modalTitle").textContent=title;$("modalText").textContent=message;
    $("modalField").replaceChildren();
    if(input)$("modalField").append(input);
    $("yes").textContent=okText;
    $("cancel").onclick=()=>$("dialog").close();
    function confirm(run){
        const value=input?.value.trim()||defaultValue;
        if(input&&!value){input.focus();return;}
        $("dialog").close();
        if(disconnected||(scope==="settings"&&saveError)||snapshot().some((v,i)=>v!==start[i]))return notify(t("mismatch"));
        run(value);
    }
    $("dialog").querySelector("form").onsubmit=e=>{
        e.preventDefault();
        confirm(action);
    };
    $("dialog").showModal();
    if(input)input.focus();else $("cancel").focus();
}
async function request(path,data,match,timeout=12000){
    const headers={};
    if(data){headers["Content-Type"]="application/json";headers["X-LocalRadio-Settings"]="2.4";}
    if(path==="personalization")for(const [g,v] of requiredLists)headers["X-LR-Inventory-"+g]=v;
    if(path==="favourites"&&data)for(const g of Object.keys(data.games))if(lists[g]?.version)headers["X-LR-Inventory-"+g]=lists[g].version;
    if(match)headers["If-Match"]='"'+match+'"';
    const response=await fetch(path.startsWith("/")?path:base+path,{cache:"no-store",
        method:data?"POST":"GET",headers,body:data?JSON.stringify(data):undefined,signal:timeout?AbortSignal.timeout(timeout):undefined});
    if(!response.ok){
        const detail=await response.json().catch(()=>({}));
        throw Object.assign(Error("HTTP "+response.status),{status:response.status,reason:detail.error});
    }
    return response.json();
}
function download(name,data){
    const a=node("a");a.href=URL.createObjectURL(new Blob([JSON.stringify(data,null,2)],{type:"application/json"}));
    a.download=name;a.click();setTimeout(()=>URL.revokeObjectURL(a.href),3000);
}
let dismissedUpdateTag = "";
try { dismissedUpdateTag = sessionStorage.getItem("lrng-dismissed-update") || ""; }
catch { /* The notice still works when browser storage is disabled. */ }

function renderUpdateBanner(){
    const update = meta.update;
    const visible = ready && !disconnected && model.automaticUpdates === false &&
        update?.tag && dismissedUpdateTag !== update.tag;
    $("updateBanner").hidden = !visible;
    if (!visible) return;
    $("updateBannerMessage").textContent = t("updateBanner", {version:update.version});
    $("updateReleaseLink").href = update.url;
    const close = t("closeOptions");
    $("dismissUpdateBanner").setAttribute("aria-label", close);
    $("dismissUpdateBanner").title = close;
}

function state(){
    $("boot").hidden=ready||disconnected;
    $("bar").hidden=$("layout").hidden=!ready;
    $("language").disabled=$("theme").disabled=!ready||disconnected||!!saveError;
    const error=saveError||(disconnected?"loadError":"");
    $("alert").hidden=!error;$("alert").firstElementChild.textContent=error?t(error):"";
    $("backup").hidden=!dirty();$("backup").textContent=t("backup");
    $("retry").hidden=saveError==="conflict"||saveError==="inventoryChanged";$("retry").textContent=t("retry");
    $("reload").hidden=!ready;$("reload").textContent=t("reload");
    $("status").textContent=error?"":writing||dirty()?t("saving"):confirmed?t("saved"):"";
    // A settings conflict must not block the independent favourites store.
    $("content").inert=$("bar").inert=disconnected;
    $("overviewReception").disabled=disconnected||!!saveError;
    $("showFavouriteListInPlayer").disabled=!ready||disconnected||!!saveError;
    $("automaticUpdates").disabled=!ready||disconnected||!!saveError;
    renderUpdateBanner();
    $("categories").inert=!!saveError;
    if(disconnected && $("dialog").open)$("dialog").close();
}
function stage(){
    // Combine rapid changes into one write and show the pending save immediately.
    change++;state();clearTimeout(timer);timer=setTimeout(save,260);
}
async function save(){
    if(writing||!dirty()||saveError||disconnected)return;
    writing=true;state();
    const snapshot=change;
    try{
        const sent=structuredClone(model);
        const result=await request("personalization",LRPolicy.delta(baseline,sent),revision);
        baseline=sent;
        revision=result.revision;confirmed=snapshot;
        // Confirm a category change only after the server saves the matching edit.
        if(genreNotice && genreNotice.change<=confirmed){
            const notice=genreNotice;genreNotice=undefined;
            notify(notice.message,notice.undo);
        }
        if(!dirty())requiredLists.clear();
    } catch(e){saveError=e.reason==="inventory_changed"?"inventoryChanged":e.status===412?"conflict":"writeError";}
    finally{
        writing=false;state();
        if(!saveError&&dirty())save();
    }
}
function applyLanguage(){
    const pref=model.languagePreference;
    const locale=pref==="app"?meta.language:pref==="system"?navigator.language:pref;
    lang=languageOf(locale);
    english=/^en-us$/i.test(locale)||locale==="en"&&/^en-us$/i.test(navigator.language)?"en-US":"en-GB";
    if(!bundles[lang])lang="en";
    try {
        placeLocale=Intl.getCanonicalLocales(String(locale||lang).replace(/_/g,"-"))[0];
        placeNames={english:new Intl.DisplayNames("en",{type:"region",fallback:"none"}),
            local:new Intl.DisplayNames(placeLocale,{type:"region",fallback:"none"})};
    }catch{placeLocale=lang;placeNames=null;}
    document.documentElement.lang=lang==="en"?english:lang;
    document.documentElement.dataset.theme=model.theme;
    document.title="Local Radio NG · "+t("settings");
    $("brandTitle").textContent=t("settings");
    document.querySelectorAll("[data-label]").forEach(n=>n.textContent=t(n.dataset.label));
    document.querySelectorAll("[data-placeholder]").forEach(n=>{n.placeholder=t(n.dataset.placeholder);n.setAttribute("aria-label",n.placeholder);});
    option($("language"),[["app",t("app")],["system",t("system")],...languageChoices],pref==="en"?english:pref);
    $("theme").textContent=model.theme==="light"?"☾ "+t("dark"):"☀ "+t("light");
    $("theme").setAttribute("aria-label",t("theme")+" · "+$("theme").textContent);
    for(const b of document.querySelectorAll(".help-dot"))b.setAttribute("aria-label",b.closest("legend,.field-title,h2,summary").firstElementChild.textContent);
    $("overviewFavouriteGame").setAttribute("aria-label",t("switchGame"));
    $("games").setAttribute("aria-label",t("switchGame"));
    $("menu").replaceChildren(...pages.map(id=>{const a=node("a",t(id));a.href="#"+id;return a;}));
    option($("filter"),[["all",t("all")],["fav",t("onlyFavorites")],["excluded",t("blocked")],["unknown",t("notAssigned")]],$("filter").value);
    for(const g of games)if(lists[g]?.loaded)indexList(lists[g],g);
    if($("search").value)search();
}
function label(item){
    if(!item)return "";
    // Keep official genre names across locales. Category names can be translated.
    if(!Array.isArray(item.genres))return item.label||item.id||"";
    return item["label_"+lang]||item.labels?.[lang]||bundles[lang]?.formats?.[item.id]||item.label||item.id||"";
}
// The city files declare ISO subdivision codes, including provinces and Mexican states.
const stateNames=new Map(`AL:Alabama|AK:Alaska|AZ:Arizona|AR:Arkansas|CA:California|CO:Colorado|CT:Connecticut|DE:Delaware|DC:District of Columbia|FL:Florida|GA:Georgia|HI:Hawaii|ID:Idaho|IL:Illinois|IN:Indiana|IA:Iowa|KS:Kansas|KY:Kentucky|LA:Louisiana|ME:Maine|MD:Maryland|MA:Massachusetts|MI:Michigan|MN:Minnesota|MS:Mississippi|MO:Missouri|MT:Montana|NE:Nebraska|NV:Nevada|NH:New Hampshire|NJ:New Jersey|NM:New Mexico|NY:New York|NC:North Carolina|ND:North Dakota|OH:Ohio|OK:Oklahoma|OR:Oregon|PA:Pennsylvania|RI:Rhode Island|SC:South Carolina|SD:South Dakota|TN:Tennessee|TX:Texas|UT:Utah|VT:Vermont|VA:Virginia|WA:Washington|WV:West Virginia|WI:Wisconsin|WY:Wyoming|CA-AB:Alberta|CA-BC:British Columbia|CA-MB:Manitoba|CA-NB:New Brunswick|CA-NL:Newfoundland and Labrador|CA-NS:Nova Scotia|CA-NT:Northwest Territories|CA-NU:Nunavut|CA-ON:Ontario|CA-PE:Prince Edward Island|CA-QC:Québec|CA-SK:Saskatchewan|CA-YT:Yukon|MX-AGU:Aguascalientes|MX-BCN:Baja California|MX-BCS:Baja California Sur|MX-CHH:Chihuahua|MX-DUR:Durango|MX-JAL:Jalisco|MX-JLS:Jalisco|MX-NAY:Nayarit|MX-SIN:Sinaloa|MX-SLP:San Luis Potosí|MX-SON:Sonora|MX-ZAC:Zacatecas`.split("|").map(value=>value.split(":")));
function stateOption(value) {
    const code=String(value||"").trim().toUpperCase().replace(/^US-/,'');
    if(!code)return null;
    const name=stateNames.get(code);
    if(name)return [code,name+" ("+code.split("-").at(-1)+")"];
    const known=[...stateNames].find(([,name])=>clean(name)===clean(value));
    return known?[known[0],known[1]+" ("+known[0].split("-").at(-1)+")"]:null;
}
const stationArtworkCacheUrl=url=>"/native-radio/v1/logo?warm=1&source="+encodeURIComponent(url);
function cachedStationArtwork(url){
    const known=logoSources.get(url);
    if(known&&known.retryAfter>Date.now())return known.result;
    const cached=stationArtworkCacheUrl(url);
    const entry={retryAfter:Infinity};
    entry.result=(async()=>{
        // The local cache shares a bounded queue with the overlay and can return 202 while loading.
        for(const delay of [0,400,850,1700,2500]){
            if(delay)await new Promise(resolve=>setTimeout(resolve,delay));
            const response=await fetch(cached,{signal:AbortSignal.timeout(2400)});
            if(response.status===202)continue;
            if(response.ok&&response.headers.get("Content-Type")?.startsWith("image/")){
                await response.arrayBuffer();
                entry.source=cached;
                return cached;
            }
            break;
        }
        return "";
    })().catch(()=>"").then(source=>{
        if(!source)entry.retryAfter=Date.now()+60000;
        return source;
    });
    if(logoSources.size>=512)logoSources.delete(logoSources.keys().next().value);
    logoSources.set(url,entry);
    return entry.result;
}
function stationArtwork(row,fallback="",index=Infinity){
    const box=node("span",null,"favourite-artwork"),initials=node("span",String(row?.name||fallback).trim().slice(0,2).toUpperCase()||"♪");
    box.setAttribute("aria-hidden","true");box.append(initials);
    const url=row?.logoUrl;
    if(!url)return box;
    const image=node("img");image.alt="";image.decoding="async";
    // Load the first visible rows immediately. Keep long results cheap to scroll.
    image.loading=index<8?"eager":"lazy";
    image.onload=()=>{initials.hidden=true;image.dataset.loaded="true";};
    box.append(image);
    async function useCache(){
        const source=await cachedStationArtwork(url);
        if(!box.isConnected)return;
        if(!source){image.remove();return;}
        image.onerror=()=>image.remove();
        image.src=source;
    }
    const known=logoSources.get(url);
    if(known?.source){
        image.onerror=()=>image.remove();
        image.src=known.source;
    }else if(url.startsWith("https:")||url.startsWith(location.origin+"/")){
        image.onerror=useCache;
        image.src=url;
    }else{
        // Use the browser's lazy loading for the first cache request too.
        image.onerror=useCache;
        image.src=stationArtworkCacheUrl(url);
    }
    return box;
}
function indexList(list,g){
    if(g!=="both"){combined=null;favouriteInventoryCache=null;}
    list.byId=new Map();list.byKey=new Map();list.logoByKey=new Map();list.areas=new Map();list.byArea=new Map();list.states=new Map();list.categories=new Map();list.genres=new Map();list.displayLocations=new Map();list.coverage=0;list.invalid=0;
    const placeTable=bundles[placeLocale.toLowerCase().split("-")[0]]?.places||{};
    for(const r of list.rows){
        if(list.byId.has(r.id))throw Error("Duplicate ID");
        list.byId.set(r.id,r);if(r.alias)list.byId.set(r.alias,r);
        const k=key(r.area,r.name),rowGame=g==="both"?r.source.game:g;
        r.game=rowGame;
        if(!list.byKey.has(k))list.byKey.set(k,r);
        else if(g!=="both"||list.byKey.get(k)?.game===rowGame)list.byKey.set(k,null);
        if(!list.areas.has(r.area))list.areas.set(r.area,r.areaLocation||r.location);
        if(!list.byArea.has(r.area))list.byArea.set(r.area,[]);
        list.byArea.get(r.area).push(r);
        r.pairs=formats(r.format,catalog);
        r.logoUrl=LRPolicy.logoUrl(r.logo||r.logoUrl,g_skinConfig["url-prefix"],location.origin);
        // A saved name may match duplicate catalogue rows. Use its logo only if the URLs agree.
        if(r.logoUrl){
            if(!list.logoByKey.has(k))list.logoByKey.set(k,r);
            else if(list.logoByKey.get(k)?.logoUrl!==r.logoUrl)list.logoByKey.set(k,null);
        }
        const state=rowGame==="ats"&&stateOption(r.stateCode||r.region);
        r.state=state?state[0]:"";
        if(state)list.states.set(...state);
        const abbreviation=state?state[0].split("-").at(-1):"";
        const areaName=r.areaLocation||r.location;
        const areaDisplay=LRPolicy.localizedPlaceLabel(areaName,r.areaEnglish,rowGame==="ets2"?r.areaCode:"",r.areaTranslations,
            placeLocale,placeNames,placeTable,r.areaLatin);
        r.locationDisplay=r.location===areaName?areaDisplay:LRPolicy.localizedPlaceLabel(r.location,r.locationEnglish,"",
            r.locationTranslations,placeLocale,placeNames,placeTable,r.locationLatin);
        if(abbreviation&&!r.location.toUpperCase().endsWith(", "+abbreviation))r.locationDisplay+=", "+abbreviation;
        if(!list.displayLocations.has(r.area)){
            const stateSuffix=abbreviation&&!areaName.toUpperCase().endsWith(", "+abbreviation)?", "+abbreviation:"";
            list.displayLocations.set(r.area,areaDisplay+stateSuffix);
        }
        if(r.pairs.length)list.coverage++;else if(r.format?.length)list.invalid++;
        const raw=[r.format].flat(Infinity).filter(value=>typeof value==="string"&&value.trim());
        r.labels=r.pairs.map(pair=>pair.map(id=>label(catalogNames[id])).join(" · ")).join(" / ")||raw.join(" / ");
        for(const [category,genre] of r.pairs){
            list.categories.set(category,label(catalogNames[category])||category);
            if(!genre)continue;
            if(!list.genres.has(category))list.genres.set(category,new Map());
            list.genres.get(category).set(genre,label(catalogNames[genre])||genre);
        }
        r.search=clean([r.name,r.locationDisplay,areaDisplay,r.area,r.broadcastBand||r.band,r.frequency,r.callsign,state?.[1],r.region,r.labels,...raw].join(" "));
    }
    for(const r of list.rows)r.ambiguous=g==="both"?r.source.ambiguous:list.byKey.get(key(r.area,r.name))===null;
    list.sorted=[...list.areas].sort((a,b)=>a[1].localeCompare(b[1],lang));
    list.loaded=true;
}
function install(data){
    catalog=null;catalogRev=data.catalogRevision;
    try {if(data.catalog)catalog=RadioFormats.setCatalog(data.catalog);}catch{}
    for(const k of Object.keys(catalogNames))delete catalogNames[k];
    if(catalog)for(const item of [...catalog.categories,...catalog.genres])catalogNames[item.id]=item;
    expanded.clear();selection.clear();
}
function loadOther(g){
    // Preview the station list in a sandbox until the player publishes its current inventory.
    return new Promise((resolve,reject)=>{
        const localName=g==="ats"?"stations-america.js":"stations-europe.js";
        const source=new URL(g_skinConfig[g].stations,location.href);
        if(meta.local.includes(g)&&source.pathname.endsWith("/"+localName))source.href=location.origin+"/stations/"+localName;
        if(source.origin!==location.origin&&source.protocol!=="https:")return reject();
        const places=new URL(g_skinConfig[g].map,location.href);
        const safePlaces=places.origin===location.origin||places.protocol==="https:"?places.href:"";
        const frame=node("iframe");
        frame.hidden=true;frame.setAttribute("sandbox","allow-scripts");frame.src="source.html";
        const timeout=setTimeout(()=>done(),17000);
        function done(rows){
            clearTimeout(timeout);window.removeEventListener("message",receive);frame.remove();
            if(Array.isArray(rows)&&rows.length>0&&rows.length<=50000)resolve(rows);else reject();
        }
        function receive(e){
            if(e.source===frame.contentWindow && e.origin==="null" && e.data?.game===g)done(e.data.rows);
        }
        window.addEventListener("message",receive);
        frame.onload=()=>frame.contentWindow.postMessage({game:g,url:source.href,places:safePlaces},"*");
        document.body.append(frame);
    });
}
async function loadList(g,force=false){
    const version=meta.inventory[g]||"";
    if(lists[g]?.version===version&&!force)return;
    const list=lists[g]={version,rows:[],areas:new Map(),byKey:new Map(),byId:new Map()};
    combined=null;
    if(game===g)resetSelection();
    try{
        const data=version?await request("inventory?game="+g):await loadOther(g);
        // A newer inventory request may have replaced this one while it was loading.
        if(lists[g]!==list)return;
        if(!data.every(r=>typeof r?.id==="string"&&typeof r.name==="string"&&typeof r.area==="string"&&typeof r.location==="string"))throw Error("invalid list");
        list.rows=data;indexList(list,g);
    }catch{list.rows=[];list.failed=true;combined=null;}
    if(lists[g]===list&&ready)focusBack(render);
}
async function getFavorites(){
    const seq=++favRead;
    try {
        const result=await request("favourites");
        if(seq===favRead&&!favBusy)setFavorites(result);
    }catch{if(seq===favRead)favError=true;}
}
function setFavorites(data){
    snapshots=data.games;
    favRev=data.revision;
    projectFavourites();
}
function projectFavourites(){
    fav=Object.create(null);preferredFavourites=Object.create(null);favIndex.clear();
    const scope=fileGame(),selected=snapshots[scope];
    favFile=selected?.file||"";
    favError=!!selected?.invalidAreas?.length;
    const order=selected?.favourites?._genreOrder;
    favouriteGenreOrder=Array.isArray(order)?order.filter(id=>typeof id==="string"):[];
    // The Stations filter indexes both active lists. The editor sees only its chosen file.
    for(const g of activeGames()){
        const doc=snapshots[g]?.favourites||{};
        for(const [area,values] of Object.entries(doc)){
            if(area.startsWith("_")||area.toLowerCase()==="listname"||!(typeof values==="string"||Array.isArray(values)))continue;
            const id=scopedArea(g,area);
            for(const name of [values].flat())if(typeof name==="string"&&name)favIndex.set(key(id,name),{area:id,name});
            if(g!==scope)continue;
            fav[id]=values;
            if(typeof doc._preferred?.[area]==="string")preferredFavourites[id]=doc._preferred[area];
        }
    }
}
function selectLibraryGame(g){
    if(!games.includes(g)||favBusy)return;
    libraryGame=g;projectFavourites();render();
}
function chooseGame(override){
    // A simulator transition wins over a manual view. Without a simulator both catalogues are shown.
    const detected=games.includes(meta.simulator)?meta.simulator:"both";
    if(detected!==simulator){simulator=detected;gameOverride=undefined;}
    if(override)gameOverride=override;
    const next=gameOverride||simulator;
    if(game===next)return false;
    game=next;
    if(games.includes(next))libraryGame=next;
    projectFavourites();clearFilters();
    return true;
}
async function sync(){
    if(checking)return;
    checking=true;
    const readRev=revision;
    try{
        const d=await request("bootstrap?"+new URLSearchParams({revision:revision||"",catalog:catalogRev||""}));
        if(d.version!=="2.4")throw Error("version");
        let redraw=!ready||disconnected||meta.language!==d.language||meta.player!==d.player;
        disconnected=false;
        meta=d;
        if(chooseGame())redraw=true;
        // Apply newer server data only when it can be accepted without discarding local edits.
        if(d.settings&&readRev===revision){
            if(dirty()||writing){if(!writing)saveError="conflict";}
            else {
                model=d.settings;baseline=structuredClone(model);revision=d.revision;generation++;$("toast").hidden=true;
                redraw=true;resetSelection();
            }
        }
        if(catalogRev!==d.catalogRevision){install(d);redraw=true;}
        if(redraw)applyLanguage();
        if(!favBusy&&(favRev!==d.favourites||favError)){
            await getFavorites();redraw=true;
        }
        favouriteManager.poll();
        ready=true;
        for(const g of games)if(lists[g]?.version!==(d.inventory[g]||"")||lists[g]?.failed){
            loadList(g,!!lists[g]?.failed);redraw=true;
        }
        if(saveError==="writeError"&&d.revision===revision){saveError="";redraw=true;}
        if(redraw)focusBack(render);
        if(!saveError&&dirty()&&!writing)save();
    }catch(e){console.warn("Settings",e);disconnected=true;}
    finally{checking=false;state();}
}


function resetSelection(){
    selection.clear();shown=60;
}
function hasGenres(){
    return game!=="ets2" && !!catalog && lists.ats?.coverage>0 && catalog.games?.ats?.genreFilters!==false;
}
function listNotice(){
    const area=$("inventory"),list=current();
    area.replaceChildren();
    area.hidden=page()!=="stations"||list.loaded&&!favError;
    if(area.hidden)return;
    if(!list.loaded){
        area.append(t(list.failed?"missingList":"loading"));
        if(list.failed)area.append(" ",button(t("retry"),()=>{for(const g of activeGames())if(lists[g]?.failed)loadList(g,true);render();}));
    }
    if(favError)area.append(node("p",t("favError"),"warn"));
}
function render(){
    const p=page();
    $("heading").textContent=t(p);
    for(const id of pages)$(id).hidden=p!==id;
    for(const a of $("menu").children)if(a.hash==="#"+p)a.setAttribute("aria-current","page");else a.removeAttribute("aria-current");
    document.querySelectorAll("[data-game]").forEach(b=>b.setAttribute("aria-pressed",b.dataset.game===game));
    listNotice();
    if(p==="overview")overview();
    if(p==="stations"){selectors();stations();}
    if(p==="categories")genrePanel();
    if(p==="favorites")favouriteManager.render();
    if(p==="events")readEvents();
    $("eventLog").setAttribute("aria-label",t("events"));
    state();
}
function overview(){
    const el=$("overviewRows"),list=current();
    $("showFavouriteListInPlayer").checked=model.showFavouriteListInPlayer!==false;
    $("automaticUpdates").checked=model.automaticUpdates!==false;
    el.replaceChildren();
    $("overviewAtsBands").hidden=game==="ets2";
    if(game!=="ets2"){
        const bands=canonical(rules("ats"),catalog).bands;
        $("atsBandChoices").replaceChildren(...LRPolicy.atsBands.map(band=>check(band,!bands.has(band),on=>{
            edit(st=>{
                st.blockedBands=LRPolicy.atsBands.filter(value=>value===band?!on:bands.has(value));
            },t(on?"filterEnabled":"filterDisabled",{name:band}),true,["ats"]);
        },"ats-band-"+band)));
    }
    const reception=new Set(model.blockedReceptionLevels||[]);
    $("receptionChoices").replaceChildren(...LRPolicy.receptionLevels.map(level=>{
        const text=t(level===1?"receptionBar":"receptionBars",{count:fmt(level)});
        const choice=check(text,!reception.has(level),on=>{
            if(on)reception.delete(level);else reception.add(level);
            model.blockedReceptionLevels=LRPolicy.receptionLevels.filter(value=>reception.has(value));
            stage();
        },"reception-level-"+level);
        const description=t(`receptionLevel${level}Help`);
        choice.title=fmt(level)+"/5 · "+description;
        choice.firstElementChild.setAttribute("aria-description",description);
        const image=node("img",null,"reception-choice-icon");
        image.src="/lib/img/signal/"+level+".png";image.alt="";
        choice.replaceChild(image,choice.lastChild);
        const value=node("span",fmt(level)+"/5");
        value.setAttribute("aria-hidden","true");
        choice.append(value);
        return choice;
    }));
    function row(title,value,dest,filter){
        const line=node("div",null,"overview-row");
        const action=button(title,()=>{
            clearFilters();
            if(filter){$("filter").value=filter;searchPickers.get("filter")?.();}
            navigate(dest);
        });
        line.append(action,node("span",value));
        el.append(line);
    }
    row(t("stations"),list.loaded?fmt(list.rows.length):"–","stations","all");
    row(t("excludedStations"),fmt(activeGames().reduce((sum,g)=>sum+rules(g).excludedIds.length,0)),"stations","excluded");
    if(game!=="ets2"){
        const {categories,genres}=canonical(rules(),catalog);
        const names=[...new Set([...categories,...genres])].map(id=>label(catalogNames[id])||id)
            .sort((a,b)=>a.localeCompare(b,lang)).join(", ");
        row(t("disabledFormats"),names||t("noneDisabled"),"categories");
    }
    favouriteManager.renderFiles();
}
function edit(fn,message,confirmOnSave=false,targets=[game==="both"?"ats":game]){
    if(disconnected||saveError)return;
    // Snapshot the current game's rules for size validation and for undoing this specific edit.
    const id=model.activeProfileId, target=game, before=structuredClone(profile().games);
    for(const g of targets)fn(rules(g),g);
    if(targets.some(g=>rules(g).excludedIds.length>50000)||new Blob([JSON.stringify(model)]).size>maxBytes){
        profile().games=before;render();return notify(t("tooLarge"));
    }
    stage();
    if(message){
        const ver=change,when=generation;
        const undo=()=>{
            if(ver!==change||when!==generation||id!==model.activeProfileId||target!==game||saveError||disconnected)return notify(t("mismatch"));
            profile().games=before;stage();render();
        };
        if(confirmOnSave)genreNotice={change:ver,message,undo};
        else notify(message,undo);
    }
    focusBack(render);
}
function changeGenres(fn,message){
    const rule=canonical(rules(),catalog);
    fn(rule);
    edit(st=>{
        st.blockedCategories=[...rule.categories];st.blockedGenres=[...rule.genres];
        // Once an old rule is represented by a catalogue ID, clear its fallback entry to avoid reapplying it.
        for(const id of rule.convertedLegacyFilters)delete st.legacyUnmappedGenres[id];
    },message,true);
}
function genrePanel(){
    const available=hasGenres();
    $("genrePanel").hidden=!available;$("noGenres").hidden=available;
    $("noGenres").textContent=t(game==="ets2"?"atsGenresOnly":"catalogMissing");
    if(!available)return;
    const {genres,categories}=canonical(rules(),catalog);
    const used=lists.ats.categories, usedGenres=lists.ats.genres;
    const any=[...used].some(([id])=>categories.has(id))||[...usedGenres.values()].some(list=>[...list.keys()].some(id=>genres.has(id)));
    const action=t(any?"enableAll":"disableAll");
    $("allGenres").textContent=action;
    $("allGenres").onclick=()=>ask(action,t("categoriesIntro"),()=>changeGenres(r=>{
        for(const id of used.keys())any?r.categories.delete(id):r.categories.add(id);
        for(const list of usedGenres.values())for(const id of list.keys())r.genres.delete(id);
    },t(any?"filtersEnabled":"filtersDisabled")),null,any?{okText:"OK"}:undefined);
    const q=clean($("genreQuery").value);
    const box=$("genres");box.replaceChildren();
    for(const c of catalog.categories){
        if(!used.has(c.id))continue;
        const ids=[...(usedGenres.get(c.id)?.keys()||[])];
        const name=label(c),hits=categoryGenreMatches(q,name,ids.map(id=>[id,label(catalogNames[id])]));
        if(q&&!hits.length&&!clean(name).includes(q))continue;
        const off=categories.has(c.id),active=off?0:ids.filter(id=>!genres.has(id)).length;
        const show=expanded.has(c.id)||!!q;
        const toggle=()=>{
            if(q)$("genreQuery").value="";
            if(show)expanded.delete(c.id);else expanded.add(c.id);
            focusBack(genrePanel);
        };
        const set=on=>changeGenres(r=>{
            if(on)r.categories.delete(c.id);else r.categories.add(c.id);
            if(!c.reuseAllGenres)for(const id of c.genres)r.genres.delete(id);
        },t(on?"filterEnabled":"filterDisabled",{name:label(c)}));
        box.append(categoryHeader({id:c.id,name:label(c),open:show,expandable:!!ids.length,onToggle:toggle,
            count:ids.length?active+" / "+ids.length:"",checked:!off,mixed:!off&&active<ids.length,onChange:set,
            onStations:()=>{clearFilters();categoryFilter=c.id;navigate("stations");}}));
        if(!show||!hits.length)continue;
        const children=node("div",null,"children");
        if(c.reuseAllGenres)children.append(node("p",t("shared")));
        for(const [id,title] of hits){
            const item=check(title,!off&&!genres.has(id),on=>changeGenres(r=>{
                if(on){
                    if(r.categories.has(c.id)&&!c.reuseAllGenres)for(const child of c.genres)r.genres.add(child);
                    r.categories.delete(c.id);r.genres.delete(id);
                }else r.genres.add(id);
            },t(on?"filterEnabled":"filterDisabled",{name:label(catalogNames[id])})),"child"+c.id+"-"+id);
            if(off&&c.reuseAllGenres)item.firstChild.disabled=true;
            children.append(item);
        }
        box.append(children);
    }
    if(!box.children.length)box.append(node("p",t("noResults")));
}
const sortedOptions=entries=>[...(entries||[])].sort((a,b)=>a[1].localeCompare(b[1],lang));
function genreSelector(){
    const l=current(),categories=selected($("stationCategory")),select=$("stationFormat");
    const combined=new Map();
    for(const [category,genres] of l.genres||[])
        if(!categories.length||categories.includes(category))for(const [id,name] of genres)combined.set(id,name);
    option(select,sortedOptions(combined),selected(select));
    select.disabled=!combined.size;
}
function selectors(){
    const l=current();
    $("stationAreaLabel").textContent=t(game==="ats"?"city":game==="both"?"cityOrArea":"area");
    option($("area"),sortedOptions(l.displayLocations),selected($("area")));
    $("stateField").hidden=game==="ets2";
    $("bandField").hidden=game==="ets2";
    $("stationFormatFilters").classList.toggle("with-band",game!=="ets2");
    option($("stationBand"),LRPolicy.atsBands.map(band=>[band,band]),selected($("stationBand")));
    option($("stationState"),sortedOptions(l.states),selected($("stationState")));
    option($("stationCategory"),sortedOptions(l.categories),selected($("stationCategory")));
    $("stationCategory").disabled=!l.categories?.size;
    genreSelector();
}
const isFav=r=>favIndex.has(key(scopedArea(r.game,r.area),r.name))&&lists[r.game]?.byKey.get(key(r.area,r.name))!==null;
function toggleExclusions(rows,exclude){
    const targets=[...new Set(rows.map(r=>r.game))];
    for(const g of targets)if(lists[g]?.version&&!requiredLists.has(g))requiredLists.set(g,lists[g].version);
    edit((st,g)=>{
        const set=new Set(st.excludedIds);
        for(const row of rows.filter(r=>r.game===g)){
            const r=row.source||row;
            if(exclude)set.add(r.id);
            else {set.delete(r.id);if(r.alias)set.delete(r.alias);}
        }
        st.excludedIds=[...set];selection.clear();
    },t(exclude?"excluded":"allowed")+" · "+fmt(rows.length),false,targets);
}
function stationRow(r,policy,selectable,index){
    const row=node("div",null,"row"), title=node("div",r.name,"details");
    const favorite=isFav(r),excluded=policy.excluded(r.source||r),blocked=r.game==="ats"&&hasGenres()&&policy.blocked(r.pairs);
    const bandBlocked=r.game==="ats"&&policy.bands.has(r.broadcastBand);
    const ambiguous=lists[r.game]?.byKey.get(key(r.area,r.name))===null;
    const extra=[game==="both"?r.game.toUpperCase():"",r.locationDisplay,r.callsign,r.broadcastBand||r.band,r.frequency,ambiguous?"#"+(r.sourceIndex+1):""].filter(Boolean);
    title.append(node("small",extra.join(" · ")));
    if(r.labels)title.append(node("small",r.labels,"station-format"));
    if($("showStationLogos").checked)row.append(stationArtwork(r,"",index));
    if(selectable){
        const pick=check(r.name,selection.has(r.id),on=>{
            if(on)selection.add(r.id);else selection.delete(r.id);updateBulk();
        },"pick"+r.id).firstChild;
        row.append(pick);
    }
    const actions=node("div",null,"actions");
    const exclusion=button(t(excluded?"restore":"exclude"),()=>excluded?confirmRestore([r]):toggleExclusions([r],true),
        excluded?"":"danger","exclude"+r.id);
    exclusion.disabled=!!saveError;
    actions.append(exclusion);
    row.append(title,node("span",t(excluded?"excluded":bandBlocked?"filtered":blocked?(favorite?"favoriteOverride":"filtered"):"allowed"),"state"),actions);

    return row;
}
let matches=[],visible=[];
function stations(){
    const l=current(),policies=Object.fromEntries(activeGames().map(g=>[g,canonical(rules(g),catalog)])),filter=$("filter").value;
    const q=clean($("stationQuery").value).split(/\s+/),areas=selected($("area"));
    const states=selected($("stationState")),categories=selected($("stationCategory")),genres=selected($("stationFormat"));
    const bands=selected($("stationBand"));
    const category=$("categoryFilter");category.hidden=!categoryFilter;
    category.firstElementChild.textContent=label(catalogNames[categoryFilter]);
    matches=l.rows.filter(r=>(!areas.length||areas.includes(r.area))&&(!states.length||states.includes(r.state))&&
        (!bands.length||bands.includes(r.broadcastBand))&&
        (!categories.length&&!genres.length||r.pairs.some(([category,genre])=>(!categories.length||categories.includes(category))&&(!genres.length||genres.includes(genre))))&&(!categoryFilter||r.pairs.some(([id,genre])=>id===categoryFilter&&(!genre||!policies[r.game].genres.has(genre))))&&q.every(term=>r.search.includes(term))&&
        (filter==="all"||filter==="fav"&&isFav(r)||filter==="excluded"&&policies[r.game].excluded(r.source||r)||filter==="unknown"&&!r.pairs.length));
    const ids=new Set(matches.map(r=>r.id));
    selection=new Set([...selection].filter(id=>ids.has(id)));
    visible=matches.slice(0,shown);
    $("rows").replaceChildren(...visible.map((r,index)=>stationRow(r,policies[r.game],true,index)));
    if(!matches.length&&l.loaded)$("rows").append(node("p",t("none")));
    if(filter==="excluded"&&l.loaded&&!categoryFilter&&!states.length&&!bands.length&&!categories.length&&!genres.length&&!areas.length&&!$("stationQuery").value){
        const orphan=activeGames().flatMap(g=>rules(g).excludedIds.filter(id=>!lists[g]?.byId.has(id)).map(id=>({id,game:g,name:id})));
        if(orphan.length){
            $("rows").append(node("h3",t("unresolved")+" · "+orphan.length));
            for(const entry of orphan.slice(0,shown)){
                const line=node("div",entry.name,"row");
                const restore=button(t("restore"),()=>confirmRestore([entry]));
                restore.disabled=!!saveError;line.append(restore);$("rows").append(line);
            }
            if(orphan.length>shown)$("rows").append(button(t("more"),()=>{shown+=60;stations();}));
        }
    }
    $("more").hidden=shown>=matches.length;
    updateBulk();
}
function updateBulk(){
    const el=$("bulk"),sum=$("summary");
    sum.replaceChildren(node("span",t(matches.length===1?"matchesOne":"matches",{count:fmt(visible.length),total:fmt(matches.length)})));
    el.replaceChildren();
    if(!visible.length)return;
    const all=check(t(visible.length===1?"visibleOne":"visible",{count:fmt(visible.length)}),visible.every(r=>selection.has(r.id)),on=>{
        for(const r of visible)if(on)selection.add(r.id);else selection.delete(r.id);
        focusBack(stations);
    },"selectAll");
    all.firstChild.indeterminate=!all.firstChild.checked&&visible.some(r=>selection.has(r.id));
    sum.append(all);
    if(matches.length>visible.length)sum.append(button(t("allMatches")+" ("+fmt(matches.length)+")",()=>{
        selection=new Set(matches.map(r=>r.id));stations();
    }));
    if(selection.size)el.append(node("span",t(selection.size===1?"selectedOne":"selected",{count:fmt(selection.size)})));
    const policies=Object.fromEntries(activeGames().map(g=>[g,canonical(rules(g),catalog)]));
    const missingInventory=rows=>rows.some(r=>!lists[r.game]?.version);
    if(selection.size)for(const [id,flag] of [["exclude",true],["restore",false]]){
        const affected=matches.filter(r=>selection.has(r.id)&&canonicalForRow(r)!==flag);
        const b=button(t(id),()=>flag?ask(t(id),t("confirmCount")+" · "+affected.length+"\n"+affected.slice(0,5).map(r=>r.name).join("\n"),
            ()=>toggleExclusions(affected,true)):confirmRestore(affected),flag?"danger":"");
        b.disabled=!affected.length||missingInventory(affected)||!!saveError;
        if(missingInventory(affected))b.title=t("preview");el.append(b);
    }
    function canonicalForRow(r){return policies[r.game].excluded(r.source||r);}

}
function confirmRestore(rows){
    ask(t("restore"),t("restoreConfirm")+"\n"+rows.slice(0,5).map(r=>r.name).join("\n"),
        ()=>toggleExclusions(rows,false),null,{okText:"OK"});
}


function names(area){
    if(!Object.hasOwn(fav,area))return [];
    return Array.isArray(fav[area])?[...fav[area]]:typeof fav[area]==="string"&&fav[area]?[fav[area]]:[];
}
async function mutate(changes,undoable=false,genreOrder){
    // Send only touched areas with the last known revision so other tabs can safely edit the shared store.
    if(favBusy||favError||disconnected)return;
    const before=changes.map(x=>({area:x.area,names:names(x.area),preferred:Object.hasOwn(preferredFavourites,x.area)?preferredFavourites[x.area]:null}));
    const scope=fileGame(),previousOrder=genreOrder===undefined?undefined:favouriteGenreOrder.slice();
    favBusy=true;favRead++;
    try{
        const groups={};
        for(const item of changes){
            const g=areaGame(item.area);
            (groups[g]??={changes:[]}).changes.push({...item,area:rawArea(item.area)});
        }
        if(genreOrder!==undefined)(groups[scope]??={changes:[]}).genreOrder=genreOrder;
        const result=await request("favourites",{revision:favRev,games:groups});
        setFavorites(result);const saved=favRev,savedGame=game;
        selection.clear();
        notify(t("savedFav"),undoable?()=>saved===favRev&&scope===fileGame()&&game===savedGame?mutate(before,false,previousOrder):notify(t("favConflict")):null);
    }catch(e){
        favBusy=false;await getFavorites();
        notify(t(e.reason==="inventory_changed"?"mismatch":e.status===412?"favConflict":"writeError"));
        if(e.reason==="inventory_changed")sync();
    }finally{
        favBusy=false;
        if(page()==="favorites")favouriteManager.refreshAfterEdit(()=>focusBack(render));
        else focusBack(render);
    }
}
async function favouriteFileAction(run,message){
    if(favBusy||disconnected)return false;
    favBusy=true;favRead++;
    try {
        await run();
        if(message)notify(t(message));
        return true;
    }catch(e){
        notify(t(e.reason==="file_exists"?"fileExists":e.status===412?"favConflict":e.status===413?"tooLarge":
            e.status===400?"invalidFavouriteFile":"writeError"));
        return false;
    }finally{
        favBusy=false;
        await getFavorites();
        focusBack(render);
    }
}
function navigate(id,focus){
    $("results").hidden=true;$("search").value="";
    if(page()!==id)location.hash=id;
    if(focus)setTimeout(()=>$(focus).focus(),30);
}
// Request the native browser picker while user activation is still available.
// Other browsers use the attachment response and their configured download folder.
async function exportLogs(){
    const target=base+"logs-export";
    if(!window.showSaveFilePicker){
        const link=node("a");link.href=target;link.download="";link.click();return;
    }
    $("exportLogs").disabled=true;
    try{
        const handle=await window.showSaveFilePicker({startIn:"downloads",suggestedName:"LocalRadioNG-Logs-"+new Date().toISOString().slice(0,19).replace(/[:T]/g,"-")+".zip",
            types:[{description:"ZIP",accept:{"application/zip":[".zip"]}}]});
        const response=await fetch(target,{cache:"no-store"});
        if(!response.ok||!response.headers.get("content-type")?.startsWith("application/zip"))throw Error("ZIP");
        await response.body.pipeTo(await handle.createWritable());
    }catch(error){if(error.name!=="AbortError")notify(t("exportLogsError"));}
    finally{$("exportLogs").disabled=false;}
}
function setupHelp(){
    const buttons=document.querySelectorAll(".help-dot");
    for(const button of buttons){
        const hide=()=>button.setAttribute("aria-expanded","false");
        const show=()=>{
            const tip=button.nextElementSibling,box=button.getBoundingClientRect();
            const top=box.bottom+8;
            for(const b of buttons)b.setAttribute("aria-expanded",String(b===button));
            tip.style.left=Math.max(12,Math.min(innerWidth-tip.offsetWidth-12,box.left-12))+"px";
            tip.style.top=(top+tip.offsetHeight<innerHeight?top:Math.max(8,box.top-tip.offsetHeight-8))+"px";
        };
        button.onfocus=button.onmouseenter=show;
        button.onclick=event=>{
            // A help button inside a summary should never toggle the generator.
            event.preventDefault();
            show();
        };
        button.onblur=hide;
        button.onmouseleave=()=>{if(document.activeElement!==button)hide();};
        button.onkeydown=e=>{if(e.key==="Escape")hide();};
        // A browser may finish scrolling a button into view just after its
        // click. Keep the tooltip anchored until the button leaves the viewport.
        const reposition=()=>{
            if(button.getAttribute("aria-expanded")!=="true")return;
            const box=button.getBoundingClientRect();
            if(box.bottom<=0||box.top>=innerHeight)hide();else show();
        };
        window.addEventListener("scroll",reposition,{passive:true});
        window.addEventListener("resize",reposition);
    }
}
async function readEvents(){
    if(eventsReading||document.hidden||page()!=="events")return;
    eventsReading=true;
    const log=$("eventLog"),status=$("eventStatus");
    try{
        const {text}=await request("logs",null,null,4500);
        if(text!==log.textContent){
            const follow=log.scrollHeight-log.scrollTop-log.clientHeight<24;
            log.textContent=text;
            if(follow)log.scrollTop=log.scrollHeight;
        }
        status.textContent=text?"":t("noEvents");status.hidden=!!text;
    }catch{
        status.textContent=t("eventsUnavailable");status.hidden=false;
    }finally{eventsReading=false;}
}
function search(){
    const q=clean($("search").value),r=$("results");r.hidden=!q;r.replaceChildren();
    if(!q)return;
    const items=[...pages.map(p=>[p,p,"heading"]),["overview","language","language"],["overview","theme","theme"],
        ["stations","exclude","stationQuery"],["favorites","manageFavorites","favouriteArea"]];
    if(hasGenres())items.push(["categories","genres","genreQuery"]);
    for(const [id,k,target] of items)if(clean(t(k)).includes(q))r.append(button(t(k),()=>navigate(id,target)));
    if(!r.children.length)r.append(node("p",t("noResults")));
}


function clearFilters(){
    resetSelection();expanded.clear();categoryFilter="";
    for(const id of ["area","stationState","stationBand","stationCategory","stationFormat"])$(id).selectedIndex=-1;
    for(const id of ["stationQuery","genreQuery"])$(id).value="";
    $("filter").value="all";
    for(const update of searchPickers.values())update();
}
function listen(){
    $("automaticUpdates").onchange = event => {
        model.automaticUpdates = event.target.checked;
        stage();
    };
    $("dismissUpdateBanner").onclick = () => {
        dismissedUpdateTag = meta.update?.tag || "";
        try { sessionStorage.setItem("lrng-dismissed-update", dismissedUpdateTag); }
        catch { /* The current page retains the dismissal. */ }
        renderUpdateBanner();
    };
    $("showFavouriteListInPlayer").onchange=event=>{
        model.showFavouriteListInPlayer=event.target.checked;
        stage();
    };
    $("language").onchange=()=>{
        model.languagePreference=$("language").value;applyLanguage();stage();render();
    };
    $("theme").onclick=()=>{
        model.theme=model.theme==="light"?"dark":"light";applyLanguage();stage();render();
    };
    for(const b of document.querySelectorAll("[data-game]"))b.onclick=()=>{
        chooseGame(b.dataset.game);render();
    };
    setupHelp();$("exportLogs").onclick=exportLogs;
    $("overviewFavouriteGame").onchange=e=>selectLibraryGame(e.target.value);
    $("manageOverviewFavourites").onclick=()=>navigate("favorites");
    $("openLogs").onclick=async()=>{
        try{await request("open-logs",{});}catch{notify(t("folderUnavailable"));}
    };
    for(const field of document.querySelectorAll('input[type="search"]'))LRPicker.disableSuggestions(field);
    $("stationQuery").oninput=()=>{
        clearTimeout(queryTimer);queryTimer=setTimeout(()=>{resetSelection();stations();},125);
    };
    $("genreQuery").oninput=genrePanel;
    for(const id of ["area","filter","stationState","stationBand","stationFormat"])$(id).onchange=()=>{resetSelection();stations();};
    $("stationCategory").onchange=()=>{genreSelector();resetSelection();stations();};
    $("showStationLogos").onchange=stations;
    $("categoryFilter").lastElementChild.onclick=()=>{categoryFilter="";resetSelection();stations();};
    for(const select of document.querySelectorAll("select")){
        if(select.id==="overviewFavouriteGame")continue;
        const searchKey=select.id.endsWith("FavouriteFile")?"searchFavouriteList":"searchOptions";
        searchPickers.set(select.id,LRPicker.select(select,{empty:()=>t("noResults"),search:()=>t(searchKey),count:n=>n?t("multipleSelected",{count:fmt(n)}):t("all")}));
    }
    $("more").onclick=()=>{shown+=60;stations();};
    $("retry").onclick=async()=>{
        saveError="";await sync();
        if(!disconnected)for(const g of games)if(lists[g]?.failed)loadList(g,true);
    };
    $("backup").onclick=()=>download("local-radio-draft.json",model);
    $("reload").onclick=()=>{
        if(dirty()&&!confirm(t("unsavedExit")))return;
        confirmed=change;location.reload();
    };
    favouriteManager=LRFavourites.mount({$,t,fmt,label,node,button,check,option,notify,ask,download,request,names,mutate,fileAction:favouriteFileAction,selectLibraryGame,stationArtwork,categoryHeader,categoryGenreMatches,
        state:()=>({lang,game,scope:fileGame(),snapshots,lists,inventory:favouriteInventory(),generatorInventory:current(),
            catalogNames,catalog,fav,favFile,favRev,favBusy,favError,favouriteGenreOrder,preferredFavourites})});
    $("search").oninput=search;
    $("search").onkeydown=e=>{
        if(e.key==="Enter")$("results").querySelector("button")?.click();
        if(e.key==="Escape")$("results").hidden=true;
    };
    document.addEventListener("click",e=>{if(!$("lookup").contains(e.target))$("results").hidden=true;});
    document.addEventListener("keydown",e=>{
        if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==="k"){e.preventDefault();$("search").focus();}
    });
    window.addEventListener("hashchange",()=>{
        if(!ready)return;
        render();$("heading").focus({preventScroll:true});window.scrollTo(0,0);
    });
    window.addEventListener("beforeunload",e=>{
        if(dirty()||favBusy){e.preventDefault();e.returnValue="";}
    });
    document.addEventListener("visibilitychange",()=>{
        if(document.hidden){clearTimeout(timer);save();}else sync();
    });
    window.addEventListener("online",sync);
}
lang=languageOf(navigator.language);
try{
    const available=await Promise.allSettled(languages.map(async l=>{
        bundles[l]=await request("/settings/i18n/"+l+".json");
    }));
    if(!bundles.en)throw Error("English fallback unavailable");
    if(available.some(x=>x.status==="rejected"))console.warn("Settings language file missing");
    listen();await sync();
    setInterval(()=>{if(!document.hidden)sync();},5000);
    setInterval(readEvents,2400);
}catch{
    $("boot").textContent="Local Radio NG · Language files unavailable / Sprachdateien fehlen";
    $("boot").append(" ",button("Reload / Neu laden",()=>location.reload()));
}
})();

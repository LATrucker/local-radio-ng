'use strict';
// Exercise the real HTTP listener and a disposable, offline library. Never touch a live user folder.
const assert=require("node:assert/strict"),path=require('node:path'),fs=require('node:fs');
const {chromium}=require("playwright"),{spawn,execFileSync}=require("node:child_process");
const bin=path.resolve(process.env.LR_RELEASE_DIR||'server/ETS2 Local Radio desktop/bin/x86/Release');
const root=process.env.LR_TEST_DIR||require('node:os').tmpdir();
const runtime=process.env.MONO;
const command=(name,args)=>runtime?[runtime,name,...args]:[path.join(cwd,name),...args];
const cwd=fs.mkdtempSync(path.join(root,'verify-')),read=n=>JSON.parse(fs.readFileSync(path.join(cwd,"favourites",n)));
const put=(n,d)=>fs.writeFileSync(path.join(cwd,n),typeof d==="string"?d:JSON.stringify(d));
const wait=ms=>new Promise(r=>setTimeout(r,ms));
(async()=>{
 // Copy just the web and runtime files into the sandbox. Never launch the user's installed server.
 for(const item of fs.readdirSync(bin)) {
    if(item==='LocalRadioNG.exe'||item.endsWith('.dll')||item.endsWith('.config')||item==='web')
        fs.cpSync(path.join(bin,item),path.join(cwd,item),{recursive:true,
            filter:file=>!file.endsWith('.pmtiles')&&path.basename(file)!=='custom.js'});
 }
 if(runtime)fs.copyFileSync(path.join(bin,'SettingsHost.exe'),path.join(cwd,'SettingsHost.exe'));
 else execFileSync(process.env.CSC||'csc.exe',['/nologo','/platform:x86','/r:LocalRadioNG.exe',
     '/out:SettingsHost.exe',path.resolve(__dirname,'SettingsHost.cs')],{cwd});
 put(".settings-test-only","test");
 put("favourites.json",{dallas:["Star","Orphan Radio"],germany:"Welle",lostcity:"Ghost",christmas:"Test",_preferred:{dallas:"Star",germany:"Welle"},_genreOrder:["pop/chr"]});
 fs.mkdirSync(path.join(cwd,"favourites"));
 put("favourites/favourites_mix.json",{_listName:"Mix",dallas:"Dance",germany:"Welle 2"});
 put("favourites/favourites-default.txt","favourites_mix.json");
 const run=(...args)=>{const [exe,...argv]=command("LocalRadioNG.exe",args);execFileSync(exe,argv,{cwd});};
 run("--prepare-favourites");run("--prepare-favourites");
 assert.equal(read("favourites_ets2.json").germany,"Welle");
 assert.equal(read("favourites_mix_ats.json").dallas,"Dance");
 assert(!read("favourites_ats.json").germany);
 assert(!read("favourites_ets2.json").dallas);
 assert.deepEqual(read("favourites_ats.json")._preferred,{dallas:'Star'});
 assert(read("favourites.json.before-split.bak").dallas);
 put("legacy.json",{dallas:"Old Radio",france:"Paris"});
 run("--import-local-radio-410",path.join(cwd,"legacy.json"));
 assert.equal(read("favourites_ets2.json").france,"Paris");
 assert(read("favourites_ats.json").dallas.includes("Old Radio"));
 assert.equal(read("favourites_4.1.0.bak.json").france,"Paris");
 assert.equal(JSON.parse(fs.readFileSync(path.join(cwd,"legacy.json"),"utf8")).france,"Paris");
 console.log("OK setup, repeat migration, NG and 4.1.0 import, originals, backups");
 const [exe,...args]=command('SettingsHost.exe',process.env.LR_TEST_PORT?[process.env.LR_TEST_PORT]:[]);
 const host=spawn(exe,args,{cwd,windowsHide:true,stdio:['pipe','pipe','inherit']});
 let browser;
 try {
 const port=await new Promise((resolve,reject)=>{host.stdout.on("data",b=>{let m=String(b).match(/TESTPORT (\d+)/);if(m)resolve(m[1])});host.on("exit",()=>reject(Error("server exited")))});
 const base="http://127.0.0.1:"+port,api=base+"/api/settings-manager/";
 async function get(url){let r=await fetch(url.startsWith('/')?base+url:api+url);assert.equal(r.status,200,url);return r.json();}
 async function post(url,body,status=200,extra={}){const r=await fetch(url.startsWith('/')?base+url:api+url,{method:'POST',headers:{Origin:base,'X-LocalRadio-Settings':'2.4','Content-Type':'application/json',...extra},body:JSON.stringify(body)});let j=await r.json();assert.equal(r.status,status,url+' '+JSON.stringify(j).slice(0,200));return j;}
 // The host prints its port before the listener thread has finished binding.
 let boot;
 for (let attempt=0;attempt<50;attempt++) {
     try {boot=await get("bootstrap");break;}
     catch (e) {
         if(e.cause?.code!=="ECONNREFUSED" || attempt===49)throw e;
         await wait(100);
     }
 }
 // Verify optional asset handling and the map's restricted log endpoint.
 const extension=await fetch(base+"/custom.js");
 assert.equal(extension.status,200);
 assert.equal(await extension.text(),"");
 put("web/custom.js","// optional extension");
 assert.equal(await (await fetch(base+"/custom.js")).text(),"// optional extension");
 assert.equal((await fetch(base+"/nonexistent-module.js")).status,404);
 const mapEvent=(origin,phase)=>fetch(base+"/native-radio/v1/map-event",{method:"POST",
     headers:{Origin:origin,"X-LocalRadio-Map":"1","Content-Type":"application/json"},
     body:JSON.stringify({phase,game:"ats",stationRef:327765781,program:5,noise:285,bars:0,simulation:1})});
 assert.equal((await mapEvent(base,"reception-level")).status,204);
 assert.equal((await mapEvent(base,"command")).status,400);
 assert.equal((await mapEvent("https://example.invalid","playing")).status,403);
 console.log("OK optional user script, genuine missing file, map event and origin checks");
 boot.settings.languagePreference="de";boot.settings.blockedReceptionLevels=[1,3];
 await post("personalization",boot.settings,200,{'If-Match':'"'+boot.revision+'"'});
 assert.deepEqual((await get("reception")).blockedReceptionLevels,[1,3]);
 const a=(area,name,format=[])=>({area,name,format,id:area+'-'+name,location:area,stateCode:"",region:"",band:"FM",frequency:"",callsign:"",sourceIndex:0});
 await post('inventory?game=ats',{rows:[a("dallas","Star",["pop","chr"]),a("dallas","Dance",["pop","hot_ac"]),a("dallas","Old Radio"),a("christmas","Test")]});
 await post('inventory?game=ets2',{rows:[a("germany","Welle"),a("germany","Welle 2"),a("france","Paris"),a("christmas","Test")]});
 const libs=async()=> (await get('favourite-files')).games;
 const select=async(game,name)=>post('favourite-files',{action:'select',game,name,active:(await libs())[game].active});
 await select('ets2','favourites_mix_ets2.json');
 const previous=await get('favourites');
 await post('favourite-export',{action:'export-list',saveInLibrary:true,name:'favourites_pop.json',documents:{ats:{_listName:'Pop',dallas:'Star'}}});
 assert.equal((await libs()).ets2.active,'favourites_mix_ets2.json');
 assert(!fs.existsSync(path.join(cwd,'favourites/favourites_pop_ets2.json')));
 assert.equal((await get('/favourite/?game=ets2')).germany,'Welle 2');
 assert.deepEqual((await get('/favourite/export')).legacy,{dallas:"Star",germany:"Welle 2"});
 await post("favourites",{revision:previous.revision,games:{ats:{changes:[{area:"dallas",names:[]}]}}},412);
 const snapshot=await get('favourites');
 await post("favourites",{revision:snapshot.revision,games:{ats:{changes:[{area:"dallas",names:["Star","Dance"],preferred:"Dance"}]},ets2:{changes:[{area:"germany",names:["Welle 2","Welle"]}]}}});
 assert.equal((await get('/favourite/export')).legacy.dallas,"Dance");
 await post("favourites",{revision:snapshot.revision,games:{ats:{changes:[{area:"dallas",names:[]}]}}},412);
 await post("favourite-files",{action:"select",game:"ats",name:"favourites_mix_ets2.json",active:"favourites_pop_ats.json"},400);
 host.stdin.write("restore-startup-favourites\n");await wait(500);
 assert.equal((await libs()).ats.active,'favourites_mix_ats.json');
 assert.equal((await libs()).ets2.active,'favourites_mix_ets2.json');
 await select('ats','favourites_ats.json');await select('ets2','favourites_ets2.json');
 console.log("OK game-specific playback, single-game export, defaults, legacy export and stale revision rejection");
 put("logs/other.log","never export");put("logs/LocalRadioNG-20261224-123456789.log","QA test log");
 const response=await fetch(api+'logs-export');assert.equal(response.status,200);assert.equal(response.headers.get("content-type"),"application/zip");
 // ZIP central directory names are uncompressed. The export accepts only NG logs.
 const archive=Buffer.from(await response.arrayBuffer());
 assert.equal(archive.readUInt32LE(),0x04034b50);
 assert.ok(archive.includes("LocalRadioNG-20261224-123456789.log"));
 assert.ok(!archive.includes("other.log"));
 assert.equal((await fetch(api+"logs-export",{headers:{Origin:"https://other.invalid"}})).status,403);
 console.log('OK logs ZIP, contents and local-only download');
 const state=await get('/native-radio/v1/state?rows=0');
 browser=await chromium.launch(process.env.LR_BROWSER?{executablePath:process.env.LR_BROWSER}:{channel:'msedge'});
 const ctx=await browser.newContext({locale:'de-DE',viewport:{width:1376,height:850}});
 await ctx.route('**/*',r=>new URL(r.request().url()).origin===base?r.continue():r.abort());
 const page=await ctx.newPage(),native=await ctx.newPage(),errors=[];
 for(const p of [page,native]){p.setDefaultTimeout(25000);p.on("pageerror",e=>{errors.push(e.message);console.log(e.stack)});p.on("console",m=>{if(m.type()==="warning")console.log(m.text().slice(0,110))});}
 await native.setViewportSize({width:552,height:330});
 await native.addInitScript(()=>{window.chrome=window.chrome||{};window.chrome.webview={postMessage:m=>{if(m.type==="manage-favourites")window.message=m;}}});
 await native.goto(base+"/native-radio/v1/ui?native="+encodeURIComponent(state.token));
 await page.goto(base+"/settings/#overview");
 const $=s=>page.locator(s);
 await $("#layout").waitFor();
 await $("#overviewFavouriteFile option").first().waitFor({state:'attached'});
 await native.locator("#playerGame").selectOption("ets2");
 assert.equal(await native.inputValue('#playerFavouriteList'),'favourites_ets2.json');
 await native.click("#manageFavourites");
 assert.deepEqual(await native.evaluate(()=>window.message),{type:'manage-favourites',game:'ets2'});
 // Exercise real setting updates and the two-originals case without modifying an installed app.
 await page.uncheck('#showFavouriteListInPlayer');
 await native.waitForFunction(()=>['manageFavourites','playerFavouriteList','playerGame'].every(id=>document.getElementById(id).hidden));
 await page.check('#showFavouriteListInPlayer');
 await native.locator('#playerFavouriteList').waitFor({state:'visible'});
 assert.ok(await native.isVisible('#manageFavourites'));
 // Remove the last custom lists while the picker is visible to test live updates.
 const temporary=[];
 for(const catalog of Object.values(await libs()))for(const file of catalog.files){
     const full=path.join(cwd,"favourites",file);
     fs.renameSync(full,full+".test");temporary.push(full);
 }
 await native.locator('#playerFavouriteList').waitFor({state:'hidden'});
 assert.ok(await native.isHidden('#playerGame')&&await native.isHidden('#manageFavourites'));
 for(const file of temporary)fs.renameSync(file+".test",file);
 await native.waitForFunction(()=>!document.querySelector('#playerGame').hidden&&!document.querySelector('#playerFavouriteList').hidden);
 assert.ok(await native.isVisible('#manageFavourites'));
 assert.equal(await $('.help-dot').count(),7);
 console.log('OK management visibility and originals-only player controls');
 const updateHelp = $('[aria-describedby="automaticUpdatesHelp"].help-dot');
 await updateHelp.hover();
 assert.ok(await $('#automaticUpdatesHelp').isVisible());
 assert.equal(await $('#automaticUpdatesHelp').textContent(),
   'Sorgt dafür, dass bei jedem Start von Local Radio NG automatisch nach einem Update gesucht und, falls verfügbar, dieses zur Installation angeboten wird.');
 await $('[aria-describedby="favouriteFileHelp"].help-dot').hover();
 assert.ok(await $('#favouriteFileHelp').isVisible());
 await $('#overviewFavouriteGame').selectOption('ets2');assert.equal(await $('#overviewFavouriteFile').inputValue(),'favourites_ets2.json');
 await $('#manageOverviewFavourites').click();
 await $('#toggleAllFavourites').click();
 const choose=async name=>{
     await page.click('#activeFavouriteFile-trigger');
     await page.locator('#activeFavouriteFile-trigger-options [role=option]').filter({hasText:name}).first().click();
     await page.waitForFunction(n=>document.querySelector('#activeFavouriteFile').value===n&&!document.querySelector('#activeFavouriteFile').disabled,name);
 };
 assert.equal(await $('#favouriteGameTabs,[data-library]').count(),0);
 await page.hover('[aria-describedby="libraryHelp"]');
 assert.ok(await $('#libraryHelp').isVisible());
 assert.match(await $('#libraryHelp').textContent(),/favourites_ets2.json/);
 assert.ok(await $("#favouriteStateField").isHidden());
 assert.match(await $("#allFavourites").textContent(),/Welle/);
 assert.doesNotMatch(await $("#allFavourites").textContent(),/Star/);
 await choose("favourites_ats.json");
 assert.match(await $("#allFavourites").textContent(),/Star/);
 assert.doesNotMatch(await $("#allFavourites").textContent(),/Welle/);
 await page.click("[data-game=ats]");
 assert.equal(await $('#activeFavouriteFile option[value$="_ets2.json"]').count(),0);
 await page.click("[data-game=both]");
 await page.click("#favouriteOptions");
 console.log(await $('#favouriteCounts').textContent(),await $('#orphanSummary').textContent());
 await page.click("#removeOrphans");await page.click('#yes');
 await page.waitForFunction(()=>!document.querySelector("#allFavourites").innerText.includes("Ghost"));
 assert(!read("favourites_ats.json").lostcity);
 assert.deepEqual(read("favourites_ats.json").dallas,["Star","Old Radio"]);
 await page.click('[href="#stations"]');
 assert.equal(await $('#stationFavouriteFile').count(),0);
 assert.equal(await $('#rows button[aria-pressed]').count(),0);
 await page.click('[href="#favorites"]');
 await page.click('#favouriteGenerator summary');
 await page.click('#showAllGeneratorStations');
 // Intercept only the operating system launch. Real file creation, list
 // activation and the optional downloads still run against the test library.
 let opens=0;
 await page.route('**/api/settings-manager/open-favourites',route=>{
    opens++;
    return route.fulfill({status:opens===2?500:200,json:{ok:opens!==2}});
 });
 const downloads=[],requests=[];
 page.on('download',d=>downloads.push(d));
 page.on('request',req=>{if(req.url().endsWith('/favourite-export'))requests.push(req.postDataJSON());});
 const generate=async(title,expected,choice,number)=>{
    const start=downloads.length,before=opens;
    await page.click('#exportGeneratedFavourites');await page.fill('#modalField input',title);await page.click('#yes');
    if(choice){
        await page.locator('#companionDialog').waitFor();
        assert.match(await $('#companionHint').textContent(),/Standard/);
        await page.click('#companionDialog [value="'+choice+'"]');
    }
    await page.click('#genreOrderSave');
    await page.waitForFunction(name=>document.querySelector('#activeFavouriteFile').value===name,expected);
    for(let i=0;i<60&&opens===before;i++)await wait(100);
    assert.equal(opens,before+1);
    assert.equal(downloads.length,start);
    assert.equal(await $('#generatedDownloads button').count(),number);
    for(const button of await $('#generatedDownloads button').all()){
        const pending=page.waitForEvent('download');
        await button.click();
        await pending;
    }
    const files=downloads.slice(start);
    assert.equal(files.length,number);
    for(const entry of files)assert.deepEqual(JSON.parse(fs.readFileSync(await entry.path())),read(entry.suggestedFilename()));
    console.log("OK download",files.map(d=>d.suggestedFilename()).join(" "));
 };
 await page.getByRole('checkbox',{name:'Star',exact:true}).check();
 await generate("Pop, Dance","favourites_pop_dance_ats.json","no",1);
 assert.deepEqual(Object.keys(requests[0].documents),['ats']);
 assert.ok(!requests[0].background&&!requests[0].emptyGame);
 assert.equal((await libs()).ets2.active,'favourites_ets2.json');
 await generate("Pop, Dance","favourites_pop_dance_2_ats.json","yes",2);
 assert.deepEqual(read("favourites_pop_dance_2_ets2.json"),{_listName:"Pop, Dance"});
 assert.equal((await libs()).ets2.defaultName,'favourites_mix_ets2.json');
 // Reverse the source game to ensure that the populated list stays selected.
 await page.getByRole('checkbox',{name:'Star',exact:true}).uncheck();
 await page.getByRole('checkbox',{name:'Welle',exact:true}).check();
 await generate("West","favourites_west_ets2.json","yes",2);
 assert.deepEqual(read("favourites_west_ats.json"),{_listName:"West"});
 assert.equal(read("favourites_west_ets2.json").germany,"Welle");
 assert.equal((await libs()).ats.defaultName,'favourites_mix_ats.json');
 await page.getByRole('checkbox',{name:'Star',exact:true}).check();
 await generate("Reise","favourites_reise_ets2.json",null,2);
 assert.equal(read('favourites_reise_ets2.json').germany,'Welle');
 assert.equal(read('favourites_reise_ats.json').dallas,'Star');
 assert.equal((await libs()).ets2.active,'favourites_reise_ets2.json');
 await choose("favourites_reise_ats.json");
 await choose("favourites_reise_ets2.json");
 await page.click('#favouriteFileOptions summary');
 const legacyDocument={germany:"Welle 2",dallas:"Old Radio"};
 const legacyImport=page.waitForResponse(r=>r.url().endsWith('/favourite-files')&&r.request().method()==='POST');
 await $('#favouritesFile').setInputFiles({name:'favourites.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(legacyDocument))});
 assert.equal((await (await legacyImport).json()).legacy410,true);
 assert.deepEqual(read('favourites_ets2.json').germany,['Welle','Welle 2']);
 assert.deepEqual(read('favourites_4.1.0_2.bak.json'),legacyDocument);
 assert.equal(read('favourites_reise_ets2.json').germany,'Welle');
 const ngDocument={format:'local-radio-favourites-export-v2',full:legacyDocument};
 await $('#favouritesFile').setInputFiles({name:'favourites.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(ngDocument))});
 await page.waitForFunction(()=>document.querySelector('#allFavourites').innerText.includes('Welle 2'));
 assert.deepEqual(read('favourites_reise_ets2.json').germany,['Welle','Welle 2']);
 assert.deepEqual(read('favourites_reise_ats.json').dallas,['Star','Old Radio']);
 await page.click('#setDefaultFavouriteList');
 await page.waitForFunction(()=>document.querySelector('#setDefaultFavouriteList').disabled);
 await page.click('#renameFavouriteList');await page.fill('#modalField input','Europa');await page.click('#yes');
 await page.waitForFunction(()=>document.querySelector('#activeFavouriteFile').value==="favourites_europa_ets2.json");
 assert.equal((await libs()).ets2.defaultName,'favourites_europa_ets2.json');
 await page.click('#deleteFavouriteList');await page.click('#yes');
 await page.waitForFunction(()=>document.querySelector('#activeFavouriteFile').value==="favourites_ets2.json");
 await choose("favourites_ats.json");
 const legacy=page.waitForEvent('download');
 await page.click('#exportLegacyFavourites');assert.equal((await legacy).suggestedFilename(),"favourites.json");
 const create=async(title,game)=>{
     await page.click('#newFavouriteList');await page.fill('#modalField input',title);await page.click('#yes');
     assert.equal(await $('#emptyListDialog input:checked').count(),2);
     await page.uncheck('#emptyListDialog input[value="ats"]');
     await page.uncheck('#emptyListDialog input[value="ets2"]');
     assert.ok(await $('#createEmpty').isDisabled());
     for(const g of game)await page.check('#emptyListDialog input[value="'+g+'"]');
     await page.click('#createEmpty');
 };
 await create('Night Drive',['ats','ets2']);
 await page.waitForFunction(()=>document.querySelector('#activeFavouriteFile').value==="favourites_night_drive_ats.json");
 for(const g of ['ats','ets2'])assert.deepEqual(read('favourites_night_drive_'+g+'.json'),{_listName:"Night Drive"});
 await create('Road ATS',['ats']);
 await page.waitForFunction(()=>document.querySelector('#activeFavouriteFile').value==="favourites_road_ats_ats.json");
 assert(!fs.existsSync(path.join(cwd,'favourites/favourites_road_ats_ets2.json')));
 await choose('favourites_night_drive_ats.json');
 await create('Europa',['ets2']);
 await page.waitForFunction(()=>document.querySelector('#activeFavouriteFile').value==="favourites_europa_ets2.json");
 assert.equal((await libs()).ats.active,'favourites_night_drive_ats.json');
 assert(!fs.existsSync(path.join(cwd,'favourites/favourites_europa_ats.json')));
 await post('favourite-files',{action:'create-empty',name:'favourites_europa.json',title:'Europa',games:['ats','ets2']},409);
 assert(!fs.existsSync(path.join(cwd,'favourites/favourites_europa_ats.json')));
 await post('favourite-files',{action:'create-empty',name:'favourites_empty.json',title:'Empty',games:[]},400);
 await choose('favourites_ets2.json');await choose('favourites_ats.json');
 console.log('OK empty list selection, duplicate rejection and combined file picker');
 console.log("OK generator for one and both games, import UI, startup, rename, delete");
 host.stdin.write("ets2\n");await native.waitForFunction(()=>document.querySelector("#playerGame").hidden&&document.querySelector("#playerFavouriteList").value==="favourites_ets2.json");
 assert.ok(await native.isVisible('#playerFavouriteList')&&await native.isVisible('#manageFavourites'));
 assert.equal(await native.inputValue("#playerFavouriteList"),"favourites_ets2.json");
 host.stdin.write("ats\n");await native.waitForFunction(()=>document.querySelector("#playerFavouriteList").value==="favourites_ats.json");
 assert.ok(await native.isVisible('#playerFavouriteList')&&await native.isVisible('#manageFavourites'));
 console.log('OK overview, combined lists, scope, deletion, stations, player and deep-link message');
 await native.close();
 // Use an isolated 21-city file to exercise page boundaries, state filtering,
 // and a row deletion with the viewport at the very bottom of the document.
 const example={_listName:'Cities'},rows=[];
 for(let i=1;i<=21;i++){
    const city="city"+String(i).padStart(2,"0"),station="Radio "+i;
    example[city]=i===20?[station,"Second 20"]:station;
    for(const name of [example[city]].flat())rows.push({...a(city,name,["pop","chr"]),stateCode:i<=11?"TX":"CA"});
 }
 await post('inventory?game=ats',{rows});
 await post('favourite-export',{action:'export-list',saveInLibrary:true,name:'favourites_cities.json',documents:{ats:example}});
 const regionRow=(id,name,location,areaEnglish,areaCode)=>({
    ...a(id,name),location,areaLocation:location,areaEnglish,areaCode
 });
 await post('inventory?game=ets2',{rows:[
    regionRow('spain-madrid','Radio Centro','España [Madrid]','Spain [Madrid]','es'),
    regionRow('germany-berlin','Berlin Local','Deutschland [Berlin]','Germany [Berlin]','de')
 ]});
 await post('favourite-export',{action:'export-list',saveInLibrary:true,name:'favourites_regions.json',documents:{
    ets2:{_listName:'Regions','spain-madrid':'Radio Centro','germany-berlin':'Berlin Local'}}});
 await page.goto(base+"/settings/?game=ats#favorites");
 await page.waitForFunction(()=>document.querySelector("#activeFavouriteFile").value==="favourites_cities_ats.json");
 await page.locator('#toggleAllFavourites[aria-expanded=false]').click();
 const groups=$('#favouriteGroups .favourite-group');
 assert.equal(await groups.count(),10);
 assert.equal(await $('#favouriteTopPager span').textContent(),"Seite 1 von 3");
 await page.click('[aria-describedby="manageFavouritesHelp"]');
 assert.ok(await $('#manageFavouritesHelp').isVisible());
 assert.match(await $('#manageFavouritesHelp').textContent(),/Drag & Drop/);
 await page.click('[aria-describedby="generatorHelp"]');
 assert.ok(await $('#generatorHelp').isVisible());
 assert.equal(await $('#favouriteGenerator').evaluate(el=>el.open),false);
 await page.keyboard.press("Escape");
 await page.click('#favouriteState-trigger');
 await page.locator('#favouriteState-trigger-options [role=option]').filter({hasText:"Texas (TX)"}).click();
 await page.keyboard.press("Escape");
 assert.equal(await $('#favouriteTopPager span').textContent(),"Seite 1 von 2");
 await page.click('#favouriteTopPager [data-step="1"]');
 assert.equal(await groups.count(),1);
 assert.match(await groups.first().textContent(),/Radio 11/);
 await page.click('#favouriteState-trigger');
 await page.locator('#favouriteState-trigger-options [role=option]').filter({hasText:"Texas (TX)"}).click();
 await page.keyboard.press("Escape");
 assert.equal(await $('#favouriteTopPager span').textContent(),"Seite 1 von 3");
 await page.click('#favouriteBottomPager [data-step="1"]');
 assert.equal(await groups.count(),10);
 assert.equal(await $('#favouriteTopPager span').textContent(),"Seite 2 von 3");
 const removeOnBottom=async name=>{
    const row=page.locator('#favouriteGroups .favourite-row').filter({hasText:name}).first();
    await page.evaluate(()=>window.scrollTo(0,document.documentElement.scrollHeight));
    await row.locator('button.danger').hover();
    const y=await page.evaluate(()=>window.scrollY);
    assert.ok(y>0);
    await row.locator('button.danger').click();
    await row.waitFor({state:'detached'});
    await wait(250);
    assert.ok(Math.abs((await page.evaluate(()=>window.scrollY))-y)<=1,"Unexpected jump after removing a favourite");
 };
 await removeOnBottom("Second 20");
 assert.equal(await $('#favouriteTopPager span').textContent(),"Seite 2 von 3");
 assert.match(await groups.last().textContent(),/Radio 20/);
 await removeOnBottom("Radio 20");
 assert.equal(await $('#favouriteTopPager span').textContent(),"Seite 2 von 2");
 assert.match(await groups.last().textContent(),/Radio 21/);
 assert.equal(await groups.count(),10);
 assert.ok(!read('favourites_cities_ats.json').city20);
 await page.click('#favouriteState-trigger');
 for(const code of ["CA","TX"])await page.locator('#favouriteState-trigger-options [role=option]').filter({hasText:"("+code+")"}).click();
 assert.equal(await $('#favouriteState-trigger-options [aria-selected=true]').count(),2);
 await page.keyboard.press("Escape");
 assert.equal(await $('#favouriteTopPager span').textContent(),"Seite 1 von 2");
 await page.click('#favouriteGenerator summary');
 assert.equal(await $('#showAllGeneratorStations').getAttribute('aria-pressed'),'false');
 assert.equal(await $('#generatorStationRows .generator-station').count(),0);
 assert.ok(await $('#generatorFormatFilter option').count()>=1);
 assert.ok(await $('#generatorNameFilter option').count()>=22);
 const filter=async(id,value)=>{
    await page.click('#'+id+'-trigger');
    await page.locator('#'+id+'-trigger-options [role=option]').filter({hasText:value}).first().click();
    await page.keyboard.press('Escape');
 };
 await filter('generatorNameFilter','Second 20');
 assert.equal(await $('#generatorStationRows .generator-station').count(),1);
 assert.equal(await $('#generatorStationRows input:checked').count(),0);
 await filter('generatorLocationFilter','city01, TX');
 assert.equal(await $('#generatorStationRows .generator-station').count(),0);
 assert.ok(await $('#generatorNameFilter option').count()>=22);
 await filter('generatorLocationFilter','city01, TX');
 assert.equal(await $('#generatorStationRows .generator-station').count(),1);
 await page.click('[data-game=ets2]');
 assert.ok(await $('#favouriteStateField').isHidden());
 assert.ok(await $('#favouriteRegionField').isVisible());
 const madrid="España, Madrid (Spanien, Madrid)";
 await filter('favouriteRegion',madrid);
 assert.equal(await groups.count(),1);
 assert.equal(await groups.locator("h3").textContent(),madrid);
 assert.equal(await $('#generatorNameFilter option').count(),2);
 await filter('generatorLocationFilter',madrid);
 assert.equal(await $('#generatorStationRows .generator-station').count(),1);
 assert.match(await $('#generatorStationRows').textContent(),/Radio Centro/);
 console.log("OK ETS2 regions, translated names and filters with no initial or matching stations");
 console.log("OK 21 cities, ATS state filter, page size and clamping, scroll stability, contextual help");
 assert.deepEqual(errors,[]);
 }finally{
   host.stdin.end();
   await browser?.close();
   if(host.exitCode===null)await new Promise(resolve=>host.once("exit",resolve));
   fs.rmSync(cwd,{recursive:true,force:true,maxRetries:3});
 }
})().catch(err=>{console.error(err);process.exitCode=1;});

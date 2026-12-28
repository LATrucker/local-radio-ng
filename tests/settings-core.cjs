"use strict";
// Dependency-free checks. Run with node tests/settings-core.cjs.
const fs=require("node:fs"),path=require("node:path"),assert=require("node:assert/strict");
const web=path.join(__dirname,"../web");
const read=file=>fs.readFileSync(path.join(web,file),"utf8");
const rf=require("../web/lib/js/radio-formats.js");
require("../web/lib/js/settings-core.js");
const {inventory,canonical,formats,clean}=globalThis.LRPolicy;
const cat=rf.setCatalog(JSON.parse(read("lib/js/radio-formats.json")));
const known=new Set([...cat.categories,...cat.genres].map(x=>x.id));
const base=JSON.parse(read("settings/i18n/en.json"));
const tokens=s=>(s.match(/\{\w+\}/g)||[]).sort();
const keys=Object.keys(base).sort();
const labels=[...read("settings/index.html").matchAll(/data-label="([^"]+)"/g),
    ...read("settings/app.js").matchAll(/\bt\("(\w+)"/g)].map(m=>m[1]);
labels.push(...LRPolicy.receptionLevels.map(level=>`receptionLevel${level}Help`));
const languages=["de","en","fr","es","it","pl"];
for (const l of languages) {
    const d=JSON.parse(read("settings/i18n/"+l+".json"));
    assert.deepEqual(Object.keys(d).sort(),keys);
    for(const k of labels)assert.ok(d[k],l+" missing "+k);
    for(const k of keys)if(k!=="formats"&&k!=="places"){
        assert.equal(typeof d[k],"string");
        assert.ok(d[k].trim(),k);
        assert.deepEqual(tokens(d[k]),tokens(base[k]),l+" "+k);
    }
    for(const k of Object.keys(d.formats))assert.ok(known.has(k)&&d.formats[k].trim(),k);
    for(const [name,translation] of Object.entries(d.places))assert.ok(name.trim()&&translation.trim(),name);
}
console.log("OK "+languages.length+" languages,",keys.length-2,"text keys each, labels and placeholders");
const tx=[{name:"WAVE",url:"https://invalid.test/a"},{name:"WAVE",url:"https://invalid.test/b"},
    {name:"Estación",stationId:"42",url:"https://invalid.test/c",format:["rock","classic_rock"]},
    {name:"No stations",url:""}];
const idx=inventory("ats",{"mayagüez":tx});
assert.equal(idx.rows.length,3);
assert.equal(clean("Mayagüez"),"mayaguez");
assert.equal(idx.ambiguous("mayagüez","WAVE"),true);
assert.equal(idx.ambiguous("mayagüez","Estación"),false);
assert.ok(idx.rows[0].id.endsWith("|#0")&&idx.rows[1].id.endsWith("|#1"));
assert.equal(idx.lookup(tx[2],"mayagüez").id,"42");
assert.ok(!JSON.stringify(idx.rows).includes("invalid.test"));
assert.ok(canonical({excludedIds:[idx.rows[2].alias]},cat).excluded(idx.rows[2]));
assert.throws(()=>inventory("ats",{test:[tx[2],{...tx[2]}]}),/duplicate_station_id/);
const raw={blockedGenres:["adult_album_alternative","future"],legacyUnmappedGenres:{classic_rock:false},
    blockedCategories:["npr"]};
const old=JSON.stringify(raw);
assert.equal(formats(["pop","no_such_format"],cat).length,0);
assert.deepEqual(formats(["rock","classic_rock"],null),[]);
const f=canonical(raw,cat);
assert.ok(f.genres.has("aaa")&&f.genres.has("future")&&f.categories.has("public_radio"));
assert.deepEqual(f.convertedLegacyFilters,["classic_rock"]);
assert.equal(rf.normalizeFormat(["talk","conservative_talk_radio"]),null);
assert.equal(rf.validateFormat(["rock","adult_album_alternative"],{strictCanonical:true}).valid,false);
assert.equal(rf.normalizeFormat(["seasonal","halloween_music"]),null);
assert.equal(rf.isAllowedPair("public_radio","classical"),true);
assert.equal(rf.isAllowedPair("public_radio","chr"),false);
assert.equal(rf.isGenreFilteringEnabled("ets2"),false);
assert.equal(f.blocked(formats(["rock","classic_rock"],cat)),true);
assert.equal(f.blocked(formats(["public_radio","classical"],cat)),true);
assert.equal(f.blocked(formats([["rock","classic_rock"],["pop","ac"]],cat)),false);
assert.equal(f.blocked([]),false);
assert.equal(JSON.stringify(raw),old);
console.log("OK station identities, Unicode, duplicate names, migrations, filters, format coverage");
const big=Array.from({length:20000},(_,i)=>"ats|area|station-"+i);
const original={theme:"dark",profiles:[{id:"first",games:{ats:{excludedIds:big},ets2:{excludedIds:[]}}}]};
const newer=structuredClone(original);
newer.theme="light";
assert.deepEqual(LRPolicy.delta(original,newer).profiles,[]);
newer.profiles[0].games.ats.excludedIds.splice(12,1,"other");
const small=LRPolicy.delta(original,newer);
assert.deepEqual(small.profiles[0].games.ats.exclusions,{add:["other"],remove:[big[12]]});
assert.ok(JSON.stringify(small).length<250);
console.log("OK compact edits for 20,000 exclusions");
const bandRows=inventory("ats",{test:[
    {name:"104.3 Music",url:"https://invalid.test/fm"},
    {name:"104.3 Music-HD2",band:"FM",url:"https://invalid.test/hd"},
    {name:"Weather",type:"WX",url:"https://invalid.test/wx"},
    {name:"News 1080",url:"https://invalid.test/am"}
]}).rows;
assert.deepEqual(bandRows.map(row=>row.broadcastBand),LRPolicy.atsBands);
assert.deepEqual([...canonical({},cat).bands],[]);
newer.profiles[0].games.ats.blockedBands=["AM","HD"];
assert.deepEqual(LRPolicy.delta(original,newer).profiles[0].games.ats.blockedBands,["AM","HD"]);
assert.deepEqual([...canonical({},cat).blockedReception],[]);
assert.deepEqual([...LRPolicy.receptionLevels],[0,1,2,3,4,5]);
assert.deepEqual([...canonical({blockedReceptionLevels:[0,1,3]},cat).blockedReception],[0,1,3]);
newer.blockedReceptionLevels=[0,1,3];
assert.deepEqual(LRPolicy.delta(original,newer).set.blockedReceptionLevels,[0,1,3]);
assert.equal(LRPolicy.delta({...original,showFavouriteListInPlayer:true},
    {...original,showFavouriteListInPlayer:false}).set.showFavouriteListInPlayer,false);
assert.equal(LRPolicy.delta(newer,structuredClone(newer)).set.blockedReceptionLevels,undefined);
const english=new Intl.DisplayNames("en",{type:"region",fallback:"none"});
const german=new Intl.DisplayNames("de",{type:"region",fallback:"none"});
const place=(name,en,code,places={},translations)=>LRPolicy.localizedPlaceLabel(name,en,code,translations,"de",
    {english,local:german},places);
assert.equal(place("Sverige","Sweden","se"),"Sverige (Schweden)");
assert.equal(place("Αθήνα","Athens","gr",{"Αθήνα":"Athen"}),"Αθήνα (Athen)");
assert.equal(place("España [Madrid]","Spain [Madrid]","es"),"España, Madrid (Spanien, Madrid)");
assert.equal(place("Deutschland [Berlin]","Germany [Berlin]","de"),"Deutschland, Berlin");
assert.equal(place("Espana [Madrid]","Spain [Madrid]","es"),"Espana, Madrid (Spanien, Madrid)");
assert.equal(place("Dallas","","us"),"Dallas");
assert.equal(place("Dublin","Dublin","ie",{},{"de":"Dublin"}),"Dublin");
console.log("OK ATS band classification, persistent band changes and original/local place names");

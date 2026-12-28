"use strict";
// Maintenance only. Supply reviewed public station and city files, never a
// user's custom.js or private station collection. JSON5 reads data, not code.
// Usage: node tools/build-log-catalogue.cjs america.js cities-ats.js europe.js cities-ets2.js
const fs=require("node:fs"),path=require("node:path"),zlib=require("node:zlib"),json5=require("json5");
function data(file,variable) {
    const source=fs.readFileSync(file,"utf8");
    const start=source.indexOf("var "+variable+" =");
    if(start<0)throw Error("Missing "+variable);
    const object=source.substring(source.indexOf("{",start)).split(/^};?\s*$/m)[0];
    return json5.parse(object+"}");
}
// Only identify an entry. Logging always takes its text from the embedded
// table. A collision between two public entries stops the build.
function fingerprint(text) {
    let n=2166136261;
    for (let i=0;i<text.length;i++) n=Math.imul(n^text.charCodeAt(i),16777619);
    return n>>>0;
}
function clean(value) {
    return String(value||"").replace(/[\p{C}\u2028\u2029"\\]/gu," ").replace(/\s+/g," ").trim().slice(0,120);
}
function endpoint(link) {
    try {
        const url=new URL(link);
        if(!/^https?:$/.test(url.protocol)||url.username||url.password||
            !/^[a-z0-9.-]+\.[a-z]{2,}$/i.test(url.hostname)||
            /\.(?:arpa|local|internal|localhost|test|invalid|lan|home)$/i.test(url.hostname))return "";
        // Never ship URL parameters, userinfo, fragments or credential-like paths.
        if(!/^[/a-zA-Z0-9_.~-]{1,180}$/.test(url.pathname)||
            /auth|password|token|secret|session|signature|api[-_]?key|[a-z0-9_-]{36,}|[0-9]{11}/i.test(url.pathname))return url.origin+"/[redacted]";
        return url.origin+url.pathname;
    } catch {return "";}
}
const rows=new Map();
for(const [game,s,c] of [["ats",2,3],["ets2",4,5]]) {
    const areas=data(process.argv[c],"country_properties");
    for(const [area,list] of Object.entries(data(process.argv[s],"stations"))) {
        if(!Array.isArray(list))continue;
        list.forEach((station,index)=>{
            if (!station?.name || !station.url)return;
            const host=areas[area]||{};
            let where=station.city || host.name_english || host.name || area;
            const postal=/^US[-_]([a-z]{2})$/i.exec(host.code);
            if(postal&&!/, [A-Z]{2}$/.test(where))where+=", "+postal[1].toUpperCase();
            const link=endpoint(station.url);
            const ref=fingerprint([game,area,station.name,String(station.url).split(/[?#]/)[0]].join("\n"));
            const row=[String(ref),game,clean(area),String(index),clean(station.name),clean(where),link];
            if(row.some(x=>x.includes("@")))return;
            if(rows.has(ref)&&rows.get(ref)[4]!==row[4])throw Error("Ambiguous record "+ref);
            rows.set(ref,row);
        });
    }
}
const blob=zlib.gzipSync(JSON.stringify([...rows.values()]),{level:9}).toString("base64");
const file=path.resolve(__dirname,"../server/ETS2 Local Radio desktop/NativeRadio.resx");
const xml=fs.readFileSync(file,"utf8").replace(/<data name="PublicStationsGzip".*?<\/data>/g,"");
fs.writeFileSync(file,xml.replace("</root>",'<data name="PublicStationsGzip" xml:space="preserve"><value>'+blob+'</value></data></root>'));
console.log("Public references",rows.size,"with safe endpoints",[...rows.values()].filter(r=>r[6]).length);

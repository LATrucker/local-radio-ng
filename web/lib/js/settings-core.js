// Station identity and filter rules shared by the player, map and settings.
(function (root) {
    "use strict";
    const clean = s => String(s ?? "").normalize("NFD").replace(/\p{M}/gu, "").toLowerCase().trim();
    const areaLabel = area => String(area).replace(/_/g," ").replace(/(^| )\p{L}/gu,s => s.toUpperCase());
    const own = (o,k) => Object.prototype.hasOwnProperty.call(o,k);
    const key = (area,name) => JSON.stringify([area,name]);
    // Older saved filter IDs are settings compatibility, separate from station classification.
    const savedCategoryIds = Object.freeze({
        miscellanies: "miscellaneous",
        npr: "public_radio",
        jazz_blues_standards: "jazz"
    });
    const savedGenreIds = Object.freeze({
        adult_album_alternative: "aaa",
        adult_contemporary: "ac",
        album_oriented_rock: "mainstream_rock",
        anisong: "j_pop",
        aor: "mainstream_rock",
        asian_pop: "ethnic_international",
        asian_radio: "ethnic_international",
        banda: "regional_mexican",
        beautiful_music: "adult_standards",
        big_band: "adult_standards",
        bluegrass_gospel: "gospel",
        campus_radio: "college_radio",
        caribbean: "world_music",
        catholic_talk: "catholic_radio",
        christian_adult_contemporary: "christian_ac",
        christian_chr: "ccm",
        christian_contemporary_hit_radio: "ccm",
        city_pop: "j_pop",
        conservative_talk_radio: "news_talk",
        contemporary_christian_music: "ccm",
        contemporary_hit_radio: "chr",
        contemporary_worship_music: "worship",
        cumbia: "tropical",
        eclectic: "variety_radio",
        experimental_radio: "variety_radio",
        freeform_radio: "variety_radio",
        gulf_and_western: "country_mix",
        hot_adult_contemporary: "hot_ac",
        hot_talk: "news_talk",
        j_rock: "j_pop",
        japanese_music: "j_pop",
        k_rock: "k_pop",
        korean_music: "k_pop",
        latin_rap: "urbano",
        mainstream_country: "new_country",
        mariachi: "regional_mexican",
        merengue: "tropical",
        middle_of_the_road: "adult_standards",
        modern_ac: "hot_ac",
        modern_adult_contemporary: "hot_ac",
        modern_country: "new_country",
        modern_rock: "alternative_rock",
        norteno: "regional_mexican",
        progressive_talk_radio: "news_talk",
        quiet_storm: "urban_contemporary",
        ranchera: "regional_mexican",
        reggaeton: "urbano",
        rhythmic_contemporary: "rhythmic_chr",
        rhythmic_contemporary_hit_radio: "rhythmic_chr",
        salsa: "tropical",
        soca: "world_music",
        soul: "rhythmic_oldies",
        spanish_news_talk: "spanish_talk",
        spanish_rhythmic: "urbano",
        traditional_philippine_music: "ethnic_international",
        traditional_pop: "adult_standards",
        urban_contemporary_gospel: "gospel",
        urban_oldies: "rhythmic_oldies"
    });
    const nonLatin = value => Array.from(value).some(ch=>/\p{L}/u.test(ch)&&!/\p{Script=Latin}/u.test(ch));
    const transliteration = new Map([
        ["абвгдежзийклмнопрстуфхцчшщъыьэюяёєіїґўђјљњћџѕѓќ",
            "a b v g d e zh z i y k l m n o p r s t u f kh ts ch sh shch - y - e yu ya yo ye i yi g u dj j lj nj c dz dz gj kj"],
        ["αβγδεζηθικλμνξοπρστυφχψως","a v g d e z i th i k l m n x o p r s t y f ch ps o s"]
    ].flatMap(([letters,values])=>Array.from(letters).map((letter,i)=>[letter,values.split(" ")[i]])));
    function placeLabel(value,latin) {
        const name=String(value||"").trim(), supplied=String(latin||"").trim();
        if(!nonLatin(name))return name;
        const transliterated=Array.from(name.normalize("NFC")).map(ch=>{
            const lower=ch.toLowerCase(), replacement=transliteration.get(lower)??
                transliteration.get(lower.normalize("NFD").replace(/\p{M}/gu,""));
            return replacement===undefined?ch:replacement==="-"?"":ch===lower?replacement:replacement[0].toUpperCase()+replacement.slice(1);
        }).join("");
        const alias=[supplied,transliterated].find(text=>text&&!nonLatin(text)&&text!==name);
        return alias?name+" ("+alias+")":name;
    }
    function identity(game,area,s) {
        return [game,area,s.name,s.callsign,s.band,s.frequency,s.hdSubchannel]
            .map(x => encodeURIComponent(String(x || ""))).join("|");
    }
    const atsBands=Object.freeze(["FM","HD","WX","AM"]);
    const receptionLevels=Object.freeze([0,1,2,3,4,5]);
    function atsBand(station, useNameFallback = true) {
        const band=String(station.band||station.type||"").trim().toUpperCase();
        // A weather service stays on the WX band even when imported metadata includes an HD label.
        if(/^(WX|WEATHER|NOAA|NWR)$/.test(band)||station.wx===true||station.weather===true)return "WX";
        const name=String(station.name||"");
        const frequency=Number(String(station.frequency||"").replace(",","."));
        const fmFrequency=frequency>=87.5&&frequency<=108.5;
        // HD subchannels use FM dial frequencies. Classify them before examining the frequency.
        const field=String(station.hdSubchannel??station.subchannel??station.hd??"").trim();
        const hdLabel=useNameFallback||band==="FM"||fmFrequency ? name.match(/\bHD[ -]?([1-4])\b/i)?.[1] : undefined;
        const subchannel=Number(field.match(/^(?:HD[ -]?)?([1-4])$/i)?.[1]??hdLabel);
        if(band==="HD"||subchannel>=2)return "HD";
        if(atsBands.includes(band))return band;
        if(frequency>=162.4&&frequency<=162.55)return "WX";
        if(frequency>=530&&frequency<=1710)return "AM";
        if(fmFrequency)return "FM";
        // The AM/FM shortcut requires a band or a frequency from the catalogue.
        if(!useNameFallback)return "";
        // Older ATS entries put the dial frequency in the station name.
        const tokens=(name.match(/\d{2,4}(?:[.,]\d+)?/g)||[]).map(value=>value.replace(",","."));
        if(tokens.some(value=>value.includes(".")&&Number(value)>=87.5&&Number(value)<=108.5))return "FM";
        return tokens.some(value=>Number(value)>=530&&Number(value)<=1710)?"AM":"FM";
    }

    function translatedPlace(name,english,code,translations,locale,names,places) {
        const entries=Object.entries(translations||{}).map(([key,text])=>[key.replace(/_/g,"-").toLowerCase(),text]);
        const tag=locale.toLowerCase(), language=tag.split("-")[0];
        const local=entries.find(([key])=>key===tag)?.[1]||entries.find(([key])=>key===language)?.[1]||
            (own(places,name)?places[name]:"");
        if(typeof local==="string"&&local.trim())return local.trim();
        // A city can carry the country's ISO code. Translate the country only when its name matches.
        const region=String(code||"").toUpperCase().replace(/^KS$/,"XK");
        const parts=String(english||name).match(/^(.*?)(\s+[[(].*[\])])?$/);
        const country=parts?.[1];
        if(names&&/^[A-Z]{2}$/.test(region)&&country){
            const comparable=value=>clean(value).replace(/\s*&\s*/g," and ");
            const base=names.english.of(region);
            if(comparable(base)===comparable(country)||region==="MK"&&country==="Northern Macedonia"){
                const translated=names.local.of(region);
                if(translated)return translated+(parts[2]||"");
            }
        }
        return language==="en"?english:"";
    }
    function localizedPlaceLabel(name,english,code,translations,locale,names,places,latin) {
        // Preserve the catalogue's original spelling and lookup key. Only
        // change the display of trailing regional qualifiers after translation.
        const display=value=>String(value||"").trim().replace(/\s*\[([^\[\]]+)\]$/u,(_,region)=>", "+region.trim());
        const original=display(name);
        const local=display(translatedPlace(name,english,code,translations,locale,names,places));
        return local&&original.toLowerCase()!==local.toLowerCase()
            ?original+" ("+local+")":placeLabel(original,display(latin));
    }
    // Never use a stream URL as a station or format identifier. The index suffix
    // remains compatible with 2.3 where the upstream record has no unique ID.
    function inventory(game, source, places) {
        const rows=[], duplicates=new Map(), byStation=new WeakMap(), explicit=new Set();
        const names=new Set(),ambiguous=new Set();
        for (const [area,list] of Object.entries(source || {})) {
            if (!Array.isArray(list) || !area || area.startsWith("_")) continue;
            list.forEach((s,i) => {
                if (!s || typeof s.name!=="string" || !s.name.trim() || !String(s.url || "").trim()) return;
                const provided=typeof s.stationId==="string" && s.stationId.trim();
                const legacy=identity(game,area,s), id=provided || legacy;
                if(provided && explicit.has(id)) throw Error("duplicate_station_id");
                if(provided) explicit.add(id);
                const place=places?.[area];
                // A country-only tag such as "ca" is not the California abbreviation.
                const subdivision=typeof place?.code==="string" && place.code.includes("-")?place.code:"";
                const areaLocation=String(place?.name || areaLabel(area));
                const areaLatin=game==="ets2"?String(place?.name_latin||place?.name_english||place?.nameEnglish||""):"";
                const city=game==="ets2"&&s.city?String(s.city):"";
                const row={id,area,name:s.name,location:city||areaLocation,areaLocation,areaLatin,
                    locationLatin:city?String(s.city_latin||s.cityLatin||s.city_english||s.cityEnglish||
                        (city===areaLocation?areaLatin:"")):areaLatin,
                    frequency:String(s.frequency || ""),band:String(s.band || ""),region:String(s.region || ""),
                    broadcastBand:game==="ats"?atsBand(s):"",
                    areaCode:String(place?.code||""),areaEnglish:String(place?.name_english||place?.nameEnglish||""),
                    areaTranslations:place?.name_translations||place?.nameTranslations,
                    locationTranslations:city&&city!==areaLocation?s.city_translations||s.cityTranslations:undefined,
                    locationEnglish:city&&city!==areaLocation?String(s.city_english||s.cityEnglish||""):"",
                    stateCode:game==="ats"?String(s.stateCode || s.state || subdivision || s.region || ""):"",
                    callsign:String(s.callsign || ""),sourceIndex:i,
                    logo:typeof s.logo==="string"?s.logo:typeof s.logoUrl==="string"?s.logoUrl:"",
                    format:Array.isArray(s.format)||typeof s.format==="string"?s.format:null};
                rows.push(row);
                const favourite=key(area,row.name);
                if(names.has(favourite))ambiguous.add(favourite);
                names.add(favourite);
                let keys=byStation.get(s);
                if(!keys)byStation.set(s,keys=new Map());
                keys.set(area,row);
                const set=duplicates.get(legacy)||[];
                set.push(row);duplicates.set(legacy,set);
            });
        }
        for(const [legacy,items] of duplicates)for(const r of items) {
            const alias=legacy+(items.length>1?"|#"+r.sourceIndex:"");
            if(r.id===legacy)r.id=alias;
            else r.alias=alias;
        }
        if(new Set(rows.map(r=>r.id)).size!==rows.length)throw Error("duplicate_station_id");
        return {rows,lookup:(s,a)=>byStation.get(s)?.get(a),ambiguous:(a,n)=>ambiguous.has(key(a,n))};
    }
    function formats(value, catalog) {
        // Interpret declared formats through the catalogue shared by the player and settings page.
        if(!catalog)return [];
        if(typeof value==="string"){
            const pair=root.RadioFormats.normalizeFormat(value);
            return pair?[pair]:[];
        }
        if(!Array.isArray(value))return [];
        const pairs=Array.isArray(value[0])?value:[value];
        return pairs.filter(pair=>Array.isArray(pair)&&pair.every(v=>typeof v==="string"))
            .map(pair=>root.RadioFormats.normalizeFormat(pair)).filter(Boolean);
    }
    function favouriteFormats(value, catalog, pairs=formats(value,catalog)) {
        // Keep catalogue IDs stable and recognize declared formats outside the confirmed catalogue.
        return pairs.length?pairs:[value].flat(Infinity).filter(raw=>typeof raw==="string"&&raw.trim())
            .map(raw=>root.RadioFormats.normalizeFormat(raw)||["other-formats","raw:"+clean(raw),raw.trim()]);
    }
    function favouriteFormatRank(pairs, priorities) {
        let rank=Infinity;
        for(const [category,genre] of pairs){
            rank=Math.min(rank,priorities.get(category)??Infinity);
            if(genre)rank=Math.min(rank,priorities.get(category+"/"+genre)??Infinity);
        }
        return rank;
    }
    // Apply the station asset prefix and allow only ordinary web image URLs.
    function logoUrl(value,prefix,origin) {
        if(typeof value!=="string"||!value.trim())return "";
        try {
            const base=new URL(prefix?prefix.replace(/\/+$/,"")+"/":"/",origin);
            const path=value.trim();
            const url=new URL(/^(?:[a-z][a-z\d+.-]*:|\/\/)/i.test(path)?path:path.replace(/^\/+/, ""),base);
            return (url.protocol==="https:"||url.protocol==="http:")&&!url.username&&!url.password?url.href:"";
        }catch{return "";}
    }
    function canonical(raw,cat) {
        // Resolve older format IDs before applying rules to the current station catalogue.
        const data=raw||{}, ids=new Set(data.excludedIds||[]);
        const categories=new Set(data.blockedCategories||[]),genres=new Set(data.blockedGenres||[]);
        const bands=new Set(data.blockedBands||[]);
        const blockedReception=new Set(data.blockedReceptionLevels||[]);
        const convertedLegacyFilters=[];
        if(cat) {
            const cats=new Set(cat.categories.map(c=>c.id)),gens=new Set(cat.genres.map(g=>g.id));
            for(const [id,value] of Object.entries(data.legacyUnmappedGenres||{})) {
                if(value!==false)continue;
                if(cats.has(id)||own(savedCategoryIds,id))categories.add(id);
                else if(gens.has(id)||own(savedGenreIds,id))genres.add(id);
                else continue;
                convertedLegacyFilters.push(id);
            }
            for(const [list,map] of [[categories,savedCategoryIds],[genres,savedGenreIds]]) {
                for(const id of [...list])if(own(map,id)){list.delete(id);list.add(map[id]);}
            }
        }
        const excluded=row=>!!row && (ids.has(row.id)||!!row.alias&&ids.has(row.alias));
        // Keep a station with several confirmed formats available while at least one is allowed.
        const blocked=pairs=>pairs.length>0&&pairs.every(([category,genre])=>
            categories.has(category)||!!genre&&(genres.has(genre)||categories.has(genre)));
        return {categories,genres,bands,blockedReception,excluded,blocked,convertedLegacyFilters};
    }
    // Send only changed fields. A single toggle need not upload every profile
    // or an entire exclusion list. The server still validates the merged result.
    function delta(previous,next) {
        const prior=new Map(previous.profiles.map(p=>[p.id,p]));
        const patch={deltaVersion:1,set:{},profiles:[],removed:[]};
        for(const k of ["theme","game","activeProfileId","languagePreference","showFavouriteListInPlayer","automaticUpdates"])
            if(previous[k]!==next[k])patch.set[k]=next[k];
        if(JSON.stringify(previous.blockedReceptionLevels||[])!==JSON.stringify(next.blockedReceptionLevels||[]))
            patch.set.blockedReceptionLevels=next.blockedReceptionLevels||[];
        for(const p of next.profiles){
            const old=prior.get(p.id);
            if(!old){patch.profiles.push(p);continue;}
            prior.delete(p.id);
            const update={id:p.id,games:{}};
            if(old.name!==p.name)update.name=p.name;
            for(const g of ["ats","ets2"]){
                const before=old.games[g],after=p.games[g],diff={};
                for(const k of ["blockedCategories","blockedGenres","legacyUnmappedGenres",...(g==="ats"?["blockedBands"]:[])])
                    if(JSON.stringify(before[k])!==JSON.stringify(after[k]))diff[k]=after[k];
                if(JSON.stringify(before.excludedIds)!==JSON.stringify(after.excludedIds)){
                    const a=new Set(before.excludedIds),b=new Set(after.excludedIds);
                    const add=after.excludedIds.filter(x=>!a.has(x));
                    const remove=before.excludedIds.filter(x=>!b.has(x));
                    if(add.length+remove.length<after.excludedIds.length)diff.exclusions={add,remove};
                    else diff.excludedIds=after.excludedIds;
                }
                if(Object.keys(diff).length)update.games[g]=diff;
            }
            if(update.name||Object.keys(update.games).length)patch.profiles.push(update);
        }
        patch.removed=[...prior.keys()];
        return patch;
    }
    root.LRPolicy={inventory,formats,favouriteFormats,favouriteFormatRank,canonical,key,clean,areaLabel,placeLabel,localizedPlaceLabel,atsBand,atsBands,receptionLevels,logoUrl,delta};
})(globalThis);

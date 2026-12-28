// Read the configured station and city scripts in a script-only sandbox.
// This grants no parent DOM, storage, session, API token or playback access.
"use strict";
if(parent!==window) {
    // The ATS city catalogue uses $.extend to combine its regional place tables.
    window.$={extend:Object.assign};
    addEventListener("message",async function init(e){
        if(e.source!==parent || e.origin!==location.origin || !["ats","ets2"].includes(e.data?.game))return;
        removeEventListener("message",init);
        const {game,url,places}=e.data;
        const load=src=>new Promise(resolve=>{
            if(!src)return resolve(false);
            const script=document.createElement("script");
            script.onload=()=>resolve(true);script.onerror=()=>resolve(false);
            script.src=src;document.head.append(script);
        });
        // The station list remains usable if optional city metadata loads slowly.
        const [loaded]=await Promise.all([load(url),Promise.race([load(places),new Promise(resolve=>setTimeout(resolve,4500))])]);
        let rows=null;
        if(loaded){try{rows=LRPolicy.inventory(game,window.stations,window.country_properties).rows;}catch{}}
        parent.postMessage({game,rows},e.origin);
    });
}

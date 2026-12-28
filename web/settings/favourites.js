// The favourites manager uses the same inventory and active file as the settings page and player.
(function (root) {
    "use strict";
    const {clean,key}=LRPolicy;

    function mount({$,t,fmt,label,node,button,check,option,notify,ask,download,request,names,mutate,fileAction,selectLibraryGame,stationArtwork,categoryHeader,categoryGenreMatches,state}) {
        let libraries={}, library={active:"",defaultName:null,files:[],titles:{}}, libraryVersion=0, reading=false, area="", exporting=false;
        let areas=new Map(), drag=null, limit=60, previousGame, showAllFavourites=false;
        const selectedFormats=new Set(),formatOverrides=new Map();
        const openCategories=new Set();
        let generated=null,generatorPage=0,formatIndex,filterIndex,showAll=false;
        let sortBy="location",sortDirection=1;
        const pageSize=20, citiesPerPage=10;
        let cityPage=0, cityScope="", selectedRegions=[];
        const statePicker=$("favouriteState"), regionPicker=$("favouriteRegion"), groupsPanel=$("favouriteGroups");
        const pagers=[$("favouriteTopPager"),$("favouriteBottomPager")];
        const manager=$("favorites");
        const areaInput=$("favouriteArea");
        const stationQuery=$("favouriteStationQuery");
        const bandPick=$("favouriteBand"), genrePick=$("favouriteGenre");
        const details=$("favouriteGenerator");
        const defaultButtons=[$("setOverviewDefaultFavouriteList"),$("setDefaultFavouriteList")];
        const areaPicker=LRPicker.create(areaInput,areaInput,id=>{
            showAllFavourites=false;setArea(id);renderArea();
        },{empty:()=>t("noResults")});
        const areaToggle=button("▾",()=>areaPicker.toggle(),"favourite-area-toggle");
        areaInput.parentNode.append(areaToggle);
        areaToggle.onpointerdown=e=>e.preventDefault();

        function selectOptions(el, choices) {
            option(el,choices,el.value);
        }

        function renderFiles() {
            const {favFile,favError,favBusy,favRev,inventory,game,scope}=state();
            const original="favourites_"+scope+".json";
            library=libraries[scope]||{active:original,defaultName:null,files:[],titles:{}};
            const active=favError?library.active:favFile||original;
            // A filename unambiguously identifies its game. In the combined view
            // the editor offers both libraries while Overview retains its game switch.
            const choicesFor=g=>{
                const base="favourites_"+g+".json",catalogue=libraries[g];
                const current=state().snapshots[g]?.file||base;
                const files=new Set(catalogue?.files||[]);
                if(current!==base)files.add(current);
                return [[base,t("defaultFavouriteFile")+" - "+base],
                    ...[...files].map(name=>[name,titleFor(name,catalogue)+" - "+name])];
            };
            const overview=$("overviewFavouriteFile"),manager=$("activeFavouriteFile");
            option(overview,choicesFor(scope),active);
            option(manager,game==="both"?["ats","ets2"].flatMap(choicesFor):choicesFor(scope),active);
            overview.disabled=manager.disabled=favBusy||!favRev;
            $("overviewFavouriteGame").hidden=game!=="both";
            $("overviewFavouriteGame").value=scope;
            $("overviewFavouriteGame").disabled=favBusy;
            $("renameFavouriteList").disabled=$("deleteFavouriteList").disabled=favBusy||favError||!favRev||active===original;
            $("favouriteOptions").disabled=favBusy||!favRev;
            const alreadyDefault=active===library.defaultName;
            for(const button of defaultButtons)button.disabled=favBusy||favError||!favRev||library.defaultName===null||alreadyDefault;
            $("favouriteFileMode").hidden=!favError;
            $("favouriteFileMode").textContent=favError?t("favError"):"";
            $("importFavourites").disabled=favBusy||favError||!favRev;
            $("exportLegacyFavourites").disabled=favBusy||favError||!favRev;
            $("newFavouriteList").disabled=favBusy;
            $("manageGenreOrder").disabled=favBusy||favError||!favRev||!inventory.loaded&&!inventory.failed;
        }

        function titleFor(name,catalogue=library){
            const inferred=name.replace(/_(ats|ets2)\.json$/i,"").replace(/^favou?rites[_ -]+/i,"").replace(/_/g," ");
            return catalogue.titles?.[name]||(inferred.charAt(0).toLocaleUpperCase()+inferred.slice(1));
        }
        async function poll() {
            if(reading||manager.hidden&&$("overview").hidden||state().favBusy)return;
            reading=true;
            const version=libraryVersion;
            try {
                const result=await request("favourite-files");
                if(version===libraryVersion){libraries=result.games;renderFiles();}
            }catch{
                // The favourites snapshot and the saved selection stay usable during a failed list refresh.
            }finally{reading=false;}
        }

        function renderAreas() {
            const {inventory,game,fav,lang}=state();
            const locations=new Map((inventory.sorted||[]).map(([id,name])=>
                [id,inventory.displayLocations?.get(id)||(game==="ets2"?LRPolicy.placeLabel(name):name)]));
            for(const id of Object.keys(fav))if(!locations.has(id)&&names(id).length)
                locations.set(id,LRPolicy.areaLabel(game==="both"?id.slice(id.indexOf(":")+1):id));
            const counts=new Map();
            for(const name of locations.values())counts.set(name,1+(counts.get(name)||0));
            areas=new Map([...locations].map(([id,name])=>[id,counts.get(name)>1?name+" ("+(game==="both"?id.split(":")[0].toUpperCase():id)+")":name]));
            areaPicker.setOptions([...areas].sort((a,b)=>a[1].localeCompare(b[1],lang)));
            areaToggle.setAttribute("aria-label",t("findFavouriteArea"));
            if(area&&!areas.has(area))setArea("");
            if(area&&!showAllFavourites&&document.activeElement!==areaInput)areaInput.value=areas.get(area);
            areaInput.placeholder=t("findFavouriteArea");
        }

        function setArea(next) {
            clearTail();area=next;areaInput.value=areas.get(next)||"";
            for(const field of [stationQuery,bandPick,genrePick])field.value="";
            limit=60;
        }

        // The view has already scoped each area to its file, including shared IDs.
        function visibleNames(id) { return names(id); }

        function reorder(id,from,to) {
            const order=visibleNames(id);
            if(from===to||from<0||from>=order.length||to<0||to>=order.length)return;
            const visible=new Set(order);
            order.splice(to,0,order.splice(from,1)[0]);
            // Keep the relative order of any entries outside the current view.
            let next=0;
            const change={area:id,names:names(id).map(name=>visible.has(name)?order[next++]:name)};
            if(from===0||to===0)change.preferred=order[0];
            mutate([change],true);
        }

        function savedRows(id,values,locked,inventory,offset=0) {
            const scope=showAllFavourites?id+"-":"";
            return values.map((name,index)=>{
                const row=node("li",null,"favourite-row"),rank=node("span",String(index+1),"favourite-rank");
                const text=node("div",name,"details"),actions=node("div",null,"actions");
                if(index===0)text.append(node("small",t("preferredFavourite")));
                const handle=node("span","⠿","favourite-drag");
                handle.draggable=!locked&&values.length>1;
                handle.hidden=values.length<2;
                handle.setAttribute("aria-hidden","true");
                handle.ondragstart=e=>{
                    drag={area:id,index,revision:state().favRev};
                    e.dataTransfer.effectAllowed="move";
                    e.dataTransfer.setData("text/plain",name);
                };
                handle.ondragend=()=>{drag=null;};
                row.ondragover=e=>{if(drag?.area===id)e.preventDefault();};
                row.ondrop=e=>{
                    if(!drag||drag.area!==id)return;
                    e.preventDefault();
                    if(!locked&&drag.revision===state().favRev)reorder(id,drag.index,index);
                    drag=null;
                };
                rank.prepend(handle);
                const prefer=button(t("preferFavourite"),()=>reorder(id,index,0),null,"favourite-prefer-"+scope+index);
                prefer.disabled=locked;prefer.hidden=index===0;
                const remove=button(t("removeFavorite"),
                    ()=>mutate([{area:id,names:names(id).filter(value=>value!==name)}],true),"danger","favourite-remove-"+scope+index);
                remove.disabled=locked;
                actions.append(prefer,remove);
                const stationKey=key(id,name);
                row.append(rank,stationArtwork(inventory.logoByKey?.get(stationKey),name,offset+index),text,actions);
                return row;
            });
        }

        // A shorter last page can force the browser to scroll up. Reserve
        // only the missing pixels until the user scrolls away or changes views.
        function clearTail(){
            manager.style.removeProperty("padding-bottom");
            window.removeEventListener("scroll",releaseTail);
        }
        function releaseTail(){
            if(manager.hidden||window.scrollY+innerHeight<=document.documentElement.scrollHeight-
                    (parseFloat(manager.style.paddingBottom)||0)+1)clearTail();
        }
        function refreshAfterEdit(refresh){
            const pos=window.scrollY;
            clearTail();
            refresh();
            const shortfall=Math.ceil(pos+innerHeight-document.documentElement.scrollHeight);
            if(shortfall>0 && pos>0){
                manager.style.paddingBottom=shortfall+"px";
                window.addEventListener("scroll",releaseTail,{passive:true});
            }
            window.scrollTo(window.scrollX,pos);
        }

        // Group before slicing. A city with multiple saved stations always
        // remains a single unit, including during drag-and-drop or deletion.
        function renderAllFavourites(locked) {
            const {inventory,fav,lang,scope}=state();
            const ats=scope==="ats";
            const groups=[],available=new Map();
            for(const id of Object.keys(fav)){
                const values=visibleNames(id);
                if(!values.length)continue;
                // ATS groups cities by subdivision. ETS2 uses the original
                // area ID so equal translated labels never merge distinct regions.
                const title=areas.get(id)||LRPolicy.areaLabel(id);
                const code=ats?inventory.byArea?.get(id)?.find(row=>row.state)?.state:id;
                if(code)available.set(code,ats?inventory.states.get(code)||code:title);
                groups.push({id,values,code,title});
            }
            $("favouriteStateField").hidden=!ats;
            $("favouriteRegionField").hidden=ats;
            const picker=ats?statePicker:regionPicker;
            // Keep a selected filter after its last station is removed. Otherwise
            // an empty view would unexpectedly jump back to every other region.
            for(const item of picker.selectedOptions)
                if(selectedRegions.includes(item.value)&&!available.has(item.value))available.set(item.value,item.textContent);
            const choices=[...available].sort((a,b)=>a[1].localeCompare(b[1],lang));
            option(picker,choices,selectedRegions);
            picker.disabled=!choices.length;
            const matches=groups.filter(g=>!selectedRegions.length||selectedRegions.includes(g.code))
                .sort((a,b)=>a.title.localeCompare(b.title,lang));
            const total=Math.max(1,Math.ceil(matches.length/citiesPerPage));
            cityPage=Math.max(0,Math.min(cityPage,total-1));
            const start=cityPage*citiesPerPage;
            let offset=0;
            groupsPanel.replaceChildren(...matches.slice(start,start+citiesPerPage).map(({id,title,values})=>{
                const section=node("section",null,"favourite-group"),list=node("ol",null,"favourite-list");
                list.append(...savedRows(id,values,locked,inventory,offset));
                offset+=values.length;
                section.append(node("h3",title),list);
                return section;
            }));
            if(!matches.length)groupsPanel.append(node("p",t(groups.length?"noResults":"noFavourites")));
            for(const pager of pagers){
                pager.hidden=total===1;
                pager.firstElementChild.disabled=cityPage===0;
                pager.lastElementChild.disabled=cityPage===total-1;
                pager.querySelector("span").textContent=t("pageOf",{current:fmt(cityPage+1),total:fmt(total)});
            }
        }

        statePicker.onchange=regionPicker.onchange=event=>{
            selectedRegions=[...event.target.selectedOptions].map(item=>item.value);
            clearTail();cityPage=0;renderArea();
        };
        for(const pager of pagers)for(const button of pager.querySelectorAll("button")){
            button.onclick=()=>{
                cityPage+=Number(button.dataset.step);
                clearTail();renderArea();
                if(pager===pagers[1])$("allFavourites").scrollIntoView({block:"start"});
            };
        }

        function renderArea() {
            const {inventory,favError,favBusy,lang}=state(), locked=favBusy||favError;
            const all=$("allFavourites"),toggle=$("toggleAllFavourites");
            toggle.textContent=t(showAllFavourites?"showFavouriteAreaSelection":"showAllFavourites");
            toggle.setAttribute("aria-expanded",showAllFavourites);
            all.hidden=!showAllFavourites;
            $("favouriteAreaDetails").hidden=showAllFavourites||!area;
            if(showAllFavourites){renderAllFavourites(locked);return;}
            if(groupsPanel.firstChild)groupsPanel.replaceChildren();
            if(!area)return;
            $("favouriteAreaTitle").textContent=areas.get(area);
            const values=visibleNames(area),clear=$("clearAreaFavourites");
            clear.hidden=!values.length;clear.disabled=locked;
            $("favouriteOrder").hidden=values.length<2;
            $("areaFavourites").replaceChildren(...savedRows(area,values,locked,inventory));
            const rows=inventory.byArea?.get(area)||[];
            const bands=[...new Set(rows.map(r=>r.band).filter(Boolean))].sort();
            selectOptions(bandPick,[["",t("allBands")],...bands.map(b=>[b,b])]);
            const genres=new Map();
            for(const row of rows)for(const pair of row.pairs)for(const id of pair)
                if(id)genres.set(id,formatLabel(id));
            selectOptions(genrePick,[["",t("allGenres")],...[...genres].sort((a,b)=>a[1].localeCompare(b[1],lang))]);
            renderStations();
        }

        function renderStations() {
            if(!area)return;
            const {inventory,favError,favBusy}=state();
            const search=clean(stationQuery.value).split(/\s+/), values=names(area), saved=new Set(values);
            const rows=(inventory.byArea?.get(area)||[]).filter(r=>search.every(part=>r.search.includes(part))&&
                (!bandPick.value||r.band===bandPick.value)&&(!genrePick.value||r.pairs.some(pair=>pair.includes(genrePick.value))));
            $("favouriteStationCount").textContent=inventory.loaded?rows.length?t("stationCount",{count:fmt(rows.length)}):t("none"):
                t(inventory.failed?"missingList":"loading");
            $("moreFavouriteStations").hidden=rows.length<=limit;
            $("favouriteStations").replaceChildren(...rows.slice(0,limit).map((r,index)=>{
                const item=node("li",null,"row"), text=node("div",r.name,"details");
                const ambiguous=r.ambiguous;
                text.append(node("small",[r.callsign,r.frequency,r.band,r.labels,ambiguous?t("favoriteAmbiguous"):""].filter(Boolean).join(" · ")));
                const add=button(t(saved.has(r.name)?"alreadyFavourite":"makeFavorite"),
                    ()=>mutate([{area,names:[...names(area),r.name]}],true),null,"favourite-add-"+r.id);
                add.disabled=saved.has(r.name)||ambiguous||favError||favBusy;
                item.append(stationArtwork(r,"",index),text,add);return item;
            }));
        }

        function formatLabel(id) {
            return label(state().catalogNames[id])||id;
        }
        const categoryLabel=id=>id==="other-formats"?t("otherFormats"):formatLabel(id);

        function editFavouriteGenres(inventory,catalog,fav){
            const draft=new Map(Object.keys(fav).map(area=>[area,new Set(names(area))]));
            const stations=new Map();
            for(const [id,row] of inventory.byKey||[])
                if(row)stations.set(id,row);
            const pairsByStation=new Map();
            function pairs(area,name){
                const id=key(area,name);
                if(!pairsByStation.has(id)){
                    const row=stations.get(id);
                    pairsByStation.set(id,row?LRPolicy.favouriteFormats(row.format,catalog,row.pairs):[]);
                }
                return pairsByStation.get(id);
            }
            function labels(){
                // Follow the saved station order for formats that have no explicit priority.
                const result=new Map(),categoriesWithGenres=new Set();
                for(const [area,entries] of draft)for(const name of entries)for(const [category,genre,text] of pairs(area,name)){
                    if(genre){
                        categoriesWithGenres.add(category);
                        result.set(category+"/"+genre,text||formatLabel(genre));
                    }else result.set(category,categoryLabel(category));
                }
                for(const category of categoriesWithGenres)result.delete(category);
                return result;
            }
            const {tree,rows}=indexFormats(inventory,catalog),groups=new Map();
            for(const entry of rows)for(const id of entry.ids){
                if(!groups.has(id))groups.set(id,new Map());
                groups.get(id).set(key(entry.row.area,entry.row.name),entry.row);
            }
            function groupSelection(id){
                const rows=groups.get(id);
                const total=rows?.size||0;
                let selected=0;
                for(const row of rows?.values()||[])if(draft.get(row.area)?.has(row.name))selected++;
                return {checked:total>0&&selected===total,mixed:selected>0&&selected<total};
            }
            function selectGroup(id,on){
                for(const row of groups.get(id)?.values()||[]){
                    if(on){
                        if(!draft.has(row.area))draft.set(row.area,new Set());
                        draft.get(row.area).add(row.name);
                    }else draft.get(row.area)?.delete(row.name);
                }
            }
            function remove(id){
                for(const [area,entries] of draft)for(const name of entries)if(pairs(area,name)
                    .some(([category,genre])=>id===category||id===category+"/"+genre))entries.delete(name);
            }
            return {draft,pairs,labels,tree,groupSelection,selectGroup,remove};
        }

        function editGenreOrder(exportSelection=null) {
            const {inventory,catalog,fav,favRev,favFile,lang,favouriteGenreOrder,preferredFavourites}=state();
            const dialog=$("genreOrderDialog"),choice=$("genreOrderChoice"),trigger=$("genreOrderChoice-trigger"),
                add=$("genreOrderAdd"),list=$("genreOrderList");
            const management=exportSelection?null:editFavouriteGenres(inventory,catalog,fav);
            const addFields=choice.closest(".genre-order-add"),groups=$("favouriteGenreCatalog"),opened=new Set();
            const search=$("favouriteGenreQuery");
            const categoryOrder=new Map((catalog?.categories||[]).map(({id},index)=>[id,index]));
            const groupsInOrder=management?[...management.tree].sort(([a],[b])=>
                (categoryOrder.get(a)??categoryOrder.size)-(categoryOrder.get(b)??categoryOrder.size)||categoryLabel(a).localeCompare(categoryLabel(b),lang)):[];
            let choices=management?management.labels():new Map();
            const suggested=new Set(exportSelection?.formats||[]);
            for(const {row} of exportSelection?.entries||[])for(const [category,genre,text] of LRPolicy.favouriteFormats(row.format,catalog,row.pairs)){
                choices.set(category,categoryLabel(category));
                if(genre)choices.set(category+"/"+genre,text||formatLabel(genre));
                if(!suggested.has(category))suggested.add(genre?category+"/"+genre:category);
            }
            const savedPriorities=new Map(favouriteGenreOrder.map((id,index)=>[id,index]));
            const effectiveRank=id=>Math.min(savedPriorities.get(id)??Infinity,savedPriorities.get(id.split("/")[0])??Infinity);
            const order=(exportSelection?[...suggested].filter(id=>choices.has(id)):
                [...choices.keys()].sort((a,b)=>effectiveRank(a)-effectiveRank(b))).slice(0,256);
            const initialOrder=[...order];
            const title=id=>choices.get(id)||(id.includes("/")?formatLabel(id.slice(id.indexOf("/")+1).replace(/^raw:/,"")):categoryLabel(id));
            const options=exportSelection?[...choices].sort((a,b)=>a[1].localeCompare(b[1],lang)):[];
            addFields.hidden=!exportSelection;
            $("genreOrderTitle").textContent=t(management?"manageFavouriteGenres":"adjustGenreOrder");
            $("genreOrderHelp").textContent=t(management?"manageFavouriteGenresHelp":"genreOrderHelp");
            $("saveGeneratedListHelp").hidden=!exportSelection;
            $("addFavouriteGenres").hidden=$("favouriteGenreOrderHeading").hidden=!management;
            dialog.classList.toggle("manage-genres",!!management);
            search.value="";
            search.oninput=()=>{groups.scrollTop=0;renderCatalog();};
            search.onkeydown=event=>{if(event.key==="Enter")event.preventDefault();};
            let dragged=null;
            function refreshManagement(focus){
                choices=management.labels();
                const retained=order.filter(id=>choices.has(id));
                order.splice(0,order.length,...retained,...[...choices.keys()].filter(id=>!retained.includes(id)).slice(0,256-retained.length));
                renderOrder();renderCatalog(focus);
            }
            function renderCatalog(focus){
                if(!management)return;
                const query=clean(search.value),result=[];
                for(const [id,genres] of groupsInOrder){
                    const name=categoryLabel(id);
                    const hits=categoryGenreMatches(query,name,[...genres]);
                    if(query&&!hits.length&&!clean(name).includes(query))continue;
                    const group=node("div"),open=opened.has(id)||!!query;
                    const target="-favourite-catalog-"+id;
                    const selection=management.groupSelection(id);
                    const active=selection.checked?genres.size:[...genres.keys()].filter(genre=>{
                        const selected=management.groupSelection(genre);
                        return selected.checked||selected.mixed;
                    }).length;
                    const head=categoryHeader({id:target,name,open,expandable:!!genres.size,
                        count:genres.size?active+" / "+genres.size:"",...selection,onChange:on=>{
                            management.selectGroup(id,on);refreshManagement("toggle"+target);
                        },onToggle:()=>{
                        if(query)search.value="";
                        if(open)opened.delete(id);else opened.add(id);
                        renderCatalog("cat"+target);
                    }});
                    group.append(head);
                    if(open&&hits.length){
                        const children=node("div",null,"children");
                        for(const [genre,title] of hits){
                            const selected=management.groupSelection(genre),focusId="child"+target+"-"+genre;
                            const item=check(title,selected.checked,on=>{
                                management.selectGroup(genre,on);refreshManagement(focusId);
                            },focusId);
                            item.firstChild.indeterminate=selected.mixed;
                            children.append(item);
                        }
                        group.append(children);
                    }
                    result.push(group);
                }
                groups.replaceChildren(...result);
                if(!result.length)groups.append(node("p",t(query?"noResults":"noVerifiedFormats")));
                if(focus)[...groups.querySelectorAll("[data-focus]")].find(control=>control.dataset.focus===focus)?.focus();
            }
            function movePriority(from,to){
                if(from!==to)order.splice(to,0,order.splice(from,1)[0]);
            }
            function renderOrder(focus){
                if(exportSelection)option(choice,[["",t("pickGenrePriority")],...options.filter(([id])=>!order.includes(id))],"");
                add.disabled=true;
                list.replaceChildren(...order.map((id,index)=>{
                    const item=node("li"),line=node("div",null,"genre-order-item");
                    const handle=node("span","⠿","favourite-drag");
                    handle.draggable=order.length>1;
                    handle.title=t("dragGenrePriority");
                    handle.setAttribute("aria-hidden","true");
                    handle.ondragstart=event=>{
                        dragged=index;event.dataTransfer.effectAllowed="move";
                        event.dataTransfer.setData("text/plain",id);
                    };
                    handle.ondragend=()=>{dragged=null;};
                    item.ondragover=event=>{if(dragged!==null)event.preventDefault();};
                    item.ondrop=event=>{
                        if(dragged===null)return;
                        event.preventDefault();movePriority(dragged,index);dragged=null;renderOrder();
                    };
                    const move=(offset,mark,description)=>{
                        const control=button(mark,()=>{
                            movePriority(index,index+offset);
                            renderOrder([index+offset,offset<0?0:1]);
                        });
                        control.disabled=index+offset<0||index+offset>=order.length;
                        control.setAttribute("aria-label",t(description,{name:title(id)}));
                        return control;
                    };
                    const remove=button("×",()=>{
                        order.splice(index,1);
                        if(management){management.remove(id);refreshManagement();$("genreOrderSave").focus();}
                        else{renderOrder();trigger.focus();}
                    });
                    const removeLabel=t(management?"removeFormatFavourites":"removeGenrePriority",{name:title(id)});
                    remove.setAttribute("aria-label",removeLabel);remove.title=removeLabel;
                    line.append(handle,node("span",title(id),"genre-priority-name"),move(-1,"↑","raiseGenrePriority"),move(1,"↓","lowerGenrePriority"));
                    line.append(remove);
                    item.append(line);return item;
                }));
                $("genreOrderEmpty").hidden=order.length>0;
                if(focus){
                    const controls=list.children[focus[0]]?.querySelectorAll("button");
                    (controls?.[focus[1]].disabled?controls[1-focus[1]]:controls?.[focus[1]])?.focus();
                }
            }
            choice.onchange=()=>{add.disabled=!choice.value||order.length>=256;};
            add.onclick=()=>{if(choice.value){order.push(choice.value);renderOrder();trigger.focus();}};
            $("genreOrderSave").textContent=t(exportSelection?"saveGeneratedList":"ok");
            dialog.querySelector("form").onsubmit=event=>{
                if(event.submitter?.value!=="save")return;
                event.preventDefault();
                dialog.close("save");
                if(exportSelection){exportSelection.save(order);return;}
                const current=state();
                if(current.favRev!==favRev||current.favFile!==favFile||current.favBusy||current.favError){notify(t("favConflict"));return;}
                const orderChanged=order.length!==initialOrder.length||order.some((id,index)=>id!==initialOrder[index]);
                const priorities=new Map(order.map((id,index)=>[id,index]));
                // Sync legacy per-area order with the new priorities and preserve explicit station preferences.
                const changes=[...management.draft].flatMap(([area,entries])=>{
                    const previous=names(area),preferred=Object.hasOwn(preferredFavourites,area)?preferredFavourites[area]:null;
                    const rank=name=>name===preferred?-1:LRPolicy.favouriteFormatRank(management.pairs(area,name),priorities);
                    const sorted=[...entries];
                    if(orderChanged)sorted.sort((a,b)=>rank(a)-rank(b));
                    return sorted.length!==previous.length||sorted.some((name,index)=>name!==previous[index])?[{area,names:sorted}]:[];
                });
                if(changes.length||orderChanged)mutate(changes,true,orderChanged?order:undefined);
            };
            renderOrder();renderCatalog();dialog.returnValue="";dialog.showModal();(exportSelection?trigger:search).focus();
        }

        function generatorChoice(id,text,on,change) {
            const row=node("label",null,"choice"),checkbox=node("input");
            checkbox.type="checkbox";checkbox.id=id;checkbox.checked=on;
            checkbox.onchange=()=>{change(checkbox.checked);updateGenerator();};
            row.append(checkbox,node("span",text));
            return row;
        }

        function indexFormats(inventory,catalog) {
            if(formatIndex?.inventory===inventory&&formatIndex.catalog===catalog)return formatIndex;
            const tree=new Map();
            const rows=inventory.rows.filter(row=>!row.ambiguous).map(row=>{
                const pairs=LRPolicy.favouriteFormats(row.format,catalog,row.pairs);
                const ids=new Set();
                for(const [category,genre,raw] of pairs){
                    ids.add(category);
                    if(!tree.has(category))tree.set(category,new Map());
                    if(genre){
                        const id=category+"/"+genre;
                        ids.add(id);tree.get(category).set(id,raw||state().catalogNames[genre]?.label||genre);
                    }
                }
                return {row,ids};
            });
            return formatIndex={inventory,catalog,tree,rows};
        }

        function renderFormatTree(index,lang) {
            const name=categoryLabel;
            const groups=[];
            // A category checkbox selects the whole family. A genre selects only its catalogue pair.
            for(const [id,genres] of [...index.tree].sort((a,b)=>name(a[0]).localeCompare(name(b[0]),lang))){
                const matches=[...genres];
                const open=openCategories.has(id),checked=selectedFormats.has(id);
                const active=checked?genres.size:[...genres.keys()].filter(key=>selectedFormats.has(key)).length;
                function set(key,on){
                    if(on)selectedFormats.add(key);else selectedFormats.delete(key);
                    if(key===id)for(const genre of genres.keys())selectedFormats.delete(genre);
                    for(const entry of index.rows)if(entry.ids.has(key))formatOverrides.delete(entry.row.id);
                    generatorPage=0;
                }
                groups.push(categoryHeader({id:"-generator-"+id,name:name(id),open,expandable:!!genres.size,
                    onToggle:()=>{
                        if(open)openCategories.delete(id);else openCategories.add(id);
                        updateGenerator();
                    },
                    count:genres.size?active+" / "+genres.size:"",checked,mixed:!checked&&active>0,
                    onChange:on=>{set(id,on);updateGenerator();}
                }));
                if(!open||!matches.length)continue;
                const children=node("div",null,"children");
                for(const [key,text] of matches.sort((a,b)=>a[1].localeCompare(b[1],lang)))
                    children.append(generatorChoice("generator-format-"+key,text,checked||selectedFormats.has(key),on=>{
                        if(checked){
                            selectedFormats.delete(id);
                            for(const genre of genres.keys())selectedFormats.add(genre);
                        }
                        set(key,on);openCategories.add(id);
                    }));
                groups.push(children);
            }
            $("generatorFormats").replaceChildren(...groups);
            if(!groups.length)$("generatorFormats").append(node("p",t("noVerifiedFormats")));
        }

        function updateGenerator() {
            if(!details.open)return;
            const {generatorInventory:inventory,catalog,lang,favBusy}=state(),focused=document.activeElement?.id;
            const index=indexFormats(inventory,catalog);
            if(!$("generatorFormatPanel").hidden)renderFormatTree(index,lang);
            $("showAllGeneratorStations").setAttribute("aria-pressed",showAll);
            const formatted=index.rows.filter(item=>[...item.ids].some(id=>selectedFormats.has(id)));
            const formatMatches=new Set(formatted.map(item=>item.row.id));
            const isSelected=row=>formatOverrides.get(row.id)??formatMatches.has(row.id);
            const matches=index.rows.filter(entry=>isSelected(entry.row));
            $("generatorStationCount").textContent=t("selected",{count:fmt(matches.length)});
            const chips=$("generatorCategoryScope");
            chips.hidden=!selectedFormats.size;
            chips.replaceChildren(...[...selectedFormats].map(id=>{
                const [category]=id.split("/");
                const name=index.tree.get(category)?.get(id)||categoryLabel(category);
                const chip=button(name+" ×",()=>{
                    selectedFormats.delete(id);
                    for(const entry of index.rows)if(entry.ids.has(id))formatOverrides.delete(entry.row.id);
                    generatorPage=0;updateGenerator();
                },null,"generator-chip-"+id);
                return chip;
            }));
            const only=$("generatorSelectedOnly").checked;
            const value=(row,column)=>column==="format"?row.labels:column==="location"?row.locationDisplay||row.location:row.name;
            const collator=new Intl.Collator(lang,{numeric:true,sensitivity:"base"});
            const columns=[["name","generatorNameFilter"],["location","generatorLocationFilter"],["format","generatorFormatFilter"]];
            // Populate menus from the whole unambiguous catalogue. Reuse
            // them while toggling stations, even if the table has no results.
            if(filterIndex?.index!==index||filterIndex.lang!==lang){
                for(const [column,id] of columns){
                    const select=$(id),active=[...select.selectedOptions].map(item=>item.value);
                    const values=[...new Set(index.rows.map(({row})=>value(row,column)||"–"))].sort(collator.compare);
                    option(select,values.map(text=>[text,text]),active);
                }
                filterIndex={index,lang};
            }
            const filters=columns.map(([column,id])=>[column,new Set([...$(id).selectedOptions].map(item=>item.value))])
                .filter(([,entries])=>entries.size);
            // A filter can start a search on its own. Previewing a match does
            // not add it to the exported list until its checkbox is selected.
            const display=index.rows.map(item=>item.row).filter(row=>
                (showAll||filters.length||formatMatches.has(row.id)||isSelected(row))&&
                (!only||isSelected(row))&&filters.every(([column,entries])=>entries.has(value(row,column)||"–")))
                .sort((a,b)=>sortDirection*collator.compare(value(a,sortBy),value(b,sortBy)));
            const pages=Math.max(1,Math.ceil(display.length/pageSize));
            generatorPage=Math.min(generatorPage,pages-1);
            $("generatorPager").hidden=pages===1;
            $("previousGeneratorPage").disabled=generatorPage===0;
            $("nextGeneratorPage").disabled=generatorPage+1===pages;
            $("generatorPage").textContent=t("pageOf",{current:fmt(generatorPage+1),total:fmt(pages)});
            for(const sort of $("generatorResults").querySelectorAll("[data-sort]"))
                sort.closest("th").setAttribute("aria-sort",sort.dataset.sort!==sortBy?"none":sortDirection===1?"ascending":"descending");
            function setStation(row,on){
                if(on===formatMatches.has(row.id))formatOverrides.delete(row.id);else formatOverrides.set(row.id,on);
            }
            const toggle=$("toggleGeneratorStations"), selectedCount=display.filter(isSelected).length;
            toggle.disabled=!display.length;
            toggle.checked=display.length>0&&selectedCount===display.length;
            toggle.indeterminate=selectedCount>0&&!toggle.checked;
            toggle.setAttribute("aria-label",t("toggleGeneratorStations"));
            // Apply the checkbox to all filtered results, including the other pages.
            toggle.onchange=()=>{display.forEach(row=>setStation(row,toggle.checked));updateGenerator();};
            $("generatorStationRows").replaceChildren(...display.slice(generatorPage*pageSize,(generatorPage+1)*pageSize).map((row,index)=>{
                const item=node("tr",null,"generator-station"),station=node("td");
                const choice=generatorChoice("generator-station-"+row.id,row.name,isSelected(row),on=>setStation(row,on));
                choice.insertBefore(stationArtwork(row,"",index),choice.lastChild);
                station.append(choice);item.append(station,node("td",row.locationDisplay||row.location),node("td",row.labels||"–"));
                return item;
            }));
            if(!display.length){const empty=node("td",t("noResults"));empty.colSpan=3;const row=node("tr");row.append(empty);$("generatorStationRows").append(row);}
            // Sorting and filtering the table only affects the preview. Export uses the confirmed priority order.
            generated=matches.length?matches:null;
            $("generatorPreview").textContent=t(!inventory.loaded?inventory.failed?"missingList":"loading":
                !showAll&&!filters.length&&!selectedFormats.size&&!formatOverrides.size?"chooseGeneratorFormat":!matches.length?"none":"generatorMatches",
                {count:fmt(matches.length),areas:fmt(new Set(matches.map(entry=>entry.row.area)).size)});
            $("exportGeneratedFavourites").disabled=!generated||exporting||favBusy;
            if(focused?.startsWith("generator-"))$(focused)?.focus({preventScroll:true});
        }

        function render() {
            const {game,scope,favFile}=state();
            // A new revision of the same file is an edit, not a navigation.
            const context=game+"/"+scope+"/"+favFile;
            if(cityScope!==context){
                clearTail();cityPage=0;selectedRegions=[];cityScope=context;
                setArea("");
            }
            if(previousGame!==game){
                setArea("");drag=null;selectedFormats.clear();
                for(const id of ["generatorNameFilter","generatorLocationFilter","generatorFormatFilter"])$(id).selectedIndex=-1;
                filterIndex=null;
                formatOverrides.clear();openCategories.clear();showAll=false;generatorPage=0;previousGame=game;
            }
            renderFiles();renderAreas();renderArea();updateGenerator();
        }

        function fileName(value,fallback) {
            const name=(value.trim()||fallback).toLowerCase();
            return /\.json$/i.test(name)?name:name+".json";
        }

        function promptListName(title,message,submit,defaultValue="",initialValue="",continueToSort=false){
            const input=node("input");
            input.placeholder=defaultValue||t("favouriteListName");input.maxLength=104;
            input.autocomplete="off";
            input.setAttribute("aria-label",t("favouriteListName"));
            function save(value){
                // Keep the original display title and use only letters and numbers in the filename.
                const title=value.replace(/[\u0000-\u001f\u007f-\u009f]+/g," ").trim();
                if(!title)return notify(t("invalidFavouriteFile"));
                const suffix=title.replace(/^favourites_/i,"").replace(/\.json$/i,"").normalize("NFKD")
                    .toLowerCase().replace(/\p{M}/gu,"").replace(/[^\p{L}\p{N}]+/gu,"_").replace(/^_+|_+$/g,"")
                    .slice(0,84).replace(/(?:_|[\uD800-\uDBFF])+$/g,"");
                return submit("favourites_"+(suffix||"list")+".json",title);
            }
            input.value=initialValue;
            ask(title,message,save,input,{scope:"library",defaultValue,okText:continueToSort?t("continueExport"):t("ok")});
        }

        areaInput.oninput=()=>{
            const value=clean(areaInput.value);
            const match=[...areas].find(([id,name])=>value===clean(name)||value===clean(id));
            if(showAllFavourites&&!match)return;
            if(match)showAllFavourites=false;
            const next=match?.[0]||"";
            if(next!==area){
                const typed=areaInput.value;
                setArea(next);
                if(!next)areaInput.value=typed;
            }
            renderArea();
        };
        $("toggleAllFavourites").onclick=()=>{
            clearTail();
            showAllFavourites=!showAllFavourites;
            areaInput.value=showAllFavourites?"":areas.get(area)||"";
            renderArea();
        };
        $("manageGenreOrder").onclick=()=>editGenreOrder(false);
        $("clearAreaFavourites").onclick=()=>{
            const id=area;
            ask(t("removeAreaFavourites"),t("confirmAreaFavourites",{area:areas.get(id)}),()=>{
                const visible=new Set(visibleNames(id));
                return mutate([{area:id,names:names(id).filter(name=>!visible.has(name))}],true);
            },null,{scope:"favourites"});
        };
        for(const field of [stationQuery,bandPick,genrePick])field.oninput=()=>{limit=60;renderStations();};
        $("moreFavouriteStations").onclick=()=>{limit+=60;renderStations();};
        async function selectFile(e){
            const name=e.target.value,target= /_(ats|ets2)\.json$/i.exec(name)?.[1]?.toLowerCase();
            const {snapshots,game}=state();
            if(!target||game!=="both"&&target!==game)return renderFiles();
            const active=snapshots[target]?.file;
            // Switching to the other game's already active file is a view change only.
            if(name===active)return selectLibraryGame(target);
            e.target.disabled=true;
            const ok=await fileAction(()=>request("favourite-files",{action:"select",game:target,name,active}),"activeFavouriteChanged");
            if(ok&&game==="both")selectLibraryGame(target);
            renderFiles();
            await poll();
        }
        $("activeFavouriteFile").onchange=$("overviewFavouriteFile").onchange=selectFile;
        async function setAsDefault(){
            const {favFile}=state();
            if(library.defaultName===null||favFile===library.defaultName)return;
            await fileAction(async()=>{
                const result=await request("favourite-files",{action:"set-default",game:state().scope,name:favFile,defaultName:library.defaultName,revision:state().snapshots[state().scope].revision});
                libraryVersion++;library.defaultName=result.defaultName;
            },"defaultFavouriteListSaved");
            await poll();
        }
        for(const button of defaultButtons)button.onclick=setAsDefault;
        $("renameFavouriteList").onclick=()=>{
            const {favFile}=state();
            if(!favFile)return;
            promptListName(t("renameFavouriteList"),t("renameFavouriteListHelp"),async(newName,title)=>{
                await fileAction(async()=>{
                    const result=await request("favourite-files",{action:"rename",game:state().scope,name:favFile,newName,title,revision:state().snapshots[state().scope].revision});
                    libraryVersion++;library.active=result.active;library.defaultName=result.defaultName;
                    library.files=[...new Set(library.files.map(file=>file===favFile?result.active:file))];
                    delete library.titles[favFile];library.titles[result.active]=title;
                },"favouriteListRenamed");
                await poll();
            },"",titleFor(favFile));
        };
        $("deleteFavouriteList").onclick=()=>{
            const {favFile}=state();
            if(!favFile)return;
            ask(t("deleteFavouriteList"),t("confirmDeleteList",{name:favFile}),async()=>{
                await fileAction(async()=>{
                    const result=await request("favourite-files",{action:"delete",game:state().scope,name:favFile,revision:state().snapshots[state().scope].revision});
                    libraryVersion++;library.defaultName=result.defaultName;
                    library.files=library.files.filter(file=>file!==favFile);
                },"favouriteListDeleted");
                await poll();
            },null,{scope:"favourites"});
        };
        // When only one game was chosen in the combined view, focus its new
        // list without changing the other game's independent playback selection.
        function focusCreated(files,primary){
            if(state().game!=="both")return;
            selectLibraryGame(primary|| (files[state().scope]?state().scope:Object.keys(files)[0]));
        }

        function chooseEmptyGames(name,title){
            const dialog=$("emptyListDialog"),checks=[...dialog.querySelectorAll("input")];
            const selected=()=>checks.filter(input=>input.checked).map(input=>input.value);
            const revision=state().favRev;
            $("emptyListQuestion").textContent=t("chooseListGames",{name:title});
            for(const box of checks){
                box.checked=true;
                box.onchange=()=>{$("createEmpty").disabled=!selected().length;};
            }
            $("createEmpty").disabled=false;
            $("cancelEmpty").onclick=()=>dialog.close();
            dialog.querySelector("form").onsubmit=async event=>{
                event.preventDefault();
                const games=selected();
                if(!games.length)return;
                dialog.close();
                let result;
                const ok=await fileAction(async()=>{
                    result=await request("favourite-files",{action:"create-empty",name,title,games,revision});
                    libraryVersion++;
                },"favouriteListExported");
                if(ok)focusCreated(result.files);
                await poll();
            };
            dialog.showModal();
        }
        $("newFavouriteList").onclick=()=>promptListName(t("newFavouriteList"),t("nameNewFavouriteList"),
            chooseEmptyGames,t("newListName"),"",true);

        function exportNamed(entries){
            if(exporting)return;
            const formats=[...selectedFormats],revision=state().favRev;
            promptListName(t("exportFavourites"),t("nameFavouriteExport"),(name,title)=>{
                const represented=new Set(entries.map(({row})=>row.game));
                const missing=["ats","ets2"].find(g=>!represented.has(g));
                function continueExport(emptyGame){
                    editGenreOrder({entries,formats,save:order=>{
                        const priorities=new Map(order.map((id,index)=>[id,index]));
                        const rank=entry=>Math.min(...[...entry.ids].map(id=>priorities.get(id)??Infinity));
                        const documents={};
                        for(const {row} of [...entries].sort((a,b)=>rank(a)-rank(b))){
                            const area=row.source?.area??row.area;
                            const doc=documents[row.game]??=Object.assign(Object.create(null),{_listName:title});
                            if(!Object.hasOwn(doc,area))doc[area]=row.name;
                            else doc[area]=[...new Set([doc[area]].flat().concat(row.name))];
                        }
                        if(order.length)for(const doc of Object.values(documents))doc._genreOrder=order;
                        saveGeneratedList(name,documents,emptyGame,revision);
                    }});
                }
                if(!missing)return continueExport();
                // Ask before the final Save action, even when a game filter is active.
                const dialog=$("companionDialog");
                $("companionTitle").textContent=t("companionQuestion",{game:missing.toUpperCase()});
                $("cancelCompanion").onclick=()=>dialog.close();
                dialog.querySelector("form").onsubmit=event=>{
                    event.preventDefault();
                    const include=event.submitter?.value==="yes";
                    dialog.close();
                    continueExport(include?missing:undefined);
                };
                dialog.showModal();
                dialog.querySelector('[value="no"]').focus();
            },"","",true);
        }

        // Save in the installation's own library first. A browser download
        // cannot choose this directory, so only offer extra copies on demand.
        function offerCopies(files,documents){
            const panel=$("generatedDownloads"),links=panel.querySelector(".actions");
            links.replaceChildren();
            for(const [game,name] of Object.entries(files))
                links.append(button(name,()=>download(name,documents[game])));
            panel.hidden=false;
        }

        // Explorer is a convenience after a successful commit. Its failure must
        // never turn an already saved list into a failed export or trigger a retry.
        async function openLibrary(){
            try{await request("open-favourites",{});}
            catch{notify(t("folderUnavailable"));}
        }

        async function saveGeneratedList(name,documents,emptyGame,revision){
            if(exporting)return;
            exporting=true;updateGenerator();
            try{
                let result;
                const ok=await fileAction(async()=>{
                    result=await request("favourite-export",{
                        action:"export-list",saveInLibrary:true,name,documents,emptyGame,revision
                    });
                    libraryVersion++;
                },"favouriteListExported");
                if(ok){
                    focusCreated(result.files,emptyGame?Object.keys(documents)[0]:undefined);
                    const copies={...documents};
                    if(emptyGame)copies[emptyGame]={_listName:Object.values(documents)[0]._listName};
                    offerCopies(result.files,copies);
                    await openLibrary();
                }
                await poll();
            }finally{exporting=false;renderFiles();updateGenerator();}
        }
        $("exportLegacyFavourites").onclick=async()=>{
            try{
                const data=await request("/favourite/export");
                download("favourites.json",data.legacy);
            }catch{notify(t("favError"));}
        };
        $("openFavouriteBackup").onclick=openLibrary;
        $("importFavourites").onclick=()=>$("favouritesFile").click();
        $("favouritesFile").onchange=async e=>{
            const file=e.target.files[0];
            e.target.value="";
            if(!file)return;
            if(file.size>32*1024*1024)return notify(t("tooLarge"));
            // A combined import can affect both games. Resolve new/custom areas with
            // the loaded catalogue and let the offline index cover unavailable sources.
            const {scope,snapshots,lists,favRev}=state();
            const name=file.name.toLowerCase(),sourceGame=/_((?:ats|ets2))\.json$/.exec(name)?.[1];
            const merge=/^favou?rites(?:_(?:ats|ets2))?\.json$/.test(name)||snapshots[sourceGame||scope].file===name;
            let result;
            const ok=await fileAction(async()=>{
                let document,parsed;
                try{
                    // Keep the UTF-8 BOM, if present, for the server's byte-for-byte backup.
                    document=new TextDecoder("utf-8",{ignoreBOM:true,fatal:true}).decode(await file.arrayBuffer());
                    parsed=JSON.parse(document.replace(/^\uFEFF/,""));
                }catch{throw {status:400};}
                if(parsed?.format==="local-radio-favourites-export-v2")parsed=parsed.full;
                if(!parsed||Array.isArray(parsed)||typeof parsed!=="object")throw {status:400};
                const hints=Object.create(null);
                if(!sourceGame)for(const [area,items] of Object.entries(parsed)){
                    if(area.startsWith("_"))continue;
                    for(const station of [items].flat()){
                        if(typeof station!=="string")continue;
                        const matches=["ats","ets2"].filter(g=>lists[g]?.byKey?.has(key(area,station)));
                        if(matches.length)(hints[area]??=Object.create(null))[station]=matches;
                    }
                }
                result=await request("favourite-files",{game:scope,action:merge?"import":"create",
                    name:merge?snapshots[scope].file:fileName(name,"favourites.json"),sourceName:file.name,
                    sourceGame,document,hints,revision:favRev});
            });
            if(ok)notify(t(result.legacy410||merge?"savedFav":"favouriteFileSaved"));
            await poll();
        };
        // Count actual favourites rather than areas. Deletion is a separate, confirmed
        // transaction and is unavailable if either inventory is incomplete.
        $("closeOptions").onclick=()=>$("libraryOptionsDialog").close();
        $("favouriteOptions").onclick=()=>{
            const {snapshots,lists,favRev}=state();
            const dialog=$("libraryOptionsDialog"),counts=$("favouriteCounts"),batches={};
            counts.replaceChildren();
            let orphaned=0,ready=true;
            const versions={};
            for(const g of ["ats","ets2"]){
                const list=lists[g],snapshot=snapshots[g];
                versions[g]=list;
                const valid=list?.loaded&&!list.failed&&list.rows.length&&!snapshot.invalidAreas?.length;
                if(!valid)ready=false;
                const changes=[];
                let total=0;
                for(const [area,values] of Object.entries(snapshot.favourites)){
                    if(area.startsWith("_")||area.toLowerCase()==="listname")continue;
                    const rows=[values].flat().filter(name=>typeof name==="string"&&name);
                    total+=rows.length;
                    if(!valid)continue;
                    const keep=rows.filter(name=>list.byKey.has(key(area,name)));
                    if(keep.length<rows.length){
                        orphaned+=rows.length-keep.length;
                        changes.push({area,names:keep});
                    }
                }
                if(changes.length)batches[g]={changes};
                const line=node("div");
                line.append(node("span",g.toUpperCase()+" · "+snapshot.file),node("strong",fmt(total)));
                counts.append(line);
            }
            const summary=ready?t("orphanSummary",{count:fmt(orphaned)}):t("orphanUnavailable");
            $("orphanSummary").textContent=summary;
            $("removeOrphans").disabled=!ready||!orphaned;
            $("removeOrphans").onclick=()=>{
                dialog.close();
                ask(t("removeOrphans"),summary+"\n"+t("orphanConfirm"),()=>{
                    if(favRev!==state().favRev||Object.keys(versions).some(g=>versions[g]!==state().lists[g]))return notify(t("mismatch"));
                    return fileAction(()=>request("favourites",{revision:favRev,games:batches}),"savedFav");
                },null,{scope:"favourites"});
            };
            dialog.showModal();$("closeOptions").focus();
        };
        details.ontoggle=updateGenerator;
        const categoryToggle=$("toggleGeneratorCategories"),formatPanel=$("generatorFormatPanel");
        categoryToggle.onclick=()=>{
            formatPanel.hidden=!formatPanel.hidden;
            categoryToggle.setAttribute("aria-expanded",!formatPanel.hidden);
            categoryToggle.dataset.label=formatPanel.hidden?"expandGeneratorCategories":"collapseGeneratorCategories";
            categoryToggle.textContent=t(categoryToggle.dataset.label);
            updateGenerator();
        };
        $("showAllGeneratorStations").onclick=()=>{showAll=!showAll;generatorPage=0;updateGenerator();};
        for(const id of ["generatorNameFilter","generatorLocationFilter","generatorFormatFilter","generatorSelectedOnly"])
            $(id).onchange=()=>{generatorPage=0;updateGenerator();};
        for(const button of $("generatorResults").querySelectorAll("[data-sort]"))button.onclick=()=>{
            const column=button.dataset.sort;sortDirection=column===sortBy?-sortDirection:1;sortBy=column;
            generatorPage=0;updateGenerator();
        };
        $("previousGeneratorPage").onclick=()=>{generatorPage--;updateGenerator();};
        $("nextGeneratorPage").onclick=()=>{generatorPage++;updateGenerator();};
        $("exportGeneratedFavourites").onclick=()=>{if(generated)exportNamed(generated);};
        return {render,renderFiles,poll,refreshAfterEdit};
    }

    root.LRFavourites={mount};
})(window);

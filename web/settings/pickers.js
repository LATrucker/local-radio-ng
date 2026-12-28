// Accessible dropdowns use the settings palette and keep their options aligned to the field.
(function (root) {
    "use strict";
    function disableSuggestions(input){
        input.autocomplete="off";
        input.spellcheck=false;
        input.setAttribute("autocorrect","off");
        input.setAttribute("autocapitalize","off");
    }
    function create(anchor, input, onSelect, messages) {
        const wrap=document.createElement("div"),panel=document.createElement("div"),list=document.createElement("div");
        const editable=anchor===input;
        let choices=[],visible=[],cursor=-1,rendered=0,browseAll=false;
        const multiple=!!messages.selected;
        wrap.className="picker";panel.className="picker-panel";list.className="picker-options";
        list.id=anchor.id+"-options";list.setAttribute("role","listbox");panel.hidden=true;
        if(multiple)list.setAttribute("aria-multiselectable","true");
        anchor.before(wrap);wrap.append(anchor,panel);
        if(!editable)panel.append(input);
        panel.append(list);
        input.setAttribute("role","combobox");input.setAttribute("aria-autocomplete","list");
        input.setAttribute("aria-controls",list.id);input.setAttribute("aria-expanded","false");
        if(!editable){anchor.setAttribute("aria-haspopup","listbox");anchor.setAttribute("aria-controls",list.id);}
        function paint() {
            const query=browseAll?"":LRPolicy.clean(input.value);
            visible=choices.filter(([,text])=>LRPolicy.clean(text).includes(query));
            cursor=-1;input.removeAttribute("aria-activedescendant");
            rendered=0;list.replaceChildren();more();
            if(!visible.length){const empty=document.createElement("p");empty.textContent=messages.empty();list.append(empty);}
        }
        function more() {
            // All choices are searchable, but only insert the next block as the list is scrolled.
            const options=visible.slice(rendered,rendered+120).map(([id,text],offset)=>{
                const index=rendered+offset;
                const option=document.createElement("div");
                option.id=list.id+"-"+index;option.setAttribute("role","option");option.textContent=text;
                if(multiple)option.setAttribute("aria-selected",messages.selected(id));
                option.onpointerdown=e=>e.preventDefault();option.onclick=()=>choose(index);
                return option;
            });
            list.append(...options);rendered+=options.length;
        }
        list.addEventListener("scroll",()=>{if(rendered<visible.length&&list.scrollHeight-list.clientHeight-list.scrollTop<80)more();});
        function show() {
            if(panel.hidden){
                if(!editable)input.value="";
                // Reopen a selected place with every choice available, while retaining its label.
                browseAll=editable&&choices.some(([,text])=>text===input.value);
                paint();list.scrollTop=0;
            }
            panel.hidden=false;input.setAttribute("aria-expanded","true");anchor.setAttribute("aria-expanded","true");
            if(!editable)input.focus();
        }
        function hide() {
            panel.hidden=true;input.setAttribute("aria-expanded","false");anchor.setAttribute("aria-expanded","false");
            input.removeAttribute("aria-activedescendant");
        }
        function choose(index) {
            const choice=visible[index];if(!choice)return;
            onSelect(...choice);
            if(multiple){cursor=index;focusOption();return;}
            hide();if(!editable)anchor.focus();
        }
        function focusOption(){
            while(cursor>=rendered&&rendered<visible.length)more();
            list.querySelector("[data-highlight]")?.removeAttribute("data-highlight");
            const option=list.children[cursor];if(!option)return;
            option.dataset.highlight="";
            input.setAttribute("aria-activedescendant",option.id);option.scrollIntoView({block:"nearest"});
        }
        input.addEventListener("input",()=>{show();browseAll=false;paint();list.scrollTop=0;});
        input.addEventListener("keydown",e=>{
            if(e.key==="Escape"&&!panel.hidden){e.preventDefault();hide();if(!editable)anchor.focus();}
            if(e.key==="Enter"&&!panel.hidden){e.preventDefault();choose(Math.max(0,cursor));}
            if(e.key!=="ArrowDown"&&e.key!=="ArrowUp")return;
            e.preventDefault();show();
            if(!visible.length)return;
            cursor=Math.max(0,Math.min(visible.length-1,cursor+(e.key==="ArrowDown"?1:-1)));
            focusOption();
        });
        if(editable)input.addEventListener("click",show);
        else anchor.onclick=()=>{if(panel.hidden)show();else hide();};
        anchor.setAttribute("aria-expanded","false");
        wrap.addEventListener("focusout",e=>{if(!wrap.contains(e.relatedTarget))hide();});
        document.addEventListener("pointerdown",e=>{if(!wrap.contains(e.target))hide();});
        return {
            setOptions(next){choices=next;if(!panel.hidden)paint();},
            toggle(){if(panel.hidden){input.focus();show();}else hide();}
        };
    }
    function select(element,messages) {
        const caption=element.closest(".overview-list,.favourite-choice")?.querySelector('[data-label="favouriteFile"]')||element.closest("label")?.querySelector("span");
        const anchor=document.createElement("button"),input=document.createElement("input"),label=document.createElement("span");
        anchor.type="button";anchor.id=element.id+"-trigger";anchor.className="picker-trigger";
        label.className="picker-trigger-label";anchor.append(label);
        input.type="search";disableSuggestions(input);
        element.after(anchor);element.hidden=true;
        const picker=create(anchor,input,id=>{
            if(element.multiple){const option=[...element.options].find(item=>item.value===id);option.selected=!option.selected;}
            else element.value=id;
            element.dispatchEvent(new Event("input",{bubbles:true}));
            element.dispatchEvent(new Event("change",{bubbles:true}));update();
        },element.multiple?{...messages,selected:id=>[...element.selectedOptions].some(option=>option.value===id)}:messages);
        function update(){
            const field=caption?.textContent||"";
            const selections=[...element.selectedOptions];
            const text=element.multiple?(selections.length===1?selections[0].textContent:messages.count(selections.length)):selections[0]?.textContent||field;
            // Only the visible label clips. Tooltip, screen readers and search retain the complete option.
            label.textContent=text;anchor.title=text;
            anchor.disabled=element.disabled;anchor.setAttribute("aria-label",field+": "+text);
            input.placeholder=messages.search();input.setAttribute("aria-label",messages.search()+" · "+field);
            picker.setOptions([...element.options].filter(o=>!o.disabled).map(o=>[o.value,o.textContent]));
        }
        new MutationObserver(update).observe(element,{childList:true,attributes:true,attributeFilter:["disabled"]});
        element.addEventListener("change",update);update();
        return update;
    }
    root.LRPicker={create,select,disableSuggestions};
})(window);

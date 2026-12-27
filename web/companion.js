(() => {
  'use strict';
  if(window.__filmsCompanion) return;
  window.__filmsCompanion=true;
  const dict={
    en:['Recommendations','Recommend this film','Send privately','Choose a recipient','Personal message (optional)','Send recommendation','Cancel','Sent','Inbox','Sent films','No recommendations yet','Mark as read','Film descriptions','Saved','Something went wrong. Please try again.','New recommendation','Open film'],
    sv:['Filmrekommendationer','Rekommendera filmen','Skicka privat','Välj mottagare','Personligt meddelande (valfritt)','Skicka rekommendation','Avbryt','Skickat','Inkorg','Skickade filmer','Inga rekommendationer ännu','Markera som läst','Filmbeskrivningar','Sparat','Något gick fel. Försök igen.','Ny filmrekommendation','Öppna film'],
    es:['Recomendaciones','Recomendar esta película','Enviar en privado','Elige un destinatario','Mensaje personal (opcional)','Enviar recomendación','Cancelar','Enviada','Recibidas','Enviadas','Aún no hay recomendaciones','Marcar como leída','Descripciones de películas','Guardado','No se pudo completar. Inténtalo de nuevo.','Nueva recomendación','Abrir película'],
    de:['Filmtipps','Diesen Film empfehlen','Privat senden','Empfänger wählen','Persönliche Nachricht (optional)','Empfehlung senden','Abbrechen','Gesendet','Posteingang','Gesendete Filme','Noch keine Empfehlungen','Als gelesen markieren','Filmbeschreibungen','Gespeichert','Ein Fehler ist aufgetreten. Bitte erneut versuchen.','Neue Empfehlung','Film öffnen']
  };
  const t=()=>dict[(document.documentElement.lang||navigator.language||'en').slice(0,2)]||dict.en;
  const el=(tag,cls,text)=>{const e=document.createElement(tag);if(cls)e.className=cls;if(text!==undefined)e.textContent=text;return e;};
  const api=()=>{const a=window.ApiClient;return a&&a.getCurrentUserId?.()&&(!a.isLoggedIn||a.isLoggedIn())?a:null;};
  const read=(obj,key)=>obj?.[key]??obj?.[key.charAt(0).toUpperCase()+key.slice(1)];
  const get=(a,path,params)=>a.getJSON(a.getUrl('FilmsCompanion/'+path,params||{}));
  const post=(a,path,data,method='POST')=>a.ajax({type:method,url:a.getUrl('FilmsCompanion/'+path),contentType:'application/json',data:JSON.stringify(data||{})});
  let user='',info=null,inbox=null,lastFetch=0,fetching=false,generation=0,dialog=null,sent=false,notified=false;
  function btn(label,action,style=''){const b=el('button','fc-btn '+style,label);b.type='button';b.addEventListener('click',action);return b;}
  function close(){if(dialog){dialog.close();dialog.remove();dialog=null;}}
  function open(title){close();dialog=el('dialog','fc-dialog');const heading=el('div','fc-dialog-heading');heading.append(el('h2','',title),btn('×',close,'fc-close'));dialog.append(heading);document.body.append(dialog);dialog.addEventListener('cancel',e=>{e.preventDefault();close();});dialog.showModal();return dialog;}
  function same(a,g){return g===generation&&a.getCurrentUserId()===user;}
  function movie(a,id){close();location.hash='#/details?id='+encodeURIComponent(id)+'&serverId='+encodeURIComponent(a.serverId());}
  function clear(){document.querySelectorAll('.fc-home,.fc-recommend').forEach(e=>e.remove());close();user='';info=null;inbox=null;lastFetch=0;fetching=false;notified=false;generation++;}
  async function load(force=false){
    const a=api();if(!a){if(user)clear();return;}
    if(user!==a.getCurrentUserId()){clear();user=a.getCurrentUserId();}
    if(fetching||(!force&&Date.now()-lastFetch<30000)){mount(a);return;}
    fetching=true;lastFetch=Date.now();const g=generation;
    try{
      const data=await get(a,'Me');if(!same(a,g))return;info=data;
      if(read(info,'recommendationsEnabled')){const value=await get(a,'Inbox');if(!same(a,g))return;inbox=value;}
      mount(a);
    }catch{if(same(a,g)){info=null;inbox=null;document.querySelectorAll('.fc-home,.fc-recommend').forEach(e=>e.remove());}}
    finally{if(same(a,g))fetching=false;}
  }
  function visible(selector){return Array.from(document.querySelectorAll(selector)).find(e=>e.getClientRects().length&&!e.closest('.hide,[aria-hidden="true"]'));}
  function mount(a){
    if(!info||a.getCurrentUserId()!==user)return;
    const hash=location.hash;
    if(/^#\/home(?:\.html)?(?:[?#].*)?$/.test(hash)){
      const root=visible('.homeSectionsContainer');if(!root)return;
      let section=root.querySelector(':scope > .fc-home');
      if(!section){section=el('section','fc-home');const hero=root.querySelector(':scope > .films-resume-hero');if(hero)hero.after(section);else root.prepend(section);}
      const unread=Number(read(inbox,'unread')||0);const signature=String(unread)+'|'+String(read(info,'language'));
      if(section.dataset.signature===signature)return;
      section.dataset.signature=signature;section.replaceChildren();
      if(read(info,'recommendationsEnabled')){
        const recommendation=btn(t()[0]+(unread?' ('+unread+')':''),()=>showInbox(a,false));
        section.append(recommendation);
        if(unread&&!notified){notified=true;const toast=el('span','fc-notice',t()[15]);section.append(toast);}
      }
      if(read(info,'localisationEnabled'))section.append(btn(t()[12],()=>language(a),'fc-secondary'));
    }
    if(/^#\/details\?/.test(hash)&&read(info,'recommendationsEnabled')){
      const id=new URLSearchParams(hash.split('?')[1]).get('id'); if(!id)return;
      const root=visible('#itemDetailPage .mainDetailButtons');if(!root||root.querySelector('.fc-recommend'))return;
      const key=user;const g=generation;
      // Visa knappen endast för filmer som kan rekommenderas.
      const checked=root.dataset.fcChecked?.split('|')||[];if(root.dataset.fcPending===id||(checked[0]===id&&checked[1]===user&&Date.now()-Number(checked[2])<30000))return;root.dataset.fcPending=id;root.dataset.fcChecked=id+'|'+user+'|'+Date.now();
      get(a,'Recipients',{itemId:id}).then(list=>{
        if(!same(a,g)||key!==user||!location.hash.includes(id)||!Array.isArray(list)||!list.length||!root.isConnected)return;
        const b=btn(t()[1],()=>compose(a,id,list),'fc-recommend');root.append(b);
      }).catch(()=>{}).finally(()=>{if(root.isConnected)delete root.dataset.fcPending;});
    }
  }
  function compose(a,itemId,recipients){
    const l=t(),d=open(l[2]);const g=generation;
    const form=el('form','fc-form');const select=el('select','fc-input');const initial=el('option','',l[3]);initial.value='';initial.selected=true;initial.disabled=true;select.append(initial);select.required=true;
    for(const recipient of recipients){const o=el('option','',read(recipient,'name'));o.value=read(recipient,'id');select.append(o);}
    const desc=el('label','',l[3]);desc.append(select);
    const message=el('textarea','fc-input');message.maxLength=2000;message.rows=5;message.placeholder=l[4];const note=el('label','',l[4]);note.append(message);
    const status=el('p','fc-status');const actions=el('div','fc-actions');const send=el('button','fc-btn',l[5]);send.type='submit';actions.append(btn(l[6],close,'fc-secondary'),send);form.append(desc,note,actions,status);d.append(form);
    form.addEventListener('submit',async e=>{e.preventDefault();if(!same(a,g)||!select.value)return;send.disabled=true;
      try{await post(a,'Recommendations',{recipientId:select.value,itemId,message:message.value});if(!same(a,g))return;form.replaceChildren(el('p','fc-status',l[7]),btn(l[6],close));}
      catch{status.textContent=l[14];send.disabled=false;}
    });
  }
  async function showInbox(a,outbound){
    const l=t(),d=open(l[0]);const g=generation;
    const tabs=el('div','fc-actions');tabs.append(btn(l[8],()=>showInbox(a,false),outbound?'fc-secondary':''),btn(l[9],()=>showInbox(a,true),outbound?'':'fc-secondary'));d.append(tabs);
    try{
      const result=await get(a,'Inbox',{sent:outbound});if(!same(a,g)||dialog!==d)return;
      const list=read(result,'items')||[];if(!list.length){d.append(el('p','fc-status',l[10]));return;}
      for(const entry of list){
        const article=el('article','fc-letter');article.append(el('h3','',read(entry,'film')),el('p','fc-person',outbound?read(entry,'recipient'):read(entry,'sender')));
        if(read(entry,'message'))article.append(el('p','fc-message',read(entry,'message')));
        const actions=el('div','fc-actions');actions.append(btn(l[16],()=>movie(a,read(entry,'itemId'))));
        if(!outbound&&!read(entry,'readAt')){let mark;mark=btn(l[11],async()=>{mark.disabled=true;try{await post(a,'Recommendations/'+read(entry,'id')+'/Read');if(same(a,g)){mark.remove();load(true);}}catch{mark.disabled=false;}},'fc-secondary');actions.append(mark);}
        article.append(actions);d.append(article);
      }
    }catch{if(dialog===d)d.append(el('p','fc-status',l[14]));}
  }
  function language(a){
    const l=t(),d=open(l[12]);const g=generation;const form=el('form','fc-form');const select=el('select','fc-input');
    for(const [code,label] of Object.entries({en:'English',es:'Español',de:'Deutsch',sv:'Svenska'})){const o=el('option','',label);o.value=code;o.selected=code===read(info,'language');select.append(o);}
    const status=el('p','fc-status');const save=el('button','fc-btn',l[13]);save.type='submit';form.append(select,save,status);d.append(form);
    form.addEventListener('submit',async e=>{e.preventDefault();save.disabled=true;try{await post(a,'Language',{language:select.value},'PUT');if(same(a,g)){status.textContent=l[13];load(true);}}catch{status.textContent=l[14];}finally{save.disabled=false;}});
  }
  const styles=el('style');styles.textContent=String.raw`
    .fc-home{display:flex;align-items:center;gap:.6rem;flex-wrap:wrap;margin:0 3.2% 1.6rem;min-height:2rem;color:#e8e4ef;font-family:Inter,sans-serif}
    .fc-btn{border:1px solid rgba(232,228,239,.15);background:#6b5a8c;color:#f2eef8;cursor:pointer;border-radius:3px;padding:.65rem .95rem;font:inherit;min-height:40px}
    .fc-btn.fc-secondary{background:transparent;color:#aaa4b5}.fc-btn:focus-visible{outline:2px solid #e8e4ef}
    .fc-notice{font-size:.85rem;color:#b9acca}.fc-recommend{margin:.5rem}
    .fc-dialog{box-sizing:border-box;width:min(92vw,580px);max-height:85dvh;overflow:auto;background:#0a0a0f;color:#e8e4ef;border:1px solid #2a2a36;border-radius:4px;padding:1.35rem;font-family:Inter,sans-serif}
    .fc-dialog::backdrop{background:rgba(5,5,7,.80);backdrop-filter:blur(5px)}
    .fc-dialog-heading{display:flex;align-items:center;justify-content:space-between;gap:1rem;margin-bottom:1.1rem}
    .fc-dialog h2,.fc-letter h3{margin:0;font:500 1.8rem 'Cormorant Garamond',Georgia,serif;color:#f2eef8}
    .fc-close{background:transparent;border:0;font-size:1.4rem;padding:.25rem .5rem}
    .fc-form{display:grid;gap:1rem}.fc-form label{display:grid;gap:.5rem}.fc-input{box-sizing:border-box;width:100%;padding:.7rem;background:#12121a;color:#e8e4ef;border:1px solid #2a2a36;border-radius:2px;font:inherit}
    .fc-actions{display:flex;flex-wrap:wrap;gap:.6rem;align-items:center}.fc-letter{padding:1.1rem 0;border-bottom:1px solid #2a2a36}
    .fc-person{color:#aaa4b5;margin:.3rem 0}.fc-message{white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.5}.fc-status{color:#b9acca}
    @media(max-width:700px){.fc-home{margin:0 .8rem 1.2rem}.fc-dialog{padding:1rem}}
  `;document.head.append(styles);
  addEventListener('hashchange',()=>{close();document.querySelectorAll('.fc-home,.fc-recommend').forEach(e=>e.remove());setTimeout(()=>load(),250);});
  addEventListener('focus',()=>load(true));document.addEventListener('visibilitychange',()=>{if(!document.hidden)load(true);});
  setInterval(()=>load(),1500);load();
})();
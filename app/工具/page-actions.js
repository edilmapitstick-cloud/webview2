(encoded => {
  const cmd = JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(encoded), c=>c.charCodeAt(0))));
  const visible = n => !!n && n.getClientRects().length && getComputedStyle(n).visibility === 'visible' && !n.closest('[hidden],[aria-hidden=true]');
  const text = n => (n?.innerText || n?.getAttribute('aria-label') || n?.title || '').trim();
  const items = (root,sel,max=250) => Array.from(root.querySelectorAll(sel)).filter(visible).slice(0,max);
  const fail = error => ({error});
  const dates = s => s.match(/(?:19|20)\d{2}[-./年]\s*\d{1,2}[-./月]\s*\d{1,2}日?/g)||[];
  function link(a){
    if(!a)return null;
    try{
      const u=new URL(a.href,document.baseURI);
      if(u.protocol!=='https:' || u.username || u.password)return null;
      for(const k of [...u.searchParams.keys()]){
        if(/token|password|passwd|auth|session|ticket|signature|secret|credential|^key$|^code$|^sig$|^sid$|api.?key|access.?key/i.test(k))u.searchParams.delete(k);
      }
      if(/token|session|auth|password|ticket|secret|signature/i.test(u.hash))u.hash='';
      return {text:text(a).slice(0,300),url:u.href};
    }catch{return null}
  }
  try{
    const nodes=cmd.selector?items(document,cmd.selector,501):[];
    const el=nodes[0];
    if(cmd.action==='wait'){
      const value=cmd.selector?nodes.map(text).join('\n'):text(document.body);
      const matched=(!cmd.selector||nodes.length>0) && (!cmd.contains||value.includes(cmd.contains)) &&
        (cmd.different===undefined || value!==cmd.different) && (!cmd.ready||document.readyState==='complete');
      return matched?{matched:true,count:nodes.length,sample:value.slice(0,500)}:false;
    }
    if(cmd.action==='read'){
      const root=cmd.selector?el:document.body;
      if(!root)return fail('not_found');
      const body=text(root),links=items(root,'a[href]',251).map(link).filter(Boolean);
      const entries=items(root,'li,article,[role="listitem"],[role="option"],dt,dd',201).map(n=>{
        const s=text(n);
        return {text:s.slice(0,1200),date:dates(s)[0]||null,link:link(n.querySelector('a[href]'))};
      });
      let budget=80000;
      const tables=items(root,'table',12);
      if(root.matches('table'))tables.unshift(root);
      const rows=tables.map(t=>Array.from(t.rows).filter(visible).slice(0,200).map(r=>Array.from(r.cells).slice(0,40).map(c=>{
        const val=text(c).slice(0,Math.min(1000,budget));budget-=val.length;return val;
      })));
      const matches=nodes.slice(0,500).map(n=>({text:text(n).slice(0,1000),link:link(n.closest('a[href]')||n.querySelector('a[href]'))}));
      return {title:document.title,text:body.slice(0,80000),links:links.slice(0,250),items:entries.slice(0,200),
        headings:items(root,'h1,h2,h3,h4',100).map(n=>text(n).slice(0,320)),dates:[...new Set(dates(body))].slice(0,200),
        tables:rows,matches,truncated:body.length>80000||nodes.length>500||links.length>250||entries.length>200||!budget||tables.length>=12||tables.some(t=>t.rows.length>200||Array.from(t.rows).some(r=>r.cells.length>40))};
    }
    if(!el)return fail('not_found');
    if(nodes.length!==1)return fail('ambiguous');
    if(el.disabled||el.readOnly||el.closest('[inert]'))return fail('disabled');
    if(cmd.action==='fill'||cmd.action==='clear'){
      const value=cmd.action==='clear'?'':cmd.text;
      if(!(el instanceof HTMLTextAreaElement||el instanceof HTMLInputElement&&['search','text','url'].includes(el.type)))return fail('unsupported_field');
      if(/password|one-time-code|cc-|username/i.test(el.autocomplete))return fail('private_field');
      if(el.maxLength>=0&&value.length>el.maxLength)return fail('too_long');
      el.focus({preventScroll:true});
      Object.getOwnPropertyDescriptor(el instanceof HTMLTextAreaElement?HTMLTextAreaElement.prototype:HTMLInputElement.prototype,'value').set.call(el,value);
      el.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:value?'insertReplacementText':'deleteContentBackward',data:value||null}));
      el.dispatchEvent(new Event('change',{bubbles:true}));
      return el.value===value?{updated:true}:fail('value_changed');
    }
    if(cmd.action==='select'){
      if(!(el instanceof HTMLSelectElement))return fail('unsupported_field');
      const opt=Array.from(el.options).find(o=>o.value===cmd.text&&!o.disabled);
      if(!opt)return fail('option_not_found');
      el.value=opt.value;
      for(const type of ['input','change'])el.dispatchEvent(new Event(type,{bubbles:true}));
      return {selected:el.value};
    }
    if(cmd.action==='submit'){
      const form=el instanceof HTMLFormElement?el:el.form;
      if(!form||form.method.toLowerCase()!=='get'||new URL(form.action).origin!==location.origin||
         form.querySelector('input[type=password],input[type=file]')||!form.checkValidity())return fail('unsupported_form');
      HTMLFormElement.prototype.requestSubmit.call(form);return {requested:true};
    }
    return fail('unknown_action');
  }catch(e){return fail(e.name==='SyntaxError'?'invalid_selector':'page_operation_failed')}
})

'use strict';

// Общая форма: собираем поля в объект и передаём его обработчику.
function input(label,name,value='',type='text',attrs='',cl='full'){
 return `<label class="${cl}">${label}<input required type="${type}" name="${name}" value="${esc(value)}" ${attrs}></label>`;
}
const select=(label,name,opts,value)=>`<label class="full">${label}<select name="${name}" required>${options(opts,value)}</select></label>`;
const numField=(t,n,id)=>input(t,n,id,'number','min="1" step="1"');
function modal(title,fields,submit,handler){
 dialog.className='';
 dialog.innerHTML=`<div class="between"><h2>${title}</h2>${btn('close','×','close')}</div>
 <form><div class="fields">${fields}</div><div class="error" role="alert"></div>
 <footer class="inline end">${btn('close','Отмена','')}<button class="primary">${submit}</button></footer></form>`;
 dialog.showModal();
 const form=$('dialog form');
 form.onsubmit=async e=>{
  e.preventDefault();
  const submitter=form.querySelector('button.primary');
  submitter.disabled=true;
  const payload=Object.fromEntries(new FormData(form));
  for(const key of ['accountId','clientId','branchId','cardId','target','amount','limit'])
   if(key in payload)payload[key]=Number(payload[key]);
  try{
   const msg=await handler(payload);
   if(msg){dialog.close();notify(msg)}
   await load();
  }catch(err){$('dialog .error').textContent=err.message}
  finally{submitter.disabled=false}
 };
 return form;
}

async function action(a,r){
 if(a==='close')return dialog.close();
 if(a==='retry')return load();
 if(a==='client')return modal(r?'Изменить анкету':'Новый клиент',
  input('Фамилия и имя','name',r?.full_name,'text','minlength="3" maxlength="100"')+
  input('Телефон','phone',r?.phone||'+7','tel','pattern="[+]7[0-9]{10}" maxlength="12"')+
  input('Дата рождения','born',r?.born,'date')+
  input('Паспорт · 10 цифр','document',r?.number,'text','pattern="[0-9]{10}" maxlength="10" inputmode="numeric"')+
  input('Дата выдачи','issued',r?.issued_on,'date'),'Сохранить',async p=>{
   const d=await api('clients'+(r?'/'+r.id:''),p,r?'PUT':'POST');
   return 'Анкета № '+d.id+' сохранена';
  });
 if(a==='delete')return modal('Удалить анкету?',`<p>${esc(r.full_name)} · № ${r.id}</p>`,'Удалить',async()=>{
   await api('clients/'+r.id,undefined,'DELETE');return 'Анкета удалена';
 });
 if(a==='state'){
  const card=section==='cards';
  return modal((card?'Карта':'Счёт')+' № '+r.id,
   select('Статус','status',card?{active:'Активна',blocked:'Заблокирована',closed:'Закрыта'}:states,r.status)+
   (card?input('Суточный лимит снятия, ₽','limit',r.daily_limit,'number','min="100" max="500000" step="0.01"'):'')+
   small('Закрытие необратимо. При закрытии счёта все его карты закрываются автоматически.'),'Сохранить',async p=>{
    await api(section+'/'+r.id,p,'PUT');return 'Изменения сохранены';
   });
 }
 if(a==='import')return modal('Загрузка клиентов',
  '<p>CSV в UTF-8, до 1 000 строк. Заголовок и порядок полей должны совпадать с образцом.</p><p><a download href="/clients.csv">Скачать образец с ошибками</a></p>'+
  input('Файл CSV','file','','file','accept=".csv"'),'Загрузить',async p=>{
   const d=await api('import',await p.file.text());
   dialog.innerHTML=`<div class="between"><h2>Загружено · ${d.accepted}</h2>${btn('close','×','close')}</div>
   <div class="error">${esc(d.errors.join('\n'))}</div>${btn('close','Готово','primary')}`;
  });
 const o=await api('options');
 if(a==='account')return modal('Открыть счёт',
  (r?`<p>${esc(r.full_name)}</p>`:'')+numField('Номер клиента','clientId',r?.id)+
  select('Отделение','branchId',Object.fromEntries(o.branches.map(b=>[b.id,b.name])))+
  '<label class="check full"><input type="checkbox" name="withCard" checked>Выпустить карту к счёту</label>',
  'Открыть',async p=>{
   const d=await api('accounts',{...p,withCard:!!p.withCard});return 'Открыт счёт № '+d.id;
  });
 if(a==='card'){
  const form=modal('Выпустить карту',select('Счёт','accountId',Object.fromEntries(o.accounts.map(a=>[a.id,'№ '+a.id+' · '+a.full_name])))+
   select('Держатель','clientId',{})+small('Суточный лимит по умолчанию — 50 000 ₽.'),'Выпустить',async p=>{
    const d=await api('cards',p);return 'Выпущена карта № '+d.id;
   });
  const sync=()=>form.elements.clientId.innerHTML=options(Object.fromEntries(o.holders.filter(h=>h.account_id===Number(form.elements.accountId.value)).map(h=>[h.client_id,h.full_name])));
  form.elements.accountId.onchange=sync;sync();
 }
}

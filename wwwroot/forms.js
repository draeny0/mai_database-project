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

// Операция из формы. Балансы и лимиты проверяет PostgreSQL.
function payment(data, account) {
  const accounts = {};
  for (const a of data.accounts)
    accounts[a.id] = '№ ' + a.id + ' · ' + a.full_name + ' · ' + rub(a.amount);

  const choices = {
    transfer: kinds.transfer, deposit: kinds.deposit,
    withdraw: kinds.withdraw, atm: kinds.atm
  };
  const fields =
    select('Вид операции', 'kind', choices) +
    select('Счёт клиента', 'accountId', accounts, account?.id) +
    select('Получатель', 'target', accounts) +
    select('Карта', 'cardId', {}) +
    input('Сумма, ₽','amount','','number','min="0.01" max="999999999999.99" step="0.01"') +
    input('Назначение','memo','','text','minlength="2" maxlength="150"');

  // Один идентификатор на открытое окно, включая повторную отправку.
  const token = crypto.randomUUID();
  const form = modal('Новая операция', fields, 'Провести', async values => {
    values.token = token;
    const result = await api('operations', values);
    return 'Проведена операция № ' + result.id;
  });

  function show(field, visible) {
    field.disabled = !visible;
    field.parentElement.style.display = visible ? 'flex' : 'none';
  }
  function updateFields() {
    const f = form.elements;
    const recipients = {...accounts};
    delete recipients[f.accountId.value];
    f.target.innerHTML = options(recipients, f.target.value);
    show(f.target, f.kind.value === 'transfer');

    const cards = {};
    for (const card of data.cards) {
      if (card.account_id === Number(f.accountId.value))
        cards[card.id] = 'Карта № ' + card.id;
    }
    f.cardId.innerHTML = options(cards) || '<option value="">Нет активной карты</option>';
    show(f.cardId, f.kind.value === 'atm');
  }
  form.elements.kind.onchange = updateFields;
  form.elements.accountId.onchange = updateFields;
  updateFields();
}

// Показываем фактические строки entries. Сумма приходит из того же SELECT.
async function showEntries(operation) {
  const lines = await api('operations/' + operation.id + '/entries');
  if (lines.length !== 2) throw Error('Проверьте число проводок');
  const data = lines.map(line => [
    '№ ' + line.account_id,
    line.delta < 0 ? 'Списание' : 'Зачисление',
    (line.delta > 0 ? '+' : '') + rub(line.delta)
  ]);
  dialog.className = '';
  dialog.innerHTML =
    '<div class="between"><h2>Проводки · № ' + operation.id + '</h2>' + btn('close','×','close') + '</div>' +
    '<p>' + esc(operation.memo) + '</p>' + small(when(operation.booked_at)) + '<br>' +
    table(['Счёт','Движение','Изменение'], data) +
    '<div class="between entry-total">Сумма проводок<strong>' + rub(lines[0].total) + '</strong></div>';
  dialog.showModal();
}

async function statement(r,n=1){
 const data=await api('accounts/'+r.id+'/statement?page='+n);
 dialog.className='wide';
 dialog.innerHTML=`<div class="between"><h2>Счёт № ${r.id} · ${esc(r.full_name)}</h2>${btn('close','×','close')}</div>
 <p>Остаток на момент загрузки списка · ${rub(r.amount)}</p><br>
 ${table(['№','Дата','Назначение','Изменение'],data.slice(0,10).map(x=>[x.operation_id,when(x.booked_at),esc(x.memo),rub(x.delta)]),'По счёту ещё не было операций')}
 ${pager(data.length>10,n)}`;
 dialog.querySelectorAll('[data-step]').forEach(b=>b.onclick=()=>statement(r,n+Number(b.dataset.step)).catch(e=>notify(e.message)));
 if(!dialog.open)dialog.showModal();
}
async function action(a,r){
 if(a==='close')return dialog.close();
 if(a==='retry')return load();
 if(a==='entries')return showEntries(r);
 if(a==='statement')return statement(r);
 if(a==='refresh'){await api('refresh',{});notify('Снимок обновлён');return load()}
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
 if(a==='reverse'){
  const token=crypto.randomUUID();
  return modal('Сторно операции № '+r.id,`<p>Обратная проводка на ${rub(r.amount)} со счёта № ${r.dst} на № ${r.src}.</p>`+
   input('Причина','memo','','text','minlength="2" maxlength="150"'),'Провести сторно',async p=>{
    const d=await api('operations/'+r.id+'/reverse',{...p,token});return 'Создано сторно № '+d.id;
   });
 }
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
 if(a==='pay')return payment(o,r);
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

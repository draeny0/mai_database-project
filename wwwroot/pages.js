'use strict';

// Одна таблица для главной страницы и полного журнала.
function operations(list, short=false) {
  const headers = ['Операция','Дата и время','Со счёта','На счёт','Сумма','Статус'];
  if (!short) headers.splice(4,0,'Назначение');

  const data = list.map((r,i) => {
    const type = {transfer:'operations', atm:'cards'}[r.kind] || r.kind;
    const number = btn('entries', '№ ' + r.id + ' · Проводки', 'link', i);
    let status = '<span class="tag active">Проведена</span>';
    if (r.reversed_by) status = 'Отменена · № ' + r.reversed_by;
    else if (r.original_id) status = 'Сторно № ' + r.original_id;
    else if (!short) status = btn('reverse','Сторнировать','link',i);

    const cells = [
      `<div class="type"><span class="icon ${r.kind}">${icon(type)}</span>
       <div>${kinds[r.kind]}${number}</div></div>`,
      when(r.booked_at),
      (r.kind==='deposit' ? 'Касса № ' : '№ ') + r.src,
      (['withdraw','atm'].includes(r.kind) ? 'Касса № ' : '№ ') + r.dst,
      '<div class="money">' + rub(r.amount) + '</div>',
      status
    ];
    if (!short) cells.splice(4,0,esc(r.memo) + (r.card_id ? small('Карта № '+r.card_id) : ''));
    return cells;
  });
  return table(headers,data);
}

// График и сводка используют уже рассчитанные в PostgreSQL суммы.
function chart(input){
 const data=[...input].reverse(),max=Math.max(5000,Math.ceil(Math.max(...data.map(x=>x.total))/5000)*5000);
 if(!data.length)return '<p class="empty">Нет переводов</p>';
 const pts=data.map((r,i)=>[48+i*495/Math.max(1,data.length-1),184-166*r.total/max]);
 const line=pts.map(p=>p.join(',')).join(' ');
 return `<svg class="linechart" viewBox="0 0 565 216" role="img" aria-label="Сумма переводов по дням в рублях">
 <defs><linearGradient id="tint" x1="0" x2="0" y1="0" y2="1"><stop stop-color="#5284f5" stop-opacity=".28"/><stop offset="1" stop-color="#5284f5" stop-opacity=".015"/></linearGradient></defs>
 ${[0,1,2,3,4].map(t=>`<path stroke="#e6ebf4" stroke-dasharray="4 4" d="M48 ${184-41.5*t}h495"/><text x="0" y="${188-41.5*t}">${num(max*t/4)}</text>`).join('')}
 <polygon points="48,184 ${line} 543,184" fill="url(#tint)"/>
 <polyline points="${line}" fill="none" stroke="#2864e6" stroke-width="3" stroke-linejoin="round"/>
 ${pts.map(([x,y],i)=>`<circle cx="${x}" cy="${y}" r="3.6" fill="white" stroke="#2864e6" stroke-width="2"><title>${when(data[i].day)} · ${rub(data[i].total)}</title></circle>${(i%2===0&&i!==pts.length-2)||i===pts.length-1?`<text x="${x}" y="208" text-anchor="middle">${when(data[i].day).slice(0,5)}</text>`:''}`).join('')}</svg>`;
}
function overview(d){
 const m=d.metrics;
 return header('Сводка по всем отделениям',primary('pay','Новая операция'))+
 `<div class="metrics">${[['funds','Средства клиентов',rub(m.funds),''],['clients','Клиенты',num(m.clients),'mint'],['accounts','Активные счета',num(m.accounts),'lilac'],['operations','Операции',num(m.operations),'gold']].map(([k,t,v,cl])=>`<section class="panel metric"><div><p>${t}</p><b>${v}</b></div><span class="icon ${cl}">${icon(k)}</span></section>`).join('')}</div>
 <div class="graphs"><section class="panel"><h2>Внутренние переводы</h2><p class="sub">Последние 14 дней с переводами · ₽</p><div class="graphbody">${chart(d.chart)}</div></section>
 <section class="panel"><h2>Средства по отделениям</h2><p class="sub">Доля в общем остатке</p>${d.branches.map(b=>`<div class="branch"><div class="between"><span>${esc(b.name)}</span><b>${num(b.total)} ₽</b></div><div class="bar"><div style="width:${m.funds?100*b.total/m.funds:0}%"></div></div></div>`).join('')}</section></div>
 <section class="panel"><div class="panel-title between"><h2>Последние операции</h2><a href="#operations">Все операции →</a></div>${operations(d.latest,true)}</section>`;
}
function collection(data){
 const c=section==='cards',ops=section==='operations',client=section==='clients';
 const [subtitle,action,extra,placeholder]={
 clients:['Анкеты и документы',btn('import','Импорт CSV','')+primary('client','Новый клиент'),'По имени','Имя, номер телефона или паспорт'],
 accounts:['Рублёвые счета физических лиц',primary('account','Открыть счёт'),'По остатку','Номер, владелец или отделение'],
 cards:['Выпуск, блокировка и лимиты',primary('card','Выпустить карту'),'По лимиту','Номер карты, счёт или держатель'],
 operations:['Журнал проводок и отмен',primary('pay','Новая операция'),'По сумме','Номер, счёт или назначение']
 }[section];
 let content;
 if(client)content=table(['Клиент','Телефон','Дата рождения','Паспорт','Счета',''],rows.map((r,i)=>[
  '<b>'+esc(r.full_name)+'</b>'+small('№ '+r.id),esc(r.phone),when(r.born),'•••• '+esc(r.number.slice(-6)),r.accounts,
  `<div class="inline">${btn('client','Изменить','link',i)}${btn('account','Открыть счёт','link',i)}${r.accounts?'':btn('delete','Удалить','danger',i)}</div>`]));
 else if(ops)content=operations(rows);
 else if(c)content=table(['Карта','Держатель','Счёт','Действует до','Лимит в день','Статус',''],rows.map((r,i)=>[
  '№ '+r.id,esc(r.full_name),'№ '+r.account_id,when(r.expires_on),rub(r.daily_limit),tag(r.status,true),r.status==='closed'?'':btn('state','Управление','link',i)]));
 else content=table(['Счёт','Владелец','Отделение','Остаток','Статус',''],rows.map((r,i)=>[
  '№ '+r.id+small(when(r.opened_at).slice(0,10)),esc(r.full_name),esc(r.branch),rub(r.amount),tag(r.status),
  `<div class="inline">${btn('statement','Выписка','link',i)}${r.status==='active'?btn('pay','Операция','link',i):''}${r.status!=='closed'?btn('state','Статус','link',i):''}</div>`]));
 return header(subtitle,action)+`<section class="panel"><form class="filters"><input type="search" aria-label="Поиск" placeholder="${placeholder}" name="q" value="${esc(q)}">
 ${client?'':`<select aria-label="Фильтр" name="filter">${options({'':ops?'Все виды':'Все статусы',...(ops?kinds:states)},filter)}</select>`}
 <select name="sort" aria-label="Сортировка">${options({'':'Сначала новые',first:'Сначала ранние',extra},sort)}</select>
 <button>Найти</button></form>${content}${pager(data.length>10)}</section>`;
}
function analytics(data){
 const keys=rows[0]?Object.keys(rows[0]):[];
 const format=(k,v)=>v===null?'—':k.includes('₽')?num(v,2):/^\d{4}-\d\d-\d\d/.test(v)?when(v):esc(v);
 return header('Операционные и аналитические запросы',report===7?btn('refresh','Обновить снимок','primary'):'')+
 `<section class="panel"><div class="report-head"><select aria-label="Отчёт" id="report">${options(Object.fromEntries(reports.map((r,i)=>[i+1,(i+1)+'. '+r])),report)}</select>
 ${report===7?small('Данные на момент последнего обновления. Изменение рассчитано к предыдущему календарному месяцу.'):''}</div>
 ${table(keys,rows.map(r=>keys.map(k=>format(k,r[k]))),report===9?'Расхождений нет. Остатки совпадают с журналом.':'Нет данных')}
 ${pager(data.length>10)}</section>`;
}

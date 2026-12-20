'use strict';
const $ = s=>document.querySelector(s), main=$('main'), dialog=$('dialog');
const pages={home:'Обзор',clients:'Клиенты',accounts:'Счета',cards:'Карты',operations:'Операции',reports:'Отчёты'};
const kinds={transfer:'Перевод',deposit:'Пополнение',withdraw:'Выдача в кассе',atm:'Снятие по карте',reversal:'Сторно'};
const states={active:'Активен',blocked:'Заблокирован',closed:'Закрыт'};
const reports=['Показатели отделений','Счета без движений','Выше среднего по отделению','Повторные переводы','Счета с заблокированными картами','История остатков','Приток средств по месяцам','Рейтинг отправителей','Сверка с журналом','Доля сторно'];
const paths={
 home:'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
 clients:'M16 21v-2a5 5 0 0 0-5-5H7a5 5 0 0 0-5 5v2 M13 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0 M17 4q6 3 0 6 M18 14q4 1 4 6',
 accounts:'M3 6l14-4v4 M5 6h14a2 2 0 0 1 2 2v12H5a2 2 0 0 1-2-2V6h2 M21 11h-5a2 2 0 0 0 0 5h5',
 cards:'M3 5h18v14H3z M3 10h18 M7 15h3',
 operations:'M3 7h17l-4-4 M21 17H4l4 4',
 reports:'M4 20V4 M4 20h17 M9 16v-4 M14 16V6 M19 16V9',
 plus:'M5 12h14 M12 5v14',deposit:'M19 5 5 19 M5 8v11h11',
 withdraw:'M5 19 19 5 M8 5h11v11',reversal:'M3 9h12a6 6 0 0 1 0 12h-2 M9 3 3 9l6 6',
 funds:'M8 21V3h6a5 5 0 0 1 0 10H4 M4 17h11'
};
const icon=k=>`<svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${paths[k]}"/></svg>`;
const esc=v=>String(v??'').replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;').replaceAll("'","&#39;");
const num=(v,d=0)=>Number(v).toLocaleString('ru-RU',{minimumFractionDigits:d,maximumFractionDigits:d});
const rub=v=>num(v,2)+' ₽';
const when=v=>v? v.slice(0,10).split('-').reverse().join('.')+(v.length>10?' · '+v.slice(11,16):''):'—';
const small=s=>`<small>${s}</small>`;
const options=(items,sel)=>Object.entries(items).map(([v,n])=>`<option value="${esc(v)}" ${String(sel)===v?'selected':''}>${esc(n)}</option>`).join('');
const btn=(a,t,cl='link',i='')=>`<button type="button" class="${cl}" data-action="${a}" data-index="${i}">${t}</button>`;
const tag=(s,card=false)=>`<span class="tag ${s}">${card?({active:'Активна',blocked:'Заблокирована',closed:'Закрыта'})[s]:states[s]}</span>`;
const primary=(a,t)=>btn(a,icon('plus')+t,'primary');

let timer;
function notify(message) {
  clearTimeout(timer);
  const toast = $('#toast');
  toast.textContent = message;
  toast.hidden = false;
  timer = setTimeout(() => toast.hidden = true, 4200);
}

// Вся связь со стороны браузера с C# проходит через одну функцию.
async function api(url, body, method) {
  const csv = typeof body === 'string';
  const response = await fetch('/api/' + url, {
    method: method || (body === undefined ? 'GET' : 'POST'),
    headers: {
      'X-Operator': '1',
      'Content-Type': csv ? 'text/plain' : 'application/json'
    },
    body: csv ? body : JSON.stringify(body)
  });
  const result = await response.json().catch(() => null);
  if (!response.ok)
    throw Error(result?.error || 'Проверьте заполнение полей. Код ' + response.status);
  return result;
}

function table(headers, data, empty='По этим условиям ничего не найдено') {
  if (!data.length) return '<p class="empty">' + empty + '</p>';
  const columns = headers.map(name => '<th>' + esc(name) + '</th>').join('');
  let body = '';
  for (const row of data) {
    const cells = row.map(value => '<td>' + value + '</td>').join('');
    body += '<tr>' + cells + '</tr>';
  }
  return '<div class="scroll"><table><thead><tr>' + columns +
    '</tr></thead><tbody>' + body + '</tbody></table></div>';
}
const pager=(more,n=page)=>`<div class="pager"><button data-step="-1" ${n===1?'disabled':''}>Назад</button>Страница ${n}<button data-step="1" ${more?'':'disabled'}>Далее</button></div>`;
function header(sub,action=''){
 return `<header><div><h1>${pages[section]}</h1><p>${sub}</p></div><div class="inline">${action}</div></header>`;
}

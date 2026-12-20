'use strict';

// Навигация, строки таблицы и параметры запроса к серверу.
let section, rows = [], page = 1, report = 1;
let q = '', filter = '', sort = '';
let version = 0;

async function load(reset=false) {
  const request = ++version;
  if (reset) {
    section = location.hash.slice(1);
    if (!Object.hasOwn(pages, section)) section = 'home';
    page = 1;
    q = filter = sort = '';
    window.scrollTo(0,0);
  }

  $('nav').innerHTML = Object.entries(pages).map(([key,name]) =>
    `<a href="#${key}" class="${key===section?'active':''}">${icon(key)}${name}</a>`
  ).join('');

  let path;
  if (section === 'home') path = 'overview';
  else if (section === 'reports') path = 'reports/' + report + '?page=' + page;
  else path = 'list/' + section + '?' + new URLSearchParams({q, filter, sort, page});

  try {
    const data = await api(path);
    if (request !== version) return; // Пользователь успел сменить раздел.
    if (section === 'home') {
      rows = data.latest;
      main.innerHTML = overview(data);
      return;
    }
    // Сервер возвращает до 11 строк. Одиннадцатая нужна для кнопки «Далее».
    rows = data.slice(0,10);
    if (!rows.length && page>1) {
      page--;
      return load();
    }
    main.innerHTML = section === 'reports' ? analytics(data) : collection(data);
  } catch (error) {
    main.innerHTML = '<p class="error">' + esc(error.message) + '</p>' + btn('retry','Обновить','primary');
  }
}

// Кнопки вызывают функции из forms.js. У кнопки в строке есть номер этой строки.
document.addEventListener('click', event => {
  const button = event.target.closest('[data-action]');
  if (!button) return;
  const index = button.dataset.index;
  const row = index === '' ? null : rows[Number(index)];
  action(button.dataset.action, row).catch(error => notify(error.message));
});

main.onclick = event => {
  const button = event.target.closest('[data-step]');
  if (button) {
    page += Number(button.dataset.step);
    load();
  }
};

main.onsubmit = event => {
  event.preventDefault();
  const fields = new FormData(event.target);
  q = fields.get('q');
  filter = fields.get('filter') || '';
  sort = fields.get('sort');
  page = 1;
  load();
};

main.onchange = event => {
  if (event.target.id === 'report') {
    report = Number(event.target.value);
    page = 1;
    load();
  } else if (event.target.tagName === 'SELECT') {
    event.target.form.requestSubmit();
  }
};

window.onhashchange = () => {
  dialog.close();
  load(true);
};
load(true);

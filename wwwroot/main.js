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

  try {
    const data = await api(path);
    if (request !== version) return; // Пользователь успел сменить раздел.
    if (section === 'home') {
      rows = data.latest;
      main.innerHTML = overview(data);
      return;
    }
  } catch (error) {
    main.innerHTML = esc(error.message);
  }
}
window.onhashchange = () => {
  dialog.close();
  load(true);
};
load(true);

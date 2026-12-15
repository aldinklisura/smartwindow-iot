// zajednički kod za sve stranice

// '24h' ili '12h', podešava se u Postavkama (u bazi je original, ovdje kopija da bude brže)
const TIME_FORMAT = localStorage.getItem('timeFormat') || '24h';
const LOGO_SRC = '/img/logo.png';     // promijeni ako logo nije png

const AKCIJE = { open: 'otvoren', close: 'zatvoren', lock: 'zaključan', unlock: 'otključan' };
const IZVORI = {
  app: 'putem aplikacije',
  schedule: 'prema rasporedu',
  rain: 'zbog kiše'
};

const DANI = [['Pon', 1], ['Uto', 2], ['Sri', 3], ['Čet', 4], ['Pet', 5], ['Sub', 6], ['Ned', 0]];

function el(tag, cls, text) {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text !== undefined) e.textContent = text;
  return e;
}

// poziva fn svakih ms milisekundi; staje dok je tab skriven, greške mreže se ignorišu
function svakih(ms, fn) {
  setInterval(() => { if (!document.hidden) Promise.resolve(fn()).catch(() => {}); }, ms);
}

// server šalje UTC bez "Z", pa je dodajem da se vrijeme ispravno pretvori u lokalno
function utc(ts) {
  return new Date(/Z|[+-]\d\d:\d\d$/.test(ts) ? ts : ts + 'Z');
}

function fmtDateTime(ts) {
  return utc(ts).toLocaleString('bs-BA', { hour12: TIME_FORMAT === '12h' });
}

function fmtTime(hhmm) {
  if (TIME_FORMAT === '24h') return hhmm;
  const [h, m] = hhmm.split(':').map(Number);
  return `${h % 12 || 12}:${String(m).padStart(2, '0')} ${h >= 12 ? 'PM' : 'AM'}`;
}

// greške sa servera dolaze kao JSON string (sa navodnicima i \u kodovima), pa ih ovdje raspakujem
async function greska(res) {
  const t = await res.text();
  try { const v = JSON.parse(t); return typeof v === 'string' ? v : t; } catch { return t; }
}

// izbornik vremena (24h ili AM/PM); get() uvijek vrati "HH:mm"
function izbornikVremena(h, m) {
  const p2 = n => String(n).padStart(2, '0');
  const box = el('span');
  const hs = el('select', 'tsel');
  const ms = el('select', 'tsel');
  let ap = null;

  if (TIME_FORMAT === '12h') {
    for (let i = 1; i <= 12; i++) hs.add(new Option(String(i), i));
    hs.value = h % 12 || 12;
    ap = el('select', 'tsel');
    ap.add(new Option('AM', 'AM'));
    ap.add(new Option('PM', 'PM'));
    ap.value = h >= 12 ? 'PM' : 'AM';
  } else {
    for (let i = 0; i < 24; i++) hs.add(new Option(p2(i), i));
    hs.value = h;
  }
  for (let i = 0; i < 60; i++) ms.add(new Option(p2(i), i));
  ms.value = m;

  box.append(hs, ' : ', ms);
  if (ap) box.append(' ', ap);
  box.get = () => {
    let hh = Number(hs.value);
    if (ap) hh = (hh % 12) + (ap.value === 'PM' ? 12 : 0);
    return p2(hh) + ':' + p2(ms.value);
  };
  return box;
}

// SVG crtež prozora; animira se samo kad se stanje promijeni
const PREV = {};   // prethodno stanje po prozoru

function prozorSvg(w) {
  const prev = PREV[w.id] || null;
  PREV[w.id] = { open: w.isOpen, locked: w.isLocked };

  const CLOSED = '18,16 102,16 102,84 18,84';
  const OPEN = '18,16 70,26 70,74 18,84';
  const to = w.isOpen ? OPEN : CLOSED;
  const promijenjeno = prev && prev.open !== w.isOpen;
  const from = promijenjeno ? (w.isOpen ? CLOSED : OPEN) : null;
  const hTo = w.isOpen ? 64 : 94;
  const hFrom = promijenjeno ? (w.isOpen ? 94 : 64) : null;

  const anim = (attr, a, b) => a == null ? '' :
    `<animate attributeName="${attr}" from="${a}" to="${b}" dur="0.5s" fill="freeze"/>`;

  const lockNovi = w.isLocked && prev && !prev.locked;
  const lock = w.isLocked
    ? '<g transform="translate(46,38)">' +
      (lockNovi ? '<animate attributeName="opacity" from="0" to="1" dur="0.4s" fill="freeze"/>' : '') +
      '<rect x="0" y="12" width="28" height="22" rx="4" fill="#dc2626"/>' +
      '<path d="M6 12 V8 a8 8 0 0 1 16 0 V12" fill="none" stroke="#dc2626" stroke-width="4"/></g>'
    : '';

  return '<svg viewBox="0 0 120 100" width="120" height="100">' +
    '<rect x="10" y="8" width="100" height="84" rx="4" fill="#e2e8f0" stroke="#64748b" stroke-width="4"/>' +
    '<rect x="18" y="16" width="84" height="68" fill="#e0f2fe"/>' +
    `<polygon points="${to}" fill="#bfdbfe" stroke="#64748b" stroke-width="2" stroke-linejoin="round">${anim('points', from, to)}</polygon>` +
    `<circle cx="${hTo}" cy="50" r="3" fill="#64748b">${anim('cx', hFrom, hTo)}</circle>` +
    lock + '</svg>';
}

// obavještenja (zvonce)
let lastNotifId = null;      // null = prvo učitavanje, stara obavještenja ne iskaču
let notifItems = [];
let notifDlg = null;

function napraviNotifDialog() {
  const d = document.createElement('dialog');
  d.id = 'notifDlg';

  const head = el('div', 'nhead');
  const t = el('div');
  t.append(el('h3', '', 'Obavještenja'));
  const sub = el('small', '', '');
  sub.id = 'notifSub';
  t.append(sub);
  const x = el('button', 'nclose', '×');
  x.setAttribute('aria-label', 'Zatvori');
  x.onclick = () => d.close();
  head.append(t, x);

  const list = el('div');
  list.id = 'notifList';

  const foot = el('div', 'nfoot');
  const perm = el('button', 'btn nperm', 'Uključi obavještenja preglednika');
  perm.id = 'notifPermBtn';
  perm.onclick = async () => {
    await Notification.requestPermission();
    perm.hidden = Notification.permission === 'granted';
  };
  const clear = el('button', 'btn linkish', 'Obriši sve');
  clear.id = 'notifClear';
  clear.onclick = obrisiObavjestenja;
  const grp = el('div', 'grp');
  grp.append(clear);
  foot.append(perm, grp);

  d.append(head, list, foot);
  // klik na pozadinu zatvara dijalog
  d.addEventListener('click', (e) => { if (e.target === d) d.close(); });
  // kad se lista zatvori (dugme ili Esc), sve se označi kao pročitano
  d.addEventListener('close', async () => {
    resetBrisanje();
    await fetch('/api/notifications/read', { method: 'POST' });
    ucitajObavjestenja();
  });
  document.body.appendChild(d);
  return d;
}

async function ucitajObavjestenja() {
  const res = await fetch('/api/notifications');
  if (!res.ok) return;
  const d = await res.json();
  notifItems = d.items;

  const badge = document.getElementById('badge');
  if (badge) { badge.textContent = d.unread; badge.hidden = d.unread === 0; }

  const maxId = d.items.length ? d.items[0].id : 0;
  if (lastNotifId !== null && maxId > lastNotifId) {
    d.items.filter(n => n.id > lastNotifId && !n.isRead).forEach(skocnoObavjestenje);
  }
  lastNotifId = Math.max(lastNotifId ?? 0, maxId);

  if (notifDlg && notifDlg.open) prikaziObavjestenja();
}

function skocnoObavjestenje(n) {
  if ('Notification' in window && Notification.permission === 'granted') {
    new Notification('Smart Window', { body: n.message });
  }
}

function prikaziObavjestenja() {
  const box = document.getElementById('notifList');
  box.innerHTML = '';
  const nep = notifItems.filter(n => !n.isRead).length;
  document.getElementById('notifSub').textContent =
    notifItems.length === 0 ? 'Nema novih obavještenja'
    : nep > 0 ? nep + (nep === 1 ? ' novo' : ' novih') + ' od ' + notifItems.length
    : 'Sva su pročitana';
  document.getElementById('notifClear').hidden = notifItems.length === 0;

  if (notifItems.length === 0) {
    const e = el('div', 'nempty');
    e.append(ikona('bell'), el('div', '', 'Sve je mirno. Obavještenja o vjetru, kiši i vrućini pojavit će se ovdje.'));
    box.appendChild(e);
    return;
  }
  for (const n of notifItems) {
    const row = el('div', n.isRead ? 'nitem' : 'nitem unread');
    const ico = el('div', 'nico ' + (n.type || ''));
    ico.innerHTML = '<svg viewBox="0 0 24 24">' + (IKONE[n.type] || IKONE.bell) + '</svg>';
    const txt = el('div', 'ntext');
    txt.append(el('div', '', n.message), el('div', 'ntime', fmtDateTime(n.createdAt)));
    row.append(ico, txt);
    if (!n.isRead) row.append(el('span', 'ndot'));
    box.appendChild(row);
  }
}

function otvoriObavjestenja() {
  prikaziObavjestenja();
  document.getElementById('notifPermBtn').hidden =
    !('Notification' in window) || Notification.permission === 'granted';
  notifDlg.showModal();
}

// brisanje u dva klika: prvi traži potvrdu, drugi briše
let brisanjeTimer = null;
function resetBrisanje() {
  clearTimeout(brisanjeTimer);
  const b = document.getElementById('notifClear');
  if (b) { b.textContent = 'Obriši sve'; b.className = 'btn linkish'; }
}
async function obrisiObavjestenja() {
  const b = document.getElementById('notifClear');
  if (!b.classList.contains('confirm')) {
    b.textContent = 'Potvrdi brisanje';
    b.className = 'btn confirm';
    brisanjeTimer = setTimeout(resetBrisanje, 3500);
    return;
  }
  resetBrisanje();
  await fetch('/api/notifications', { method: 'DELETE' });
  await ucitajObavjestenja();
  prikaziObavjestenja();
}

// ikone (jednostavni SVG, boje preuzimaju od teksta)
const IKONE = {
  home: '<path d="M3 11.5 12 4l9 7.5"/><path d="M5.5 10v10h13V10"/><path d="M10 20v-5h4v5"/>',
  windows: '<rect x="4" y="3" width="16" height="18" rx="1.5"/><line x1="12" y1="3" x2="12" y2="21"/><line x1="4" y1="12" x2="20" y2="12"/>',
  chart: '<rect x="3" y="12" width="4" height="9" rx="1"/><rect x="10" y="4" width="4" height="17" rx="1"/><rect x="17" y="9" width="4" height="12" rx="1"/>',
  sliders: '<line x1="4" y1="6" x2="20" y2="6"/><line x1="4" y1="12" x2="20" y2="12"/><line x1="4" y1="18" x2="20" y2="18"/><circle cx="9" cy="6" r="2.2" fill="currentColor"/><circle cx="15" cy="12" r="2.2" fill="currentColor"/><circle cx="8" cy="18" r="2.2" fill="currentColor"/>',
  user: '<circle cx="12" cy="8" r="4"/><path d="M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7"/>',
  bell: '<path d="M6 17v-6a6 6 0 0 1 12 0v6l2 2H4z"/><path d="M10 21a2 2 0 0 0 4 0"/>',
  clock: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
  thermo: '<path d="M14 14.8V5a2 2 0 0 0-4 0v9.8a4 4 0 1 0 4 0z"/>',
  drop: '<path d="M12 3c3.5 4.5 6 7.2 6 10.3a6 6 0 0 1-12 0C6 10.2 8.5 7.5 12 3z"/>',
  wind: '<path d="M3 9h11a3 3 0 1 0-3-3"/><path d="M3 15h15a3 3 0 1 1-3 3"/><path d="M3 12h8"/>',
  rain: '<path d="M6 15a4 4 0 0 1 .5-7.9A5.5 5.5 0 0 1 17 8a3.5 3.5 0 0 1 0 7z"/><path d="M8 18l-1 2.5M12 18l-1 2.5M16 18l-1 2.5"/>',
  pin: '<path d="M12 21s7-6 7-11a7 7 0 0 0-14 0c0 5 7 11 7 11z"/><circle cx="12" cy="10" r="2.5"/>',
  heat: '<circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M2 12h2M20 12h2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/>',
  logout: '<path d="M9 4H5a1 1 0 0 0-1 1v14a1 1 0 0 0 1 1h4"/><path d="M16 8l4 4-4 4"/><path d="M20 12H9"/>'
};

function ikona(ime) {
  const s = el('span', 'ico');
  s.innerHTML = '<svg viewBox="0 0 24 24">' + IKONE[ime] + '</svg>';
  return s;
}

async function renderNav(active) {
  if (!document.querySelector('link[href="/shell.css"]')) {
    const l = document.createElement('link'); l.rel = 'stylesheet'; l.href = '/shell.css';
    document.head.appendChild(l);
  }
  const nav = document.getElementById('nav');
  nav.className = 'navbar';
  nav.innerHTML = '';

  const brand = el('div', 'brand');
  const logo = el('img', 'logoimg');
  logo.src = LOGO_SRC;
  logo.alt = 'Smart Window';
  // ako slika ne postoji, prikaži privremeni okvir
  logo.onerror = () => logo.replaceWith(el('div', 'logo', 'Logo'));
  brand.appendChild(logo);
  brand.appendChild(document.createTextNode('Smart Window'));
  nav.appendChild(brand);

  const links = el('nav', 'nav');
  const items = [
    ['home', '/dashboard', 'home', 'Početna'],
    ['manage', '/manage', 'windows', 'Upravljanje prozorima'],
    ['stats', '/stats', 'chart', 'Statistika'],
    ['settings', '/settings', 'sliders', 'Postavke']
  ];
  for (const [id, href, ico, naziv] of items) {
    const a = el('a', id === active ? 'active' : '');
    a.href = href;
    a.title = naziv;
    a.setAttribute('aria-label', naziv);
    a.appendChild(ikona(ico));
    links.appendChild(a);
  }

  // zvonce
  const bell = el('a');
  bell.href = '#';
  bell.title = 'Obavještenja';
  bell.setAttribute('aria-label', 'Obavještenja');
  bell.appendChild(ikona('bell'));
  const badge = el('span', 'badge', '0');
  badge.id = 'badge';
  badge.hidden = true;
  bell.appendChild(badge);
  bell.onclick = (e) => { e.preventDefault(); otvoriObavjestenja(); };
  links.appendChild(bell);

  // račun: ikona i mali meni sa emailom i odjavom
  const wrap = el('div', 'accwrap');
  const acc = el('a');
  acc.href = '#';
  acc.title = 'Račun';
  acc.setAttribute('aria-label', 'Račun');
  acc.appendChild(ikona('user'));
  const menu = el('div', 'accmenu');
  menu.hidden = true;
  const head = el('div', 'acchead');
  const avatar = el('div', 'avatar', '?');
  const wh = el('div', 'accwho');
  wh.append(el('b', '', 'Prijavljen/a kao'));
  const who = el('span', '', '');
  wh.append(who);
  head.append(avatar, wh);
  const body = el('div', 'accbody');
  const setl = el('a', 'accitem');
  setl.href = '/settings';
  setl.append(ikona('sliders'), document.createTextNode('Postavke'));
  const out = el('button', 'accitem out');
  out.append(ikona('logout'), document.createTextNode('Odjavi se'));
  out.onclick = async () => {
    await fetch('/api/logout', { method: 'POST' });
    location.href = '/login.html';
  };
  body.append(setl, el('div', 'accsep'), out);
  menu.append(head, body);
  acc.onclick = (e) => { e.preventDefault(); menu.hidden = !menu.hidden; };
  document.addEventListener('click', (e) => { if (!wrap.contains(e.target)) menu.hidden = true; });
  wrap.append(acc, menu);
  links.appendChild(wrap);
  nav.appendChild(links);

  const res = await fetch('/api/me');
  if (!res.ok) { location.href = '/login.html'; return; }
  const me = await res.json();
  who.textContent = me.email;
  avatar.textContent = (me.email || '?').charAt(0);
  acc.title = me.email;

  // ako je format u bazi drugačiji (npr. novi uređaj), zapamti ga i osvježi stranicu
  if (me.timeFormat && me.timeFormat !== TIME_FORMAT) {
    localStorage.setItem('timeFormat', me.timeFormat);
    location.reload();
    return;
  }

  notifDlg = napraviNotifDialog();
  ucitajObavjestenja().catch(() => {});
  svakih(5000, ucitajObavjestenja);
}
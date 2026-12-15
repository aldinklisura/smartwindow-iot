// izbornik vremena: omotači oko zajedničkog izbornika iz common.js
function napraviVrijeme(id, h, m) {
    const box = document.getElementById(id);
    box.innerHTML = '';
    const p = izbornikVremena(h, m);
    box._picker = p;
    box.appendChild(p);
  }
  function citajVrijeme(id) {
    return document.getElementById(id)._picker.get();
  }
  
  // prozori
  let lastWindowsJson = '';
  
  let prozoriCache = [];
const LOCK_SVG = '<rect x="5" y="11" width="14" height="9" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/>';
const UNLOCK_SVG = '<rect x="5" y="11" width="14" height="9" rx="2"/><path d="M8 11V8a4 4 0 0 1 7.5-2"/>';
const SUN_SVG = '<circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M2 12h2M20 12h2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/>';

async function zatvoriSve() {
  const otvoreni = prozoriCache.filter(w => w.isOpen);
  const greske = [];
  for (const w of otvoreni) {
    const res = await fetch(`/api/windows/${w.id}/command`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ action: 'close' })
    });
    if (!res.ok) greske.push(`${w.name}: ${await greska(res)}`);
  }
  if (greske.length) alert(greske.join('\n'));
  ucitajProzore();
  ucitajLog();
}

async function ucitajProzore() {
  const res = await fetch('/api/windows');
  if (!res.ok) return;
  const txt = await res.text();
  if (txt === lastWindowsJson) return;
  lastWindowsJson = txt;
  const list = JSON.parse(txt);
  prozoriCache = list;

  const otv = list.filter(w => w.isOpen).length;
  const zak = list.filter(w => w.isLocked).length;
  document.getElementById('summary').textContent =
    `Ukupno ${list.length} · otvoreno ${otv} · zaključano ${zak}`;
  document.getElementById('btnCloseAll').hidden = otv === 0;

  const box = document.getElementById('windows');
  box.innerHTML = '';
  box.dataset.n = Math.min(list.length, 5);

  if (list.length === 0) {
    const e = el('div', 'room');
    e.append('Još nemaš nijedan prozor. Dodaj ga na stranici ');
    const a = el('a', '', 'Upravljanje prozorima');
    a.href = '/manage';
    e.append(a, '.');
    box.appendChild(e);
    return;
  }

  for (const w of list) {
    const card = el('div', 'wcard');

    const stanje = w.isLocked ? 'locked' : (w.isOpen ? 'open' : 'closed');
    const pic = el('div', 'wpic ' + stanje);
    pic.innerHTML = prozorSvg(w);
    pic.appendChild(el('span', 'pill ' + stanje,
      { locked: 'Zaključan', open: 'Otvoren', closed: 'Zatvoren' }[stanje]));
    card.appendChild(pic);
    const body = el('div', 'wbody');

    const pb = el('button', 'schbtn');
    pb.title = 'Raspored';
    pb.setAttribute('aria-label', 'Raspored');
    pb.appendChild(ikona('clock'));
    pb.onclick = () => otvoriPostavke(w);
    pic.appendChild(pb);

    const foot = el('div', 'wfoot');
    const info = el('div');
    info.appendChild(el('div', 'name', w.name));
    info.appendChild(el('div', 'room', w.room));
    foot.appendChild(info);
    body.appendChild(foot);

    const dev = el('div', 'devline');
    dev.append(el('span', 'dot' + (w.online ? ' on' : '')), w.online ? 'Uređaj online' : 'Uređaj offline');
    body.appendChild(dev);

    if (w.online) {
      const sens = el('div', 'sensline');
      const chip = (ico, txt, cls) => {
        const s = el('span', 'sens' + (cls ? ' ' + cls : ''));
        if (ico === 'sun') {
          const i = el('span', 'ico');
          i.innerHTML = '<svg viewBox="0 0 24 24">' + SUN_SVG + '</svg>';
          s.appendChild(i);
        } else {
          s.appendChild(ikona(ico));
        }
        s.append(txt);
        sens.appendChild(s);
      };
      chip('thermo', w.temperature != null ? w.temperature.toFixed(1) + ' °C' : '–');
      chip('drop', w.humidity != null ? Math.round(w.humidity) + ' %' : '–');
      chip('rain', w.rainSensor == null ? '–' : (w.rainSensor ? 'mokro' : 'suho'), w.rainSensor ? 'wet' : '');
      if (w.light != null) chip('sun', w.light >= 50 ? 'svijetlo' : 'tamno');
      body.appendChild(sens);
    }

    const btns = el('div', 'wbtns');
    const toggle = el('button', 'btn act', w.isOpen ? 'Zatvori' : 'Otvori');
    toggle.onclick = () => komanda(w.id, w.isOpen ? 'close' : 'open');
    const lock = el('button', 'btn lockbtn' + (w.isLocked ? ' on' : ''));
    const li = el('span', 'ico');
    li.innerHTML = '<svg viewBox="0 0 24 24">' + (w.isLocked ? UNLOCK_SVG : LOCK_SVG) + '</svg>';
    lock.append(li, w.isLocked ? 'Otključaj' : 'Zaključaj');
    lock.onclick = () => komanda(w.id, w.isLocked ? 'unlock' : 'lock');
    btns.appendChild(toggle);
    btns.appendChild(lock);
    body.appendChild(btns);

    card.appendChild(body);
    box.appendChild(card);
  }
}

// vrijeme događaja: "prije 5 min" do 24 h, poslije toga datum
function relativno(ts) {
  const d = utc(ts);
  const s = (Date.now() - d.getTime()) / 1000;
  if (s < 45) return 'upravo sada';
  if (s < 3600) return `prije ${Math.round(s / 60)} min`;
  if (s < 86400) return `prije ${Math.round(s / 3600)} h`;
  return d.toLocaleDateString('bs-BA', { day: '2-digit', month: '2-digit', year: 'numeric' }) + ' ' +
         d.toLocaleTimeString('bs-BA', { hour: '2-digit', minute: '2-digit', hour12: TIME_FORMAT === '12h' });
}

const EV_ICON = {
  open: '<path d="M15 3h6v6M9 21H3v-6M21 3l-7 7M3 21l7-7"/>',
  close: '<path d="M4 14h6v6M20 10h-6V4M14 10l7-7M3 21l7-7"/>',
  lock: LOCK_SVG,
  unlock: UNLOCK_SVG
};

function prikaziLog() {
  const box = document.getElementById('log');
  box.innerHTML = '';
  if (logRows.length === 0) {
    const e = el('div', 'evcard evempty');
    e.append('Još nema događaja. Kad otvoriš ili zatvoriš prozor, vidjet ćeš ga ovdje.');
    box.appendChild(e);
    return;
  }

  const rows = logExpanded ? logRows : logRows.slice(0, LOG_PREVIEW);
  const card = el('div', 'evcard');
  const list = el('div', logExpanded ? 'evlist expanded' : 'evlist');

  for (const r of rows) {
    const row = el('div', 'evrow');

    const kind = r.action === 'close' && r.source === 'rain' ? 'rain' : r.action;
    const ico = el('span', 'evico ' + kind);
    ico.innerHTML = '<svg viewBox="0 0 24 24">' + (EV_ICON[r.action] || EV_ICON.close) + '</svg>';
    row.appendChild(ico);

    const mid = el('div', 'evmid');
    const title = el('div', 'evtitle', r.name + ' ');
    title.appendChild(el('span', '', r.room));
    mid.appendChild(title);
    const meta = el('div', 'evmeta');
    const akcija = AKCIJE[r.action] || r.action;
    meta.appendChild(el('span', '', akcija.charAt(0).toUpperCase() + akcija.slice(1)));
    meta.appendChild(el('span', 'evsrc' + (r.source === 'rain' ? ' rain' : ''), IZVORI[r.source] || r.source));
    mid.appendChild(meta);
    row.appendChild(mid);

    const t = el('span', 'evtime', relativno(r.timestamp));
    t.title = fmtDateTime(r.timestamp);
    row.appendChild(t);
    list.appendChild(row);
  }
  card.appendChild(list);

  if (logRows.length > LOG_PREVIEW) {
    const more = el('button', 'evmore', logExpanded ? 'Prikaži manje' : `Prikaži sve (${logRows.length})`);
    more.onclick = () => { logExpanded = !logExpanded; prikaziLog(); };
    card.appendChild(more);
  }
  box.appendChild(card);
}

async function ucitajVrijeme() {
  const a = document.getElementById('alert');
  const res = await fetch('/api/weather');
  if (!res.ok) {
    ['temp', 'hum', 'wind', 'rain'].forEach(id => document.getElementById(id).textContent = '--');
    ['gust', 'rainmm'].forEach(id => document.getElementById(id).textContent = '');
    a.hidden = true;
    return;
  }
  const w = await res.json();
  const num = v => Number(v).toFixed(v >= 10 ? 0 : 1);

  document.getElementById('temp').textContent = num(w.temperature_2m) + ' °C';
  document.getElementById('hum').textContent = Math.round(w.relative_humidity_2m) + ' %';
  document.getElementById('wind').textContent = num(w.wind_speed_10m) + ' km/h';
  document.getElementById('gust').textContent = 'udari do ' + num(w.wind_gusts_10m);
  document.getElementById('rain').textContent = w.precipitation > 0 ? 'Pada kiša' : 'Nema kiše';
  document.getElementById('rainmm').textContent = w.precipitation > 0 ? w.precipitation + ' mm' : '';

  if (w.advice === 'wind') {
    a.textContent = '💨 Jak vjetar (udari do ' + w.wind_gusts_10m + ' km/h) – preporučujemo da zatvoriš prozore.';
    a.hidden = false;
  } else {
    a.hidden = true;
  }
}

async function ucitajLokaciju() {
  const res = await fetch('/api/location');
  const loc = document.getElementById('loc');
  if (res.status !== 200) { loc.textContent = 'Nije postavljena'; return false; }
  const l = await res.json();
  loc.textContent = l.name;
  return true;
}
  
  async function komanda(id, action) {
    const res = await fetch(`/api/windows/${id}/command`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ action })
    });
    if (!res.ok) alert(await greska(res));
    ucitajProzore();
    ucitajLog();
  }
  
  // zadnji događaji
  let lastLogJson = '';
  let logRows = [];
  let logExpanded = false;
  const LOG_PREVIEW = 5;
  
  async function ucitajLog() {
    const res = await fetch('/api/log');
    if (!res.ok) return;
    const txt = await res.text();
    if (txt === lastLogJson) return;
    lastLogJson = txt;
    logRows = JSON.parse(txt);
    prikaziLog();
  }

  async function obrisiLog() {
    if (!confirm('Obrisati sve događaje za sve prozore? Ovo utiče i na statistiku aktivnosti prozora.')) return;
    const res = await fetch('/api/log', { method: 'DELETE' });
    if (!res.ok) { alert('Brisanje nije uspjelo.'); return; }
    ucitajLog();
  }
  
  
  function otvoriLokaciju() {
    document.getElementById('locRes').innerHTML = '';
    document.getElementById('locDlg').showModal();
  }
  
  async function trazi() {
    const q = document.getElementById('locQ').value;
    const box = document.getElementById('locRes');
    box.innerHTML = '';
    const res = await fetch('/api/geocode?q=' + encodeURIComponent(q));
    if (!res.ok) { box.appendChild(el('div', 'room', 'Pretraga nije uspjela.')); return; }
    const list = await res.json();
    if (list.length === 0) { box.appendChild(el('div', 'room', 'Nema rezultata.')); return; }
    for (const p of list) {
      const label = p.name;
      const item = el('div', 'locitem', label);
      item.onclick = () => sacuvajLokaciju(label, p.latitude, p.longitude);
      box.appendChild(item);
    }
  }
  
  async function sacuvajLokaciju(name, latitude, longitude) {
    const res = await fetch('/api/location', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ name, latitude, longitude })
    });
    if (!res.ok) { alert(await greska(res)); return; }
    document.getElementById('locDlg').close();
    ucitajLokaciju();
    ucitajVrijeme();
  }
  
  // raspored
  let schWindow = null;
  
  function otvoriPostavke(w) {
    schWindow = w;
    document.getElementById('schTitle').textContent = `Raspored – ${w.name} (${w.room})`;
    
    const days = document.getElementById('schDays');
    days.innerHTML = '';
    for (const [label, val] of DANI) {
      const l = document.createElement('label');
      const cb = document.createElement('input');
      cb.type = 'checkbox';
      cb.value = val;
      cb.checked = true;
      l.appendChild(cb);
      l.appendChild(document.createTextNode(label));
      days.appendChild(l);
    }
    napraviVrijeme('schOpen', 6, 0);
    napraviVrijeme('schClose', 8, 0);
    ucitajRasporede();
    document.getElementById('schDlg').showModal();
  }
  
  async function ucitajRasporede() {
    const box = document.getElementById('schList');
    box.innerHTML = '';
    const res = await fetch(`/api/windows/${schWindow.id}/schedules`);
    if (!res.ok) return;
    const list = await res.json();
    if (list.length === 0) { box.appendChild(el('div', 'room', 'Nema rasporeda.')); return; }
  
    for (const s of list) {
      const row = el('div', 'logrow');
      const dani = DANI.filter(([, v]) => s.daysMask & (1 << v)).map(([l]) => l).join(' ');
      row.appendChild(el('span', '', `${fmtTime(s.openAt)} – ${fmtTime(s.closeAt)} · ${dani}`));
  
      const b = el('span', 'fbtns');
      const t = el('button', s.enabled ? 'btn' : 'btn gray', s.enabled ? 'Uključen' : 'Isključen');
      t.onclick = async () => {
        await fetch(`/api/schedules/${s.id}/toggle`, { method: 'POST' });
        ucitajRasporede();
      };
      const d = el('button', 'btn gray', '🗑');
      d.onclick = async () => {
        await fetch(`/api/schedules/${s.id}`, { method: 'DELETE' });
        ucitajRasporede();
      };
      b.appendChild(t);
      b.appendChild(d);
      row.appendChild(b);
      box.appendChild(row);
    }
  }
  
  async function dodajRaspored() {
    const openAt = citajVrijeme('schOpen');
    const closeAt = citajVrijeme('schClose');
    let daysMask = 0;
    document.querySelectorAll('#schDays input:checked').forEach(cb => daysMask |= (1 << Number(cb.value)));
  
    const res = await fetch(`/api/windows/${schWindow.id}/schedules`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ openAt, closeAt, daysMask })
    });
    if (!res.ok) { alert(await greska(res)); return; }
    ucitajRasporede();
  }
  
// simulacija
// server pitam svake 3 s, a između toga sat računam u pregledniku
let simState = { enabled: true, active: false, speed: 1, now: 0, fetchedAt: 0, simRain: false, simWind: false };

async function dohvatiSim() {
  const res = await fetch('/api/sim');
  if (!res.ok) return;
  const s = await res.json();
  simState = {
    enabled: s.enabled, active: s.active, speed: s.speed, now: new Date(s.now).getTime(),
    fetchedAt: Date.now(), simRain: s.simRain, simWind: s.simWind
  };
  document.getElementById('simStat').hidden = !s.enabled;
  crtajSim();
}

function simVrijeme() {
  const s = simState;
  return new Date(s.now + (Date.now() - s.fetchedAt) * s.speed);
}

function crtajSim() {
  const s = simState;
  const box = document.getElementById('simClock');
  const flags = [s.simRain ? 'kiša' : null, s.simWind ? 'vjetar' : null].filter(Boolean).join(', ');
  const extra = flags ? ' · simulirano: ' + flags : '';

  if (s.active) {
    const d = simVrijeme();
    const dan = ['Ned', 'Pon', 'Uto', 'Sri', 'Čet', 'Pet', 'Sub'][d.getDay()];
    const t = d.toLocaleTimeString('bs-BA', { hour12: TIME_FORMAT === '12h' });
    box.textContent = `⏱ ${dan} ${t} (${s.speed}×)${extra}`;
  } else {
    box.textContent = 'Isključena' + extra;
  }

  // upozorenje dok je bilo šta od testnog režima uključeno
  const parts = [];
  if (s.active) parts.push(s.speed > 1 ? `ubrzan sat (${s.speed}×)` : 'sat postavljen ručno');
  if (s.simRain) parts.push('simulirana kiša');
  if (s.simWind) parts.push('simuliran jak vjetar');
  document.getElementById('simBar').hidden = parts.length === 0;
  document.getElementById('simBarText').textContent = '🧪 Testni režim je uključen: ' + parts.join(' · ');
}

async function otvoriSim() {
  await dohvatiSim();
  // po defaultu stvarni sat; ako simulacija radi, prikaži nju
  const d = simState.active ? simVrijeme() : new Date();
  napraviVrijeme('simStart', d.getHours(), d.getMinutes());
  document.getElementById('simSpeed').value = String(simState.active ? simState.speed : 1);
  document.getElementById('simRain').checked = simState.simRain;
  document.getElementById('simWind').checked = simState.simWind;
  document.getElementById('simDlg').showModal();
}

async function postaviVrijeme() {
  await fetch('/api/sim/weather', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      rain: document.getElementById('simRain').checked,
      wind: document.getElementById('simWind').checked
    })
  });
  dohvatiSim();
  ucitajVrijeme();
}

async function pokreniSim() {
  const res = await fetch('/api/sim/start', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      speed: Number(document.getElementById('simSpeed').value),
      startAt: citajVrijeme('simStart')
    })
  });
  if (!res.ok) { alert(await greska(res)); return; }
  document.getElementById('simDlg').close();
  dohvatiSim();
}

async function zaustaviSim() {
  await fetch('/api/sim/stop', { method: 'POST' });
  document.getElementById('simDlg').close();
  dohvatiSim();
}

// gasi cijeli testni režim: sat, simuliranu kišu i vjetar
async function iskljuciSim() {
  await fetch('/api/sim/stop', { method: 'POST' });
  await fetch('/api/sim/weather', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ rain: false, wind: false })
  });
  dohvatiSim();
  ucitajVrijeme();
}
  
  // javni link (Cloudflare Tunnel)
  IKONE.globe = '<circle cx="12" cy="12" r="9"/><path d="M3 12h18"/><path d="M12 3c3 3.2 3 14.8 0 18"/><path d="M12 3c-3 3.2-3 14.8 0 18"/>';
  let tunUrl = null;
  async function ucitajTunel() {
    const res = await fetch('/api/tunnel');
    if (!res.ok) return;
    const d = await res.json();
    tunUrl = d.url;
    const box = document.getElementById('tunUrl');
    const btn = document.getElementById('tunBtn');
    box.innerHTML = '';
    if (d.url) {
      const a = document.createElement('a');
      a.href = d.url; a.target = '_blank'; a.rel = 'noopener';
      a.textContent = d.url.replace('https://', '');
      box.appendChild(a);
      btn.hidden = false;
    } else {
      box.textContent = 'Nije aktivan (pokreni server preko start.bat)';
      btn.hidden = true;
    }
  }
  function kopirajLink() {
    if (!tunUrl) return;
    const gotovo = () => {
      const b = document.getElementById('tunBtn');
      b.textContent = 'Kopirano';
      setTimeout(() => { b.textContent = 'Kopiraj'; }, 1500);
    };
    if (navigator.clipboard && window.isSecureContext) {
      navigator.clipboard.writeText(tunUrl).then(gotovo);
    } else {                                    // http preko IP adrese nema clipboard API
      const t = document.createElement('textarea');
      t.value = tunUrl; document.body.appendChild(t); t.select();
      try { document.execCommand('copy'); gotovo(); } catch {}
      t.remove();
    }
  }

  // pokretanje
  document.querySelectorAll('[data-ico]').forEach(n => n.appendChild(ikona(n.dataset.ico)));
  svakih(30000, () => { if (!logExpanded) prikaziLog(); });   // osvježava "prije X min"
  renderNav('home');
  [ucitajProzore, ucitajLog, ucitajVrijeme, dohvatiSim, ucitajTunel].forEach(f => f().catch(() => {}));
  svakih(10000, ucitajTunel);
  ucitajLokaciju().then(ok => { if (!ok) otvoriLokaciju(); }).catch(() => {});
  
  svakih(2000, async () => { await ucitajProzore(); await ucitajLog(); });
  svakih(5000, ucitajVrijeme);
  svakih(3000, dohvatiSim);
  setInterval(crtajSim, 250);
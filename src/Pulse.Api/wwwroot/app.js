// Как самый короткий интервал проверки (10 с): реже — и падение видно на странице с опозданием до интервала + периода обновления
const REFRESH_MS = 10_000;
const REFRESH_TEXT = `каждые ${REFRESH_MS / 1000}&nbsp;секунд`;
const BAR_TICKS = 60;

const esc = s => String(s).replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
const pct = v => v == null ? "—" : v.toLocaleString("ru-RU", { maximumFractionDigits: 2 }) + " %";
const ms = v => v == null ? "—" : v.toLocaleString("ru-RU") + " мс";
const time = iso => new Date(iso).toLocaleTimeString("ru-RU", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
const stateText = { Up: "Работает", Down: "Не отвечает", Unknown: "Ещё не проверен" };
const dotClass = { Up: "", Down: "is-down", Unknown: "is-unknown" };

const $ = id => document.getElementById(id);

// Нет входа (cookie нет, истекла, пользователя удалили) — на страницу входа. Флаг глушит «нет связи», пока браузер уходит
let leaving = false;
async function api(path, options) {
  const response = await fetch(path, { cache: "no-store", ...options });
  if (response.status === 401) {
    leaving = true;
    location.replace("/login.html");
    throw new Error("Not signed in");
  }
  return response;
}

function overallHtml(total, up, down) {
  if (total === 0) return "";
  if (down > 0) return `<span class="dot is-down"></span>${down} из ${total} не ${down === 1 ? "отвечает" : "отвечают"}`;
  if (up === total) return `<span class="dot"></span>Все сервисы работают`;
  return `<span class="dot is-unknown"></span>Ждём первых проверок`;
}

const overallClass = (total, up, down) => "overall" + (down > 0 ? " down" : total > 0 && up === total ? " ok" : "");

function render(status) {
  const total = status.monitors.length;
  const up = status.monitors.filter(m => m.status === "Up").length;
  const down = status.monitors.filter(m => m.status === "Down").length;
  const updated = time(status.generatedAt);

  $("overall").className = overallClass(total, up, down);
  $("overall").innerHTML = overallHtml(total, up, down);
  $("summary").innerHTML = total === 0
    ? `Мониторов пока нет. Добавьте первый через <code>POST /api/monitors</code> — он появится здесь после первой проверки.`
    : `<strong>${up} из ${total}</strong> сервисов отвечают. Обновлено в ${updated}, страница обновляется ${REFRESH_TEXT}.`;
  $("hero-stamp").textContent = `обновлено ${updated}`;

  if (total === 0) {
    $("rail-list").innerHTML = "";
    $("rows").innerHTML = `<p class="empty">Мониторов пока нет.</p>`;
    return;
  }

  $("rail-list").innerHTML = status.monitors.map(m =>
    `<li><a href="#m-${m.id}">${esc(m.name)}</a><span class="chip ${m.status === "Down" ? "down" : ""}">${m.uptime24h == null ? "—" : m.uptime24h.toLocaleString("ru-RU")}</span></li>`
  ).join("");

  $("rows").innerHTML = status.monitors.map(m => {
    // Меньше 60 проверок — пустые деления слева, чтобы новые всегда стояли у правого края
    const pad = `<span class="tick"></span>`.repeat(Math.max(0, BAR_TICKS - m.lastChecks.length));
    const ticks = m.lastChecks.map((c, i) =>
      `<span class="tick ${c.isUp ? "up" : "down"}" data-m="${m.id}" data-i="${i}"></span>`).join("");
    const first = m.lastChecks[0];
    // Время под левым краем — только у полной полоски: при неполной слева пустые деления, а не первая проверка
    const leftLabel = m.lastChecks.length >= BAR_TICKS ? time(first.checkedAt) : "";
    const downCount = m.lastChecks.filter(c => !c.isUp).length;
    const label = m.lastChecks.length
      ? `${m.lastChecks.length} последних проверок, из них ${downCount} неудачных`
      : "Проверок ещё не было";
    return `
      <div class="row" id="m-${m.id}">
        <div class="name">${esc(m.name)}
          <div class="state"><span class="dot ${dotClass[m.status]}"></span>${stateText[m.status]}</div>
        </div>
        <div class="bar-wrap">
          <div class="bar" role="img" aria-label="${label}">${pad}${ticks}</div>
          <div class="bar-scale"><span>${leftLabel}</span><span>${first ? "сейчас" : ""}</span></div>
        </div>
        <div class="num ${m.uptime24h == null ? "is-empty" : ""}"><small>24 ч</small>${pct(m.uptime24h)}</div>
        <div class="num ${m.uptime7d == null ? "is-empty" : ""}"><small>7 д</small>${pct(m.uptime7d)}</div>
        <div class="num ${m.avgResponseMs24h == null ? "is-empty" : ""}"><small>ответ</small>${ms(m.avgResponseMs24h)}</div>
      </div>`;
  }).join("");

  const tip = $("tip");
  $("rows").onmouseover = e => {
    const t = e.target.closest(".tick[data-m]");
    if (!t) { tip.hidden = true; return; }
    const c = status.monitors.find(m => m.id === Number(t.dataset.m)).lastChecks[t.dataset.i];
    tip.textContent = `${time(c.checkedAt)} · ${c.isUp ? "работает" : "не отвечает"} · ${c.statusCode ?? "нет ответа"} · ${c.responseTimeMs} мс`;
    const r = t.getBoundingClientRect();
    tip.style.left = Math.min(Math.max(r.left + r.width / 2, 110), innerWidth - 110) + "px";
    tip.style.top = r.top + "px";
    tip.hidden = false;
  };
  $("rows").onmouseleave = () => { tip.hidden = true; };
}

let lastStatus = null;

// Сбой связи не стирает страницу: последние данные остаются, сверху — когда они получены
function showOffline() {
  const notice = $("offline");
  notice.hidden = false;
  if (lastStatus) {
    notice.innerHTML = `<span class="dot is-down"></span>Нет связи с сервером. Показаны данные на ${time(lastStatus.generatedAt)}, пробуем снова ${REFRESH_TEXT}.`;
    return;
  }
  notice.innerHTML = `<span class="dot is-down"></span>Не удалось получить статус. Пробуем снова ${REFRESH_TEXT}.`;
  $("summary").textContent = "";
  $("rows").innerHTML = `<p class="empty">Статус пока недоступен.</p>`;
}

async function load() {
  try {
    const response = await api("/api/status");
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    lastStatus = await response.json();
    render(lastStatus);
    $("offline").hidden = true;
  } catch (e) {
    if (leaving) return;
    console.warn("Pulse: status not loaded", e);
    showOffline();
  }
}

async function loadMe() {
  try {
    const me = await (await api("/api/auth/me")).json();
    $("who-login").textContent = me.login;
    $("who-chip").hidden = !me.isOwner;
  } catch {
    // Сбой связи покажет load(); 401 уже увёл на вход
  }
}

$("logout").onclick = async () => {
  try {
    await fetch("/api/auth/logout", { method: "POST" });
  } finally {
    location.replace("/login.html");
  }
};

// Тема: явный выбор запоминаем, без выбора — как в системе. Сохранённую тему ставит скрипт в <head>
const root = document.documentElement;
const toggle = $("theme-toggle");
const systemDark = matchMedia("(prefers-color-scheme: dark)");
const isDark = () => root.dataset.theme ? root.dataset.theme === "dark" : systemDark.matches;
const syncToggle = () => { $("theme-chip").textContent = isDark() ? "тёмная" : "светлая"; };
toggle.onclick = () => {
  root.dataset.theme = isDark() ? "light" : "dark";
  try { localStorage.setItem("pulse-theme", root.dataset.theme); } catch {}
  syncToggle();
};
systemDark.addEventListener("change", syncToggle);
syncToggle();

loadMe();
load();
// Скрытая вкладка не ходит в API; браузер в фоне всё равно усыпляет таймеры, поэтому при возврате — сразу свежие данные
setInterval(() => { if (!document.hidden) load(); }, REFRESH_MS);
document.addEventListener("visibilitychange", () => { if (!document.hidden) load(); });

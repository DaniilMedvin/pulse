const REFRESH_MS = 30_000;
const BAR_TICKS = 60;

const esc = s => String(s).replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
const pct = v => v == null ? "—" : v.toLocaleString("ru-RU", { maximumFractionDigits: 2 }) + " %";
const ms = v => v == null ? "—" : v.toLocaleString("ru-RU") + " мс";
const time = iso => new Date(iso).toLocaleTimeString("ru-RU", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
const stateText = { Up: "Работает", Down: "Не отвечает", Unknown: "Ещё не проверен" };
const dotClass = { Up: "", Down: "is-down", Unknown: "is-unknown" };

const $ = id => document.getElementById(id);

function render(status) {
  const total = status.monitors.length;
  const down = status.monitors.filter(m => m.status === "Down").length;
  const updated = time(status.generatedAt);

  $("overall").innerHTML = down === 0
    ? `<span class="dot"></span>Все сервисы работают`
    : `<span class="dot is-down"></span>${down} из ${total} не ${down === 1 ? "отвечает" : "отвечают"}`;
  $("summary").innerHTML =
    `<strong>${total - down} из ${total}</strong> сервисов отвечают. Обновлено в ${updated}, страница обновляется каждые 30&nbsp;секунд.`;
  $("hero-stamp").textContent = `обновлено ${updated}`;

  $("rail-list").innerHTML = status.monitors.map(m =>
    `<li><a href="#m-${m.id}">${esc(m.name)}</a><sup class="${m.status === "Down" ? "is-down" : ""}">${m.uptime24h == null ? "—" : m.uptime24h.toLocaleString("ru-RU")}</sup></li>`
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

async function load() {
  const response = await fetch("/api/status", { cache: "no-store" });
  render(await response.json());
}

// Тема: явный выбор запоминаем, без выбора — как в системе. Сохранённую тему ставит скрипт в <head>
const root = document.documentElement;
const toggle = $("theme-toggle");
const systemDark = matchMedia("(prefers-color-scheme: dark)");
const isDark = () => root.dataset.theme ? root.dataset.theme === "dark" : systemDark.matches;
const syncToggle = () => { toggle.textContent = isDark() ? "Светлая тема" : "Тёмная тема"; };
toggle.onclick = () => {
  root.dataset.theme = isDark() ? "light" : "dark";
  try { localStorage.setItem("pulse-theme", root.dataset.theme); } catch {}
  syncToggle();
};
systemDark.addEventListener("change", syncToggle);
syncToggle();

load();
setInterval(load, REFRESH_MS);

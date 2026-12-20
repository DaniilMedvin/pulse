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

// Удаление подтверждается в самой строке: id монитора, у которого сейчас открыт вопрос «Удалить?»
let confirming = null;

const rowActions = m => confirming === m.id
  ? `<div class="confirm" role="group" aria-label="Подтверждение удаления">Удалить вместе с историей?
       <button class="btn danger" type="button" data-delete="${m.id}">Удалить</button>
       <button class="text-btn" type="button" data-cancel>Отмена</button></div>`
  : `<div class="row-actions">
       <button class="text-btn" type="button" data-edit="${m.id}">Изменить</button>
       <button class="text-btn danger" type="button" data-ask="${m.id}">Удалить</button></div>`;

function render(status) {
  const focusDelete = document.activeElement?.dataset?.delete != null;
  const total = status.monitors.length;
  const up = status.monitors.filter(m => m.status === "Up").length;
  const down = status.monitors.filter(m => m.status === "Down").length;
  const updated = time(status.generatedAt);

  $("overall").className = overallClass(total, up, down);
  $("overall").innerHTML = overallHtml(total, up, down);
  $("summary").innerHTML = total === 0
    ? `Мониторов пока нет. Нажмите «Добавить монитор» — он появится здесь после первой проверки.`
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
          ${rowActions(m)}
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

  // Перерисовка раз в 10 с пересоздаёт кнопки — вернуть фокус на подтверждение, если он там был
  if (focusDelete) document.querySelector(`[data-delete="${confirming}"]`)?.focus();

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

function toast(text) {
  const t = $("toast");
  t.textContent = text;
  t.hidden = false;
  clearTimeout(toast.timer);
  toast.timer = setTimeout(() => { t.hidden = true; }, 3000);
}

// Ключи ошибок — как в ValidationProblem от API (MonitorRequest.Validate)
const monitorFields = { name: "m-name", url: "m-url", intervalSeconds: "m-interval", expectedStatus: "m-status" };

function showFieldErrors(fields, errors) {
  for (const id of Object.values(fields)) {
    $(`${id}-err`).textContent = "";
    $(id).removeAttribute("aria-invalid");
  }
  let first = null;
  for (const [key, messages] of Object.entries(errors)) {
    const id = fields[key];
    if (!id) continue;
    $(`${id}-err`).textContent = messages.join(" ");
    $(id).setAttribute("aria-invalid", "true");
    first ??= $(id);
  }
  first?.focus();
}

function showDialogError(id, text) {
  $(id).hidden = !text;
  $(id).innerHTML = text ? `<span class="dot is-down"></span>` : "";
  if (text) $(id).append(text);
}

let editingId = null;

async function openMonitor(id) {
  editingId = id ?? null;
  let monitor = { name: "", url: "", intervalSeconds: 60, expectedStatus: 200 };
  if (id != null) {
    try {
      const response = await api(`/api/monitors/${id}`);
      if (response.status === 404) {
        toast("Монитор уже удалён");
        load();
        return;
      }
      monitor = await response.json();
    } catch (e) {
      if (!leaving) toast("Нет связи с сервером");
      return;
    }
  }
  $("monitor-title").textContent = id != null ? "Изменить монитор" : "Новый монитор";
  $("monitor-submit").textContent = id != null ? "Сохранить" : "Добавить";
  $("monitor-reset-note").hidden = id == null;
  $("m-name").value = monitor.name;
  $("m-url").value = monitor.url;
  $("m-interval").value = monitor.intervalSeconds;
  $("m-status").value = monitor.expectedStatus;
  showFieldErrors(monitorFields, {});
  showDialogError("monitor-error", "");
  $("monitor-dialog").showModal();
  $("m-name").focus();
}

// Целое из поля; иначе null — сервер получил бы NaN как null и ответил 400 без указания поля
const intOrNull = v => /^\s*-?\d+\s*$/.test(v) ? Number(v) : null;

$("monitor-form").onsubmit = async e => {
  e.preventDefault();
  const interval = intOrNull($("m-interval").value);
  const status = intOrNull($("m-status").value);
  const local = {};
  if (interval == null) local.intervalSeconds = ["Целое число секунд"];
  if (status == null) local.expectedStatus = ["Целое число, например 200"];
  if (Object.keys(local).length) {
    showFieldErrors(monitorFields, local);
    return;
  }

  $("monitor-submit").disabled = true;
  try {
    const response = await api(editingId == null ? "/api/monitors" : `/api/monitors/${editingId}`, {
      method: editingId == null ? "POST" : "PUT",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ name: $("m-name").value.trim(), url: $("m-url").value.trim(), intervalSeconds: interval, expectedStatus: status }),
    });
    if (response.status === 400) {
      showFieldErrors(monitorFields, (await response.json()).errors ?? {});
      return;
    }
    if (response.status === 404) {
      $("monitor-dialog").close();
      toast("Монитор уже удалён");
    } else if (!response.ok) {
      showDialogError("monitor-error", `Сервер ответил ${response.status}. Попробуйте ещё раз.`);
      return;
    } else {
      $("monitor-dialog").close();
      toast(editingId == null ? "Монитор добавлен — первая проверка на ближайшем тике" : "Монитор сохранён");
    }
    load();
  } catch {
    if (!leaving) showDialogError("monitor-error", "Нет связи с сервером. Изменения не сохранены.");
  } finally {
    $("monitor-submit").disabled = false;
  }
};

async function deleteMonitor(id) {
  try {
    const response = await api(`/api/monitors/${id}`, { method: "DELETE" });
    toast(response.ok || response.status === 404 ? "Монитор удалён" : `Не удалось удалить: ${response.status}`);
  } catch {
    if (!leaving) toast("Нет связи с сервером. Монитор не удалён.");
  }
  confirming = null;
  load();
}

$("add-monitor").onclick = () => openMonitor();

// Кнопки в строках перерисовываются, поэтому обработчик один — на документе
document.addEventListener("click", e => {
  const b = e.target.closest("button");
  if (!b) return;
  if (b.matches("[data-close]")) b.closest("dialog").close();
  else if (b.dataset.edit) openMonitor(Number(b.dataset.edit));
  else if (b.dataset.ask) {
    confirming = Number(b.dataset.ask);
    if (lastStatus) render(lastStatus);
    document.querySelector(`[data-delete="${confirming}"]`)?.focus();
  } else if (b.matches("[data-cancel]")) {
    confirming = null;
    if (lastStatus) render(lastStatus);
  } else if (b.dataset.delete) deleteMonitor(Number(b.dataset.delete));
});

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

const $ = id => document.getElementById(id);

const errors = {
  401: "Неверный логин или пароль.",
  429: "Слишком много попыток. Подождите минуту и попробуйте снова.",
};

function showError(text) {
  $("login-error").innerHTML = `<span class="dot is-down"></span>`;
  $("login-error").append(text);
  $("login-error").hidden = false;
}

$("login-form").onsubmit = async e => {
  e.preventDefault();
  $("submit").disabled = true;
  try {
    const response = await fetch("/api/auth/login", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ login: $("login").value, password: $("password").value }),
    });
    if (response.ok) {
      location.replace("/");
      return;
    }
    showError(errors[response.status] ?? `Сервер ответил ${response.status}. Попробуйте ещё раз.`);
    $("password").select();
  } catch {
    showError("Нет связи с сервером. Проверьте сеть и попробуйте ещё раз.");
  } finally {
    $("submit").disabled = false;
  }
};

// Уже вошёл (cookie жива) — сразу на страницу статуса, форма не нужна
fetch("/api/auth/me", { cache: "no-store" })
  .then(r => { if (r.ok) location.replace("/"); })
  .catch(() => {});

$("login").focus();

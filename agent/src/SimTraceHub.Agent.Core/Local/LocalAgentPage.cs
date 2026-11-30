namespace SimTraceHub.Agent.Core.Local;

/// <summary>The single page served by <see cref="LocalAgentServer"/>: sign in, then status and settings.</summary>
internal static class LocalAgentPage
{
    public const string Expired = """
<!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><title>SimTraceHub Agent</title>
<style>body{margin:0;min-height:100vh;display:grid;place-items:center;background:#070b10;color:#a1a1a6;font:15px system-ui,-apple-system,"Segoe UI",sans-serif;text-align:center}
b{color:#fff;display:block;font-size:18px;margin-bottom:6px}</style></head>
<body><div><b>Link expirado</b>Abra esta página pelo ícone do SimTraceHub Agent, perto do relógio do Windows (menu "Entrar…").</div></body></html>
""";

    public const string Html = """
<!doctype html>
<html lang="pt-BR">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>SimTraceHub Agent</title>
<style>
  :root { --accent: #22d3ee; --accent-2: #1e8bff; --ok: #20e39b; --ok-rgb: 32,227,155; --bad: #ff6b7a; --text: #e6edf3; --muted: #8b949e; }
  * { box-sizing: border-box; margin: 0; padding: 0; }
  body {
    min-height: 100vh; color: var(--text);
    font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
    background: radial-gradient(circle at 50% 0, rgba(34,211,238,.12) 0%, transparent 50%),
                radial-gradient(circle at 100% 100%, rgba(0,112,243,.08) 0%, transparent 40%) #080c14;
    display: flex; flex-direction: column; align-items: center; justify-content: center;
  }
  body.authorized {
    background: radial-gradient(circle at 50% 0, rgba(var(--ok-rgb),.12) 0%, transparent 50%),
                radial-gradient(circle at 100% 100%, rgba(0,112,243,.08) 0%, transparent 40%) #080c14;
  }
  .container { width: 100%; max-width: 420px; padding: 24px; }
  body.authorized .container { max-width: 460px; }
  .card {
    background: rgba(16,22,34,.85); border: 1px solid rgba(34,211,238,.25); border-radius: 12px; padding: 32px 28px;
    box-shadow: 0 8px 32px rgba(0,0,0,.5), 0 0 20px rgba(34,211,238,.1);
  }
  body.authorized .card { border-color: rgba(var(--ok-rgb),.25); box-shadow: 0 8px 32px rgba(0,0,0,.5), 0 0 20px rgba(var(--ok-rgb),.1); }
  .brand { text-align: center; margin-bottom: 24px; }
  .brand-badge { display: inline-block; margin-bottom: 8px; font-size: 11px; font-weight: 700; letter-spacing: 2px; text-transform: uppercase; color: var(--accent); }
  body.authorized .brand-badge { color: var(--ok); }
  .brand-title { font-size: clamp(19px, 5.6vw, 24px); white-space: nowrap; font-weight: 800; letter-spacing: 1px; color: #fff; text-shadow: 0 0 12px rgba(34,211,238,.4); }
  body.authorized .brand-title { text-shadow: 0 0 12px rgba(var(--ok-rgb),.4); }
  .sub { margin-top: 8px; color: var(--muted); font-size: 13px; }

  /* Sign in */
  .group { margin-bottom: 16px; }
  label.field { display: block; margin-bottom: 6px; font-size: 12px; font-weight: 600; letter-spacing: .5px; text-transform: uppercase; color: #c9d1d9; }
  .text-input {
    width: 100%; min-width: 0; padding: 7px 10px; border-radius: 6px; border: 1px solid rgba(255,255,255,.15);
    background: rgba(255,255,255,.06); color: #fff; font: inherit; font-size: 13px; outline: none;
  }
  .login .text-input { padding: 10px 12px; font-size: 14px; }
  .text-input:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
  body.authorized .text-input:focus-visible { outline-color: var(--ok); }
  /* Browser autofill keeps the dark field instead of its light background. */
  input:-webkit-autofill, input:-webkit-autofill:hover, input:-webkit-autofill:focus {
    -webkit-text-fill-color: #fff; caret-color: #fff; -webkit-box-shadow: 0 0 0 1000px #151b26 inset; transition: background-color 9999s;
  }
  .btn-primary {
    width: 100%; margin-top: 8px; padding: 12px; border: 0; border-radius: 6px; cursor: pointer; font: inherit; font-size: 13px; font-weight: 800;
    letter-spacing: 2px; text-transform: uppercase; color: #031018; background: linear-gradient(90deg, var(--accent), var(--accent-2));
    box-shadow: 0 0 20px rgba(34,211,238,.25);
  }
  .btn-primary:disabled { opacity: .6; cursor: wait; }

  /* Status */
  .alert-success { color: var(--ok); background: rgba(var(--ok-rgb),.15); border: 1px solid rgba(var(--ok-rgb),.4); border-radius: 8px; margin-bottom: 20px; padding: 12px 14px; font-size: 13px; line-height: 1.4; }
  .alert-error { color: var(--bad); background: rgba(255,51,68,.12); border: 1px solid rgba(255,51,68,.4); border-radius: 8px; margin-bottom: 20px; padding: 12px 14px; font-size: 13px; line-height: 1.4; }
  .status-indicator {
    display: flex; align-items: center; justify-content: center; gap: 10px; margin-bottom: 24px; padding: 12px; border-radius: 8px;
    font-size: 14px; font-weight: 700; letter-spacing: .5px; color: var(--ok); background: rgba(var(--ok-rgb),.1); border: 1px solid rgba(var(--ok-rgb),.3);
  }
  .status-indicator.bad { color: var(--bad); background: rgba(255,51,68,.1); border-color: rgba(255,51,68,.3); }
  .status-dot { width: 10px; height: 10px; border-radius: 50%; background: currentColor; box-shadow: 0 0 10px currentColor; animation: pulse 2s ease infinite; }
  @keyframes pulse { 0%, 100% { opacity: 1; transform: scale(1); } 50% { opacity: .5; transform: scale(.85); } }
  .info-list { list-style: none; margin-bottom: 24px; }
  .info-item { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 12px 0; font-size: 13px; border-bottom: 1px solid rgba(255,255,255,.08); }
  .info-item:last-child { border-bottom: none; }
  .info-label { color: var(--muted); font-weight: 500; }
  .info-value { color: #fff; font-weight: 600; text-align: right; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; max-width: 65%; }
  .info-value a { color: inherit; }
  .section-title { margin-bottom: 4px; font-size: 11px; font-weight: 700; letter-spacing: 2px; text-transform: uppercase; color: var(--ok); }
  .settings { margin-bottom: 0; }
  .settings .info-item { padding: 8px 0; }
  .toggle { display: flex; flex: 1; align-items: center; justify-content: space-between; cursor: pointer; }
  .toggle input { appearance: none; position: relative; width: 34px; height: 20px; border-radius: 10px; cursor: pointer; background: rgba(255,255,255,.15); transition: background .2s; }
  .toggle input::after { content: ""; position: absolute; top: 3px; left: 3px; width: 14px; height: 14px; border-radius: 50%; background: #fff; transition: transform .2s; }
  .toggle input:checked { background: var(--ok); }
  .toggle input:checked::after { transform: translateX(14px); }
  .toggle input:focus-visible, .btn-save:focus-visible { outline: 2px solid var(--ok); outline-offset: 1px; }
  .port-input { width: 96px; }
  .block { margin-top: 12px; padding: 14px 16px; border-radius: 10px; background: rgba(255,255,255,.025); border: 1px solid rgba(255,255,255,.09); }
  .block .info-item { padding: 8px 0; }
  .block-title { font-size: 14px; font-weight: 700; color: #fff; }
  .block > div > .info-item:only-child { padding: 0; border-bottom: none; }
  #pc-games { margin-top: 6px; }
  .block-body { margin-top: 10px; padding-top: 4px; border-top: 1px solid rgba(255,255,255,.08); }
  .block-body .info-item { border-bottom: none; }
  .field-row { display: block; margin-top: 8px; font-size: 13px; }
  .state { margin-top: 10px; font-size: 13px; line-height: 1.4; color: #c9d1d9; }
  .state:empty { display: none; }
  .state.bad { color: var(--bad); }
  .block-msg { margin-top: 8px; font-size: 12px; line-height: 1.4; color: var(--ok); }
  .block-msg:empty { display: none; }
  .block-msg.error { color: var(--bad); }
  .forward-row { display: flex; gap: 8px; margin-top: 8px; }
  .forward-row .text-input { flex: 1; }
  .btn-save { padding: 7px 16px; border-radius: 6px; cursor: pointer; font: inherit; font-size: 12px; font-weight: 700; color: var(--ok); background: rgba(var(--ok-rgb),.12); border: 1px solid rgba(var(--ok-rgb),.4); }
  .hint { margin-top: 6px; font-size: 12px; line-height: 1.4; color: var(--muted); }
  .hint:empty { display: none; }
  .btn-secondary {
    width: 100%; margin-top: 20px; padding: 12px; border-radius: 6px; cursor: pointer; font: inherit; font-size: 12px; font-weight: 700; letter-spacing: 1px; text-transform: uppercase;
    color: #c9d1d9; background: rgba(255,255,255,.06); border: 1px solid rgba(255,255,255,.15); transition: .2s;
  }
  .btn-secondary:hover { color: var(--bad); background: rgba(255,51,68,.15); border-color: rgba(255,51,68,.4); }
  .footer { margin-top: 20px; text-align: center; color: #484f58; font-size: 11px; }
  .hidden { display: none !important; }
</style>
</head>
<body>
  <div class="container">
  <main class="card" id="card">
    <div class="brand">
      <div class="brand-badge">Telemetria de sim racing</div>
      <h1 class="brand-title">SIMTRACEHUB AGENT</h1>
      <p class="sub" id="login-sub">Entre para autorizar o agent deste computador</p>
    </div>

    <section id="login" class="login hidden">
      <div id="login-error" class="alert-error hidden" role="alert"></div>
      <form id="login-form" autocomplete="on">
        <div class="group">
          <label class="field" for="email">E-mail</label>
          <input class="text-input" id="email" type="email" placeholder="piloto@exemplo.com" autocomplete="username" required>
        </div>
        <div class="group">
          <label class="field" for="password">Senha</label>
          <input class="text-input" id="password" type="password" placeholder="••••••••" autocomplete="current-password" required>
        </div>
        <button class="btn-primary" id="login-btn" type="submit">Autorizar agent</button>
      </form>
    </section>

    <section id="status" class="hidden">
      <div id="status-alert" class="alert-success hidden" role="status">Agent autorizado com sucesso!</div>
      <div id="pill" class="status-indicator"><span class="status-dot"></span><span id="pill-text"></span></div>
      <ul class="info-list">
        <li class="info-item"><span class="info-label">Status</span><span class="info-value" id="s-status"></span></li>
        <li class="info-item"><span class="info-label">Conta</span><span class="info-value" id="s-account"></span></li>
        <li class="info-item"><span class="info-label">Servidor</span><span class="info-value"><a id="s-server" target="_blank" rel="noopener noreferrer"></a></span></li>
        <li class="info-item"><span class="info-label">Versão do agent</span><span class="info-value" id="s-version"></span></li>
      </ul>

      <h2 class="section-title">Configurações</h2>

      <section class="block" data-block="pc">
        <h3 class="block-title">Jogos neste PC</h3>
        <p class="hint">Ligue os jogos que o agent deve gravar.</p>
        <div id="pc-games"></div>
        <p class="block-msg" role="status"></p>
      </section>

      <section class="block" data-block="console">
        <h3 class="block-title">Console (PS5 ou Xbox)</h3>
        <p class="hint">Vale para o F1 25 e o Gran Turismo 7. Deixe vazio se você só joga neste PC.</p>
        <form class="field-row" id="console-form">
          <label class="info-label" for="console-ip">IP do console</label>
          <div class="forward-row">
            <input class="text-input" id="console-ip" placeholder="192.168.0.20" autocomplete="off" spellcheck="false">
            <button class="btn-save" type="submit">Salvar</button>
          </div>
        </form>
        <p class="block-msg" role="status"></p>
      </section>

      <section class="block" data-block="f1-25">
        <div id="f1-game"></div>
        <div class="block-body" id="f1-body">
          <div class="info-item">
            <label class="info-label" for="f1-port">Porta UDP</label>
            <input class="text-input port-input" id="f1-port" inputmode="numeric" maxlength="5" autocomplete="off">
          </div>
          <form class="field-row" id="f1-forward-form">
            <label class="info-label" for="f1-forward">Repassar para outros programas (portas)</label>
            <div class="forward-row">
              <input class="text-input" id="f1-forward" placeholder="20778, 20779" autocomplete="off" spellcheck="false">
              <button class="btn-save" type="submit">Salvar</button>
            </div>
          </form>
          <p class="hint" id="pc-ip"></p>
          <p class="state" id="f1-status" role="status"></p>
        </div>
        <p class="block-msg" role="status"></p>
      </section>

      <section class="block" data-block="gt7">
        <div id="gt7-game"></div>
        <div class="block-body" id="gt7-body">
          <p class="hint">Só no PlayStation. Não é preciso ligar nada no jogo: a pista é reconhecida na primeira volta completa.</p>
          <p class="state" id="gt7-status" role="status"></p>
        </div>
        <p class="block-msg" role="status"></p>
      </section>

      <button class="btn-secondary" id="logout" type="button">Trocar conta / Sair</button>
    </section>
  </main>
  <div class="footer">SimTraceHub · Gateway local seguro</div>
  </div>

<script>
(() => {
  const token = new URLSearchParams(location.search).get("token") || "";
  const $ = (id) => document.getElementById(id);
  let state = null;
  let justSignedIn = false;

  async function call(method, path, body) {
    const res = await fetch(path, {
      method,
      headers: { "X-Agent-Token": token, ...(body ? { "Content-Type": "application/json" } : {}) },
      body: body ? JSON.stringify(body) : undefined,
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) throw new Error(data.error || "Não foi possível falar com o agent.");
    return data;
  }

  function show(err, el) { el.textContent = err || ""; el.classList.toggle("hidden", !err); }

  function render(s, full) {
    state = s;
    document.body.classList.toggle("authorized", s.paired);
    $("login").classList.toggle("hidden", s.paired);
    $("login-sub").classList.toggle("hidden", s.paired);
    $("status").classList.toggle("hidden", !s.paired);
    if (!s.paired) {
      if (full) { $("email").value = s.accountEmail || ""; }
      return;
    }
    $("status-alert").classList.toggle("hidden", !justSignedIn);
    const pill = $("pill");
    pill.className = "status-indicator" + (s.connected ? "" : " bad");
    $("pill-text").textContent = s.connected ? "Agent autorizado e conectado" : "Agent autorizado, sem conexão";
    $("s-status").textContent = s.connected ? "Autorizado" : "Sem conexão com a plataforma";
    $("s-account").textContent = s.accountEmail || "—";
    $("s-server").textContent = s.webBaseUrl.replace(/\/$/, "");
    $("s-server").href = s.webBaseUrl;
    $("s-version").textContent = "v" + s.version;
    const on = (code) => s.games.some((g) => g.code === code && g.enabled);
    const pc = s.pcAddresses || [];
    const hasConsole = !!s.f1ConsoleIp;
    $("pc-ip").textContent = hasConsole && pc.length ? "No jogo do console, use o IP deste PC: " + pc.join(" ou ") : "";
    $("f1-body").classList.toggle("hidden", !on("f1-25"));
    $("gt7-body").classList.toggle("hidden", !on("gt7"));
    $("f1-status").textContent = s.f1Error ? "Porta indisponível: " + s.f1Error : s.f1ConsoleStatus || "";
    $("f1-status").classList.toggle("bad", !!s.f1Error);
    $("gt7-status").textContent = hasConsole ? s.gt7Status || "" : "Informe o IP do console acima.";
    if (!full) return;

    const home = { "f1-25": $("f1-game"), gt7: $("gt7-game") };
    document.querySelectorAll("[data-game]").forEach((r) => r.remove());
    for (const g of s.games) {
      const row = document.createElement("div");
      row.className = "info-item";
      row.dataset.game = g.code;
      const label = document.createElement("label");
      label.className = "toggle";
      const name = document.createElement("span");
      name.className = home[g.code] ? "block-title" : "info-label";
      name.textContent = g.name;
      const input = document.createElement("input");
      input.type = "checkbox";
      input.checked = g.enabled;
      input.addEventListener("change", () => save(home[g.code] ? g.code : "pc", { games: { [g.code]: input.checked } }));
      label.append(name, input);
      row.append(label);
      (home[g.code] || $("pc-games")).append(row);
    }
    $("f1-port").value = s.f1UdpPort;
    $("f1-forward").value = s.f1ForwardPorts.join(", ");
    $("console-ip").value = s.f1ConsoleIp || "";
  }

  /** Message inside the block the user is editing. */
  function msg(block, text, failed) {
    document.querySelectorAll(".block-msg").forEach((m) => { m.textContent = ""; });
    const el = document.querySelector('[data-block="' + block + '"] .block-msg');
    if (!el) return;
    el.textContent = text;
    el.classList.toggle("error", !!failed);
  }

  /** On failure what was typed stays in the field, to be corrected. */
  async function save(block, update) {
    try { render(await call("POST", "/api/settings", update), true); msg(block, "Salvo", false); }
    catch (e) { msg(block, e.message, true); }
  }

  $("login-form").addEventListener("submit", async (e) => {
    e.preventDefault();
    const btn = $("login-btn");
    btn.disabled = true;
    btn.textContent = "Autorizando…";
    show("", $("login-error"));
    try {
      const s = await call("POST", "/api/login", {
        email: $("email").value, password: $("password").value, apiBaseUrl: null,
      });
      $("password").value = "";
      justSignedIn = true;
      render(s, true);
    } catch (err) {
      show(err.message, $("login-error"));
    } finally {
      btn.disabled = false;
      btn.textContent = "Autorizar agent";
    }
  });

  $("f1-port").addEventListener("change", () => save("f1-25", { f1UdpPort: Number($("f1-port").value) || 0 }));
  $("f1-forward-form").addEventListener("submit", (e) => {
    e.preventDefault();
    const text = $("f1-forward").value.trim();
    const ports = text ? text.split(/[\s,;]+/).filter(Boolean).map(Number) : [];
    if (ports.some((p) => !Number.isInteger(p))) { msg("f1-25", "Use números de porta separados por vírgula.", true); return; }
    save("f1-25", { f1ForwardPorts: ports });
  });
  $("console-form").addEventListener("submit", (e) => {
    e.preventDefault();
    save("console", { f1ConsoleIp: $("console-ip").value.trim() });
  });
  $("logout").addEventListener("click", async () => {
    if (!confirm("Desconectar este computador da sua conta? Lotes ainda não enviados ficam guardados.")) return;
    justSignedIn = false;
    msg("", "", false);
    render(await call("POST", "/api/logout"), true);
  });

  call("GET", "/api/state").then((s) => render(s, true)).catch((e) => {
    document.body.innerHTML = "<p style='color:#a1a1a6;text-align:center'>" + "Não foi possível falar com o agent. Abra esta página pelo ícone do SimTraceHub Agent." + "</p>";
  });
  setInterval(() => {
    if (!state || !state.paired) return;
    call("GET", "/api/state").then((s) => {
      const dropped = state.paired && !s.paired;
      render(s, false);
      if (dropped) {
        justSignedIn = false;
        show("Este computador foi desconectado pela plataforma. Entre novamente.", $("login-error"));
      }
    }).catch(() => {});
  }, 3000);
})();
</script>
</body>
</html>
""";
}

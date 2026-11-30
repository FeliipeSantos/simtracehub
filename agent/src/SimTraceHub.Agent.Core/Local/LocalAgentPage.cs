namespace SimTraceHub.Agent.Core.Local;

/// <summary>The single page served by <see cref="LocalAgentServer"/>: sign in, then status and settings.</summary>
internal static class LocalAgentPage
{
    public const string Expired = """
<!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><title>SimTraceHub Agent</title>
<style>body{margin:0;min-height:100vh;display:grid;place-items:center;background:#111112;color:#a1a1a6;font:15px system-ui,-apple-system,"Segoe UI",sans-serif;text-align:center}
b{color:#fff;display:block;font-size:18px;margin-bottom:6px}</style></head>
<body><div><b>Link expirado</b>Abra esta página pelo ícone do SimTraceHub Agent, perto do relógio do Windows (menu "Entrar…").</div></body></html>
""";

    public const string Html = """
<!doctype html>
<html lang="pt-BR">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="color-scheme" content="dark">
<title>SimTraceHub Agent</title>
<style>
  /* Same colours as the site (frontend/src/app/globals.css). */
  :root {
    --bg: #111112; --surface: #19191b; --field: #202022; --border: rgba(237,237,237,.08); --border-strong: rgba(237,237,237,.16);
    --text: #ededed; --muted: #a1a1a6; --faint: #8b8b91; --brand: #2dd4bf; --brand-rgb: 45,212,191; --danger: #ff7b7f; --warning: #f5a524; --purple: #a970ff;
  }
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html { background: var(--bg); }
  body {
    min-height: 100vh; color: var(--text); font: 14px/1.5 system-ui, -apple-system, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
    background:
      radial-gradient(ellipse 520px 170px at 50% 0, rgba(var(--brand-rgb),.16), transparent 100%),
      linear-gradient(rgba(237,237,237,.028) 1px, transparent 1px) 0 0 / 36px 36px,
      linear-gradient(90deg, rgba(237,237,237,.028) 1px, transparent 1px) 0 0 / 36px 36px,
      var(--bg);
  }
  .page { display: flex; flex-direction: column; width: 100%; max-width: 440px; min-height: 100vh; margin: 0 auto; padding: 18px 20px 16px; }
  header { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-bottom: 14px; }
  .logo { display: inline-flex; align-items: center; gap: 8px; color: #fff; font-size: 16px; font-weight: 600; letter-spacing: -.01em; text-decoration: none; }
  .logo svg { width: 26px; height: 26px; }
  .logo .hub { color: var(--muted); }
  .logo small { color: var(--faint); font-size: 12.5px; font-weight: 400; letter-spacing: 0; }
  .pill { display: inline-flex; align-items: center; gap: 7px; padding: 2px 11px; border-radius: 99px; font-size: 12.5px; color: var(--brand); background: rgba(var(--brand-rgb),.14); border: 1px solid rgba(var(--brand-rgb),.35); white-space: nowrap; }
  .pill::before { content: ""; width: 6px; height: 6px; border-radius: 50%; background: currentColor; }
  .pill.bad { color: var(--danger); background: rgba(229,72,77,.14); border-color: rgba(229,72,77,.4); }

  .card { padding: 16px; border-radius: 14px; background: rgba(25,25,27,.94); border: 1px solid var(--border); }
  .hero { position: relative; overflow: hidden; min-height: 122px; padding-bottom: 52px; }
  .hero h1 { font-size: 20px; font-weight: 700; line-height: 1.25; letter-spacing: -.02em; color: #fff; }
  .hero p { margin-top: 4px; font-size: 13px; color: var(--muted); }
  .hero svg { position: absolute; left: 16px; right: 16px; bottom: 8px; width: calc(100% - 32px); height: 36px; }
  .hero path { fill: none; stroke-width: 1.6; stroke-linejoin: round; vector-effect: non-scaling-stroke; }
  .hero .a { stroke: var(--brand); } .hero .b { stroke: var(--purple); opacity: .7; }
  .hero[data-tone="warn"] { border-color: rgba(245,165,36,.35); } .hero[data-tone="warn"] .a { stroke: var(--warning); }
  .hero[data-tone="bad"] { border-color: rgba(229,72,77,.4); } .hero[data-tone="bad"] .a { stroke: var(--danger); }
  .hero[data-tone="live"] { border-color: rgba(var(--brand-rgb),.4); }
  .hero[data-tone="live"] .a { stroke-dasharray: 60 8; animation: run 1.2s linear infinite; }
  @keyframes run { to { stroke-dashoffset: -68; } }

  .row { display: flex; align-items: baseline; justify-content: space-between; gap: 12px; margin: 16px 0 9px; }
  h2 { font-size: 13px; font-weight: 600; color: #fff; }
  .count { font: 12px ui-monospace, "SF Mono", Menlo, Consolas, monospace; color: var(--faint); }
  .games { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; list-style: none; }
  .game { display: flex; align-items: center; gap: 7px; height: 100%; min-height: 42px; padding: 8px; border-radius: 9px; cursor: pointer; background: rgba(25,25,27,.94); border: 1px solid var(--border-strong); transition: background .15s, border-color .15s; }
  .game:hover { border-color: rgba(237,237,237,.28); }
  .game:has(input:checked) { background: rgba(var(--brand-rgb),.07); border-color: rgba(var(--brand-rgb),.38); }
  .game:has(input:focus-visible) { outline: 2px solid var(--brand); outline-offset: 2px; }
  .game input { position: absolute; opacity: 0; width: 1px; height: 1px; }
  .box { display: grid; place-items: center; flex: none; width: 15px; height: 15px; border-radius: 4px; border: 1px solid var(--border-strong); background: var(--field); }
  .box svg { width: 11px; height: 11px; opacity: 0; }
  .game input:checked + .box { background: var(--brand); border-color: var(--brand); } .game input:checked + .box svg { opacity: 1; }
  .game b { flex: 1; min-width: 0; font-size: 13px; font-weight: 600; line-height: 1.25; color: var(--muted); }
  .game input:checked ~ b { color: #fff; }
  .game span:last-child { font-size: 11px; color: var(--faint); }

  .console { margin-top: 12px; padding: 12px 12px 13px; }
  label.field { display: block; font-size: 13px; color: var(--faint); } label.field b { font-weight: 600; color: #fff; }
  .field-row { display: flex; gap: 6px; margin-top: 4px; }
  input.text { flex: 1; min-width: 0; width: 100%; height: 36px; padding: 0 11px; border-radius: 9px; border: 1px solid var(--border-strong); background: var(--field); color: #fff; font: inherit; font-size: 13px; }
  input.text::placeholder { color: #78787e; }
  input.text:focus-visible, button:focus-visible, a:focus-visible, summary:focus-visible { outline: 2px solid var(--brand); outline-offset: 1px; }
  input:-webkit-autofill, input:-webkit-autofill:hover, input:-webkit-autofill:focus { -webkit-text-fill-color: #fff; caret-color: #fff; -webkit-box-shadow: 0 0 0 1000px #202022 inset; transition: background-color 9999s; }
  .btn { height: 36px; padding: 0 16px; border: 0; border-radius: 9px; cursor: pointer; font: inherit; font-size: 13px; font-weight: 600; color: #111; background: var(--text); }
  .btn:hover { background: #fff; } .btn:disabled { opacity: .6; cursor: wait; }
  .notice { margin-top: 8px; padding: 9px 11px; border-radius: 9px; font-size: 12px; line-height: 1.45; color: #f7c66b; background: rgba(245,165,36,.1); border: 1px solid rgba(245,165,36,.35); }
  .hint { margin-top: 7px; font-size: 12px; line-height: 1.45; color: var(--muted); } .hint:empty { display: none; }
  .hint.bad { color: var(--danger); }
  .msg { margin-top: 7px; font-size: 12px; line-height: 1.45; color: var(--brand); } .msg:empty { display: none; } .msg.error { color: var(--danger); }
  details { margin-top: 8px; } summary { display: inline; cursor: pointer; list-style: none; font-size: 12px; color: var(--faint); text-decoration: underline; text-underline-offset: 2px; }
  summary::-webkit-details-marker { display: none; } summary:hover { color: var(--text); } summary::after { content: " ›"; } details[open] summary::after { content: " ⌄"; }
  details .field { margin-top: 10px; } .short { max-width: 110px; }

  .login { margin: auto 0; } .login .card { padding: 22px 20px; }
  .login h1 { font-size: 20px; font-weight: 700; letter-spacing: -.02em; color: #fff; } .login p.sub { margin: 4px 0 16px; font-size: 13px; color: var(--muted); }
  .login .group { margin-bottom: 12px; } .login .field { margin-bottom: 4px; color: var(--text); } .login input.text { height: 40px; } .login .btn { width: 100%; height: 40px; margin-top: 4px; }
  .alert { margin-bottom: 14px; padding: 9px 12px; border-radius: 9px; font-size: 13px; line-height: 1.4; color: var(--danger); background: rgba(229,72,77,.12); border: 1px solid rgba(229,72,77,.4); }

  footer { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-top: auto; padding-top: 24px; font-size: 12px; color: var(--faint); }
  footer span { min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .link { padding: 4px 0; border: 0; background: none; cursor: pointer; font: inherit; color: var(--faint); text-decoration: underline; text-underline-offset: 2px; } .link:hover { color: var(--text); }
  .sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
  .hidden { display: none !important; }
  @media (max-width: 340px) { .games { grid-template-columns: 1fr; } .page { padding-inline: 14px; } }
  @media (prefers-reduced-motion: reduce) { *, *::before, *::after { animation: none !important; transition: none !important; } }
</style>
</head>
<body>
<div class="page">
  <header>
    <a class="logo" id="site" target="_blank" rel="noopener noreferrer">
      <svg viewBox="155 160 920 920" fill="none" stroke="#a1a1a6" stroke-width="62" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="160" y="165" width="910" height="910" rx="150" fill="#232325" stroke="rgba(237,237,237,.16)" stroke-width="10"/><path d="M300 772 L700 772 C740 772 760 755 768 725 L812 560 C818 540 832 530 855 530 L925 530 A50 50 0 0 0 925 430 L430 430 C375 430 345 470 345 510 C345 560 380 600 430 600 L535 600 C560 600 572 625 572 650 C572 680 555 700 530 700 L300 700 A36 36 0 0 0 300 772 Z"/><path d="M450 520 L715 520 L655 700"/></svg>
      <span>SimTrace<span class="hub">Hub</span> <small>Agent</small></span>
    </a>
    <span class="pill hidden" id="pill" role="status"></span>
  </header>

  <main id="login" class="login hidden">
    <div class="card">
      <h1>Entrar</h1>
      <p class="sub">Use a sua conta do SimTraceHub para autorizar este computador.</p>
      <div id="login-error" class="alert hidden" role="alert"></div>
      <form id="login-form" autocomplete="on">
        <div class="group"><label class="field" for="email">E-mail</label><input class="text" id="email" type="email" autocomplete="username" required></div>
        <div class="group"><label class="field" for="password">Senha</label><input class="text" id="password" type="password" autocomplete="current-password" required></div>
        <button class="btn" id="login-btn" type="submit">Autorizar agente</button>
      </form>
    </div>
  </main>

  <main id="status" class="hidden">
    <section class="card hero" id="hero">
      <h1 id="hero-title"></h1>
      <p id="hero-text" role="status"></p>
      <svg viewBox="0 0 300 36" preserveAspectRatio="none" aria-hidden="true"><path class="b" d="M0 33 L28 32 L46 21 L66 20 L82 31 L104 32 L128 18 L152 16 L170 28 L194 29 L212 21 L236 20 L256 32 L300 33"/><path class="a" d="M0 31 L28 29 L46 12 L66 10 L82 26 L104 28 L128 6 L152 4 L170 23 L194 25 L212 13 L236 11 L256 31 L300 31"/></svg>
    </section>

    <div class="row"><h2 id="games-title">Gravar</h2><span class="count" id="count"></span></div>
    <ul class="games" id="games" aria-labelledby="games-title"></ul>
    <p class="msg" id="msg-games" role="status"></p>
    <p class="notice hidden" id="f1-both" role="status"></p>

    <section class="card console">
      <form id="console-form">
        <label class="field" for="console-ip"><b>IP do console</b> · F1 e GT7</label>
        <div class="field-row"><input class="text" id="console-ip" placeholder="192.168.0.20" autocomplete="off" spellcheck="false"><button class="btn" type="submit">Salvar</button></div>
      </form>
      <p class="msg" id="msg-console" role="status"></p>
      <p class="hint" id="pc-ip"></p>
      <p class="hint" id="f1-status"></p>
      <p class="hint" id="gt7-status"></p>
      <details id="ports">
        <summary>Portas UDP do F1 (<span id="port-label">20777</span>)</summary>
        <form id="port-form">
          <label class="field" for="f1-port">Porta em que o F1 envia</label>
          <div class="field-row"><input class="text short" id="f1-port" inputmode="numeric" maxlength="5" autocomplete="off"></div>
          <label class="field" for="f1-forward">Repassar para outros programas</label>
          <div class="field-row"><input class="text" id="f1-forward" placeholder="20778, 20779" autocomplete="off" spellcheck="false"><button class="btn" type="submit">Salvar</button></div>
        </form>
        <p class="msg" id="msg-ports" role="status"></p>
      </details>
    </section>
  </main>

  <footer id="footer" class="hidden">
    <span id="account"></span>
    <button class="link" id="logout" type="button">Sair</button>
  </footer>
</div>

<script>
(() => {
  const token = new URLSearchParams(location.search).get("token") || "";
  const $ = (id) => document.getElementById(id);
  // Short name and where each game runs, as shown in the grid.
  const GAMES = { ams2: ["", "PC"], ac: ["", "PC"], acc: ["AC Competizione", "PC"], iracing: ["", "PC"], r3e: ["", "PC"], "f1-25": ["", "PC"], "f1-25-console": ["", "Console"], gt7: ["", "PS5"] };
  let state = null;
  let justSignedIn = false;

  async function call(method, path, body) {
    const res = await fetch(path, {
      method,
      headers: { "X-Agent-Token": token, ...(body ? { "Content-Type": "application/json" } : {}) },
      body: body ? JSON.stringify(body) : undefined,
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) throw new Error(data.error || "Não foi possível falar com o agente.");
    return data;
  }

  function show(err, el) { el.textContent = err || ""; el.classList.toggle("hidden", !err); }
  /** Only touches the page when the text changes, so screen readers do not repeat it. */
  function put(id, text) { const el = $(id); if (el.textContent !== text) el.textContent = text; }

  /** Headline, explanation and tone of the state of the agent. */
  function headline(s) {
    const on = s.games.filter((g) => g.enabled);
    const gt7 = s.gt7Status || "";
    const queue = (s.statusText.match(/\d+ lote\(s\) na fila/) || [""])[0];
    if (!s.connected) return ["Sem conexão", "Suas voltas ficam guardadas neste PC e sobem quando a conexão voltar.", "bad"];
    if (s.f1Error && on.some((g) => /^f1-25/.test(g.code))) return ["Porta do F1 ocupada", "Outro programa está usando a porta " + s.f1UdpPort + ". Feche-o ou troque a porta abaixo.", "bad"];
    if (on.length === 0) return ["Nenhum jogo ligado", "Marque abaixo os jogos que o agente deve gravar.", "warn"];
    if (s.currentGame) {
      const driving = /gravando/.test(s.statusText);
      const isGt7 = /Gran Turismo/.test(s.currentGame);
      if (isGt7 && /^Pista não reconhecida/.test(gt7)) return ["Pista não reconhecida", "Esta sessão não será enviada.", "warn"];
      if (isGt7 && /^Reconhecendo/.test(gt7)) return ["Reconhecendo a pista", "Complete uma volta. Os dados ficam guardados até lá.", "live"];
      if (driving) {
        const lap = (s.statusText.match(/volta (\d+)/) || [])[1];
        return ["Gravando", s.currentGame + (lap && lap !== "0" ? " · volta " + lap : "") + (queue ? " · " + queue : ""), "live"];
      }
      return ["Aguardando a pista", s.currentGame + " está aberto. Vá para a pista para começar a gravar.", ""];
    }
    if (queue) return ["Enviando suas voltas", queue.charAt(0).toUpperCase() + queue.slice(1) + ".", "live"];
    if (justSignedIn) return ["Agente autorizado", "Abra um jogo ligado e vá para a pista. As voltas sobem sozinhas.", ""];
    return ["Pronto para gravar", "Abra um jogo ligado e vá para a pista. As voltas sobem sozinhas.", ""];
  }

  function render(s, full) {
    state = s;
    $("login").classList.toggle("hidden", s.paired);
    $("status").classList.toggle("hidden", !s.paired);
    $("footer").classList.toggle("hidden", !s.paired);
    $("pill").classList.toggle("hidden", !s.paired);
    $("site").href = s.webBaseUrl;
    if (!s.paired) {
      if (full) $("email").value = s.accountEmail || "";
      return;
    }
    put("pill", s.connected ? "Online" : "Sem conexão");
    $("pill").classList.toggle("bad", !s.connected);
    const [title, text, tone] = headline(s);
    put("hero-title", title);
    put("hero-text", text);
    $("hero").dataset.tone = tone;
    put("account", (s.accountEmail ? s.accountEmail + " · " : "") + "v" + s.version);
    put("count", s.games.filter((g) => g.enabled).length + "/" + s.games.length + " ligados");

    const on = (code) => s.games.some((g) => g.code === code && g.enabled);
    const pc = s.pcAddresses || [];
    const hasConsole = !!s.f1ConsoleIp;
    put("pc-ip", hasConsole && on("f1-25-console") && pc.length ? "No F1 do console, use o IP deste PC: " + pc.join(" ou ") : "");
    const f1Both = on("f1-25") && on("f1-25-console");
    const f1NoIp = on("f1-25-console") && !hasConsole;
    put("f1-both", f1NoIp ? "F1 25 / 26 no console está ligado, mas falta o IP do console abaixo."
      : f1Both ? "F1 25 / 26 está ligado no PC e no console. Use um de cada vez: se os dois enviarem juntos, só o que começou primeiro é gravado." : "");
    $("f1-both").classList.toggle("hidden", !f1NoIp && !f1Both);
    put("f1-status", (on("f1-25") || on("f1-25-console")) && s.f1ConsoleStatus ? "F1: " + s.f1ConsoleStatus : "");
    put("gt7-status", hasConsole && on("gt7") && s.gt7Status ? "GT7: " + s.gt7Status : "");
    put("port-label", String(s.f1UdpPort));
    $("f1-status").classList.toggle("bad", /não reconhecido|mas o IP informado|ao mesmo tempo/.test(s.f1ConsoleStatus || ""));
    if (!full) return;

    const focused = document.activeElement && document.activeElement.dataset ? document.activeElement.dataset.code : undefined;
    $("games").replaceChildren(...s.games.map((g) => {
      const [short, where] = GAMES[g.code] || ["", ""];
      const item = document.createElement("li");
      const label = document.createElement("label");
      label.className = "game";
      const input = document.createElement("input");
      input.type = "checkbox";
      input.checked = g.enabled;
      input.dataset.code = g.code;
      input.addEventListener("change", async () => { if (!(await save("games", { games: { [g.code]: input.checked } }, ""))) input.checked = !input.checked; });
      const box = document.createElement("span");
      box.className = "box";
      box.innerHTML = '<svg viewBox="0 0 12 12" fill="none" stroke="#0b1f1c" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M2.5 6.2 5 8.7 9.5 3.6"/></svg>';
      const name = document.createElement("b");
      name.textContent = short || g.name;
      if (where === "Console" || g.code === "f1-25") input.setAttribute("aria-label", g.name + " no " + (where === "PC" ? "PC" : "console"));
      const tag = document.createElement("span");
      tag.textContent = where;
      label.append(input, box, name, tag);
      item.append(label);
      return item;
    }));
    if (focused) document.querySelector('[data-code="' + focused + '"]').focus();
    $("f1-port").value = s.f1UdpPort;
    $("f1-forward").value = s.f1ForwardPorts.join(", ");
    $("console-ip").value = s.f1ConsoleIp || "";
  }

  /** Message next to what the user is editing. */
  function msg(block, text, failed) {
    for (const b of ["games", "console", "ports"]) { $("msg-" + b).textContent = b === block ? text : ""; $("msg-" + b).classList.toggle("error", b === block && !!failed); }
  }

  /** On failure what was typed stays in the field, to be corrected. */
  async function save(block, update, done = "Salvo") {
    try { render(await call("POST", "/api/settings", update), true); msg(block, done, false); return true; }
    catch (e) { msg(block, e.message, true); return false; }
  }

  $("login-form").addEventListener("submit", async (e) => {
    e.preventDefault();
    const btn = $("login-btn");
    btn.disabled = true;
    btn.textContent = "Autorizando…";
    show("", $("login-error"));
    try {
      const s = await call("POST", "/api/login", { email: $("email").value, password: $("password").value, apiBaseUrl: null });
      $("password").value = "";
      justSignedIn = true;
      render(s, true);
    } catch (err) {
      show(err.message, $("login-error"));
    } finally {
      btn.disabled = false;
      btn.textContent = "Autorizar agente";
    }
  });

  $("port-form").addEventListener("submit", (e) => {
    e.preventDefault();
    const text = $("f1-forward").value.trim();
    const ports = text ? text.split(/[\s,;]+/).filter(Boolean).map(Number) : [];
    if (ports.some((p) => !Number.isInteger(p))) { msg("ports", "Use números de porta separados por vírgula.", true); return; }
    save("ports", { f1UdpPort: Number($("f1-port").value) || 0, f1ForwardPorts: ports });
  });
  $("console-form").addEventListener("submit", (e) => {
    e.preventDefault();
    save("console", { f1ConsoleIp: $("console-ip").value.trim() });
  });
  $("logout").addEventListener("click", async () => {
    if (!confirm("Desconectar este computador da sua conta? As voltas ainda não enviadas ficam guardadas.")) return;
    justSignedIn = false;
    msg("", "", false);
    render(await call("POST", "/api/logout"), true);
  });

  call("GET", "/api/state").then((s) => render(s, true)).catch(() => {
    document.querySelector(".page").innerHTML = "<p style='margin:auto;color:#a1a1a6;text-align:center'>Não foi possível falar com o agente. Abra esta página pelo ícone do SimTraceHub Agent.</p>";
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

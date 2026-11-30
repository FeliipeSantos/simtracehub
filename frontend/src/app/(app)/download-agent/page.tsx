import type { Metadata } from "next";
import Link from "next/link";
import { Suspense, type ReactNode } from "react";
import { connection } from "next/server";
import { latestAgentRelease } from "@/lib/agent-release";
import { LOGO_MARK_PATHS } from "@/lib/logo";

const cx = (...parts: (string | false | undefined)[]) => parts.filter(Boolean).join(" ");
import { TroubleshootingFaq } from "./faq";

export const metadata: Metadata = { title: "Baixar o SimTraceHub Agent para Windows" };

const DOWNLOAD = "/downloads/agent";
const AGENT_GREEN = "#20e39b";
const AGENT_RED = "#e5484d";

/** Release notes of each published version (newest first). */
const CHANGELOG: Record<string, string[]> = {
  "0.5.0": [
    "Tipo de cada volta: ritmo, largada, saída, entrada ou parada no box e bandeira amarela.",
    "F1 25 / 26: equipes e pistas aparecem pelo nome.",
  ],
  "0.4.7": [
    "F1 25 / 26: PC e console ligados separadamente, com aviso quando os dois estão ativos.",
    "Leitura do formato UDP 2026, do pacote da temporada 2026.",
  ],
  "0.4.6": [
    "Página do agente com o visual do site, jogos em grade e o estado da gravação em destaque.",
  ],
  "0.4.5": [
    "GT7: o acelerador gravado é o do pedal, sem os cortes e blips automáticos das trocas de marcha.",
  ],
  "0.4.4": [
    "ACC: tempo por setor também na primeira volta cronometrada, depois da saída dos boxes.",
  ],
  "0.4.3": [
    "Assetto Corsa: volta com os quatro pneus fora da pista é marcada como inválida.",
    "iRacing: volta com pontos de incidente é marcada como inválida.",
  ],
  "0.4.2": [
    "GT7: tempo por setor, com a pista dividida em três partes iguais.",
  ],
  "0.4.1": [
    "GT7: pausar ou reiniciar a prova continua a mesma sessão, e o modo de jogo aparece no site.",
  ],
  "0.4.0": [
    "GT7: voltas que o jogo não aceitou são marcadas como inválidas, e o volante entra no gráfico.",
    "GT7: carros e pistas aparecem pelo nome.",
    "Página do agente organizada por jogo, com o IP do console em um bloco próprio.",
  ],
  "0.3.2": [
    "Campo do IP do console mais tolerante, com o erro ao lado dele.",
  ],
  "0.3.1": [
    "Gran Turismo 7 no PS5: o agente recebe a telemetria pela rede local.",
  ],
  "0.2.0": [
    "F1 25 no PS5 ou Xbox: o agente recebe a telemetria do console pela rede local.",
  ],
  "0.1.2": [
    "Ao desconectar os agentes pelo site, o agente percebe em segundos e volta para a tela de login.",
  ],
  "0.1.1": [
    "O agente já vem configurado para o simtracehub.com.",
    "Instalador bem menor, baixado em .zip.",
  ],
  "0.1.0": [
    "Captura de Automobilista 2, Assetto Corsa, Assetto Corsa Competizione, iRacing, RaceRoom e F1 25.",
    "Ícone na bandeja vermelho até a autorização e verde quando conectado à plataforma.",
    "Página local para entrar, ligar ou desligar cada jogo e configurar a porta UDP e o encaminhamento do F1.",
    "Telemetria guardada em fila no PC e enviada comprimida assim que houver conexão.",
    "Entrar de novo no mesmo PC reaproveita a vaga do plano em vez de ocupar outra.",
  ],
};

const SIMULATORS: { name: string; setup: ReactNode }[] = [
  {
    name: "Automobilista 2",
    setup: (
      <>
        Em <strong>Options → System → Shared Memory</strong>, escolha <strong>Project CARS 2</strong>. Sem isso o jogo não publica
        a telemetria.
      </>
    ),
  },
  { name: "Assetto Corsa", setup: "Nenhum ajuste necessário. Funciona iniciando pelo Steam ou pelo Content Manager." },
  { name: "Assetto Corsa Competizione", setup: "Nenhum ajuste necessário. Não é preciso configurar broadcasting nem voltas de telemetria." },
  { name: "iRacing", setup: "Nenhum ajuste necessário. O iRacing disponibiliza a telemetria enquanto você está no carro." },
  { name: "RaceRoom", setup: "A telemetria já vem ligada. Inicie pelo Steam e saia dos boxes." },
  {
    name: "F1 25 / 26",
    setup: (
      <>
        Em <strong>Settings → Telemetry Settings</strong>, ligue <strong>UDP Telemetry</strong> e use a porta <strong>20777</strong>{" "}
        (ou a mesma porta configurada no agente). Uma frequência de envio de 60 Hz deixa os traçados mais suaves.
        <br />
        <strong>No PS5 ou Xbox:</strong> deixe o agente aberto em um PC da mesma rede e informe o IP do console na página do agente. No
        jogo, em <strong>UDP IP Address</strong>, use o IP do PC (a página do agente mostra qual é), com{" "}
        <strong>UDP Broadcast Mode</strong> desligado e <strong>UDP Format</strong> em 2025 ou 2026. Ligue só o que for usar (PC ou console): se os dois enviarem juntos, o agente grava o que começou primeiro.
      </>
    ),
  },
  {
    name: "Gran Turismo 7 (PS5)",
    setup: (
      <>
        Deixe o agente aberto em um PC da mesma rede e informe o IP do console na página do agente. No jogo não é preciso ligar nada: a
        pista é reconhecida ao completar a primeira volta, e só então a sessão é enviada.
      </>
    ),
  },
];

function megabytes(bytes: number) {
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

/** The agent's tray icon: the "ST" mark in white on a filled tile (same art as the agent). */
function AgentTile({ color, size, glow }: { color: string; size: number; glow?: boolean }) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="155 160 920 920"
      aria-hidden
      style={glow ? { filter: `drop-shadow(0 0 16px color-mix(in srgb, ${color} 25%, transparent))` } : undefined}
    >
      <rect x="155" y="160" width="920" height="920" rx="190" fill={color} />
      {LOGO_MARK_PATHS.map((d) => (
        <path key={d} d={d} fill="none" stroke="#fff" strokeWidth="74" strokeLinecap="round" strokeLinejoin="round" />
      ))}
    </svg>
  );
}

function DownloadIcon({ size = 20 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" />
      <polyline points="7 10 12 15 17 10" />
      <line x1="12" y1="15" x2="12" y2="3" />
    </svg>
  );
}

const btnPrimary =
  "inline-flex h-11 items-center gap-2 rounded-[10px] bg-[#ededed] px-5 text-base leading-[1.6] font-medium text-[#161617] shadow-[inset_0_1px_0_rgba(255,255,255,0.4)] transition-colors hover:bg-white";
const card = "rounded-[20px] border border-[rgba(237,237,237,0.08)] bg-[#19191b] shadow-[0_12px_30px_rgba(0,0,0,0.4)]";
const tag = "mb-1 text-sm leading-[1.6] font-medium text-muted";
const h3 = "mb-3 text-[calc(1.3rem+.6vw)] leading-[1.2] font-medium text-white xl:text-[1.75rem]";
const h4 = "text-[calc(1.275rem+.3vw)] leading-[1.2] font-medium text-white xl:text-[1.5rem]";
const code = "font-mono text-[14px] text-[#d63384]";

function Step({ n, color, soft, title, children }: { n: number; color: string; soft: string; title: string; children: ReactNode }) {
  return (
    <div className={cx(card, "flex h-full flex-col p-7")}>
      <div className="mb-4 flex items-center gap-4">
        <div
          className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full font-bold"
          style={{ background: soft, color, border: `1px solid ${color}` }}
        >
          {n}
        </div>
        <h4 className="text-xl leading-[1.2] font-medium text-white">{title}</h4>
      </div>
      <p className="text-sm leading-[1.6] text-muted">{children}</p>
    </div>
  );
}

export default function DownloadAgentPage() {
  return (
    <Suspense>
      <DownloadAgent />
    </Suspense>
  );
}

async function DownloadAgent() {
  // The installer on disk can change without a rebuild: read it on every request.
  await connection();
  const release = await latestAgentRelease();
  const size = release ? megabytes(release.size) : null;
  const changes = release ? CHANGELOG[release.version] : undefined;

  return (
    <div className="pb-10">
      <nav className="mb-4 text-[0.85rem] text-faint" aria-label="Navegação estrutural">
        <Link href="/dashboard" className="text-text">
          Início
        </Link>{" "}
        <span aria-hidden>›</span> <span aria-current="page">Baixar</span>
      </nav>

      {/* Page header */}
      <div className="mb-6">
        <div className="mb-2 text-sm leading-[1.6] font-medium text-muted">Cliente de telemetria</div>
        <h1 className="mb-1 text-[calc(1.325rem+.9vw)] leading-[1.2] font-medium text-white xl:text-[2rem]">Baixar SimTraceHub Agent</h1>
        <p className="text-muted">
          Instale o agente leve de telemetria que roda em segundo plano no Windows{size ? ` (download de ${size})` : ""}.
        </p>
      </div>

      {/* Download hero */}
      <div
        className="mb-6 rounded-[20px] p-7 shadow-[0_12px_30px_rgba(0,0,0,0.4)]"
        style={{
          background: "radial-gradient(ellipse at top right, rgba(237, 237, 237, 0.03) 0%, rgba(31, 31, 32, 0.95) 70%)",
          border: "1px solid rgba(237, 237, 237, 0.1)",
        }}
      >
        <div className="grid items-center gap-6 p-2 min-[992px]:grid-cols-[2fr_1fr]">
          <div>
            <div className="mb-2 flex items-center gap-2">
              <span className="inline-flex items-center rounded-md border border-[rgba(237,237,237,0.16)] px-2 py-0.5 text-xs leading-3 text-[#4cc38a]">
                <span className="mr-1 inline-block h-2 w-2 rounded-full bg-[#4cc38a]" />
                Versão mais recente
              </span>
              <span className="inline-block rounded-md border border-[rgba(237,237,237,0.16)] px-2 py-0.5 text-xs leading-3 text-[#a970ff]">
                Windows 10 / 11 (64 bits)
              </span>
            </div>
            <h2 className="mb-2 text-[calc(1.3rem+.6vw)] leading-[1.2] font-medium text-white xl:text-[1.75rem]">
              SimTraceHub Agent em segundo plano
            </h2>
            <p className="mb-4 text-muted" style={{ fontSize: "1rem", lineHeight: 1.6 }}>
              O SimTraceHub Agent fica quieto na bandeja do sistema. Enquanto você pilota, ele lê a telemetria do simulador e envia os
              dados para a sua conta, sem atrapalhar o jogo nem pedir nada durante a corrida.
            </p>
            <div className="flex flex-wrap items-center gap-4">
              {release ? (
                <a href={DOWNLOAD} className={cx(btnPrimary, "text-[1rem]")} download>
                  <DownloadIcon />
                  <span>Baixar SimTraceHub Agent {release.version}</span>
                </a>
              ) : (
                <span className="text-sm leading-[1.6] text-warning">O instalador ainda não está disponível neste servidor.</span>
              )}
              <span className="text-sm leading-[1.6] text-muted">Arquivo .zip com o instalador • Instalação local</span>
            </div>
          </div>
          <div className="text-center">
            <div className="rounded-2xl p-6" style={{ background: "rgba(0, 0, 0, 0.3)", border: "1px solid rgba(255, 255, 255, 0.06)" }}>
              <div className="mb-4 inline-flex items-center justify-center">
                <AgentTile color={AGENT_GREEN} size={72} glow />
              </div>
              <div className="mb-1 font-bold text-white">Ícone na bandeja</div>
              <div className="text-sm leading-[1.6] text-muted">Fica na área de notificações do Windows</div>
            </div>
          </div>
        </div>
      </div>

      {/* Latest release */}
      {release && (
        <section className={cx(card, "mb-6 p-7")} id="agentRelease">
          <div className="flex flex-wrap items-center justify-between gap-4">
            <div>
              <div className="mb-2 text-sm leading-[1.6] font-medium text-muted">Versão mais recente</div>
              <h3 className={cx(h4, "mb-1 text-[calc(1.275rem+.3vw)]")}>Versão {release.version}</h3>
              <div className="text-sm leading-[1.6] text-muted">
                Publicada em {release.publishedAt.toISOString().slice(0, 10)} • Download de {size}
              </div>
            </div>
            <div className="flex flex-wrap gap-2">
              <a href={DOWNLOAD} className={btnPrimary} download>
                Baixar {release.version}
              </a>
            </div>
          </div>
          {changes && (
            <>
              <h4 className="mt-6 mb-2 text-base leading-[1.2] font-medium text-white">Novidades</h4>
              <ul className="text-muted">
                {changes.map((c) => (
                  <li key={c}>{c}</li>
                ))}
              </ul>
            </>
          )}
        </section>
      )}

      {/* Install & authorize, in three steps */}
      <div className="mb-6 grid gap-6 md:grid-cols-3">
        <div className="md:col-span-3">
          <div className={tag}>Guia de instalação</div>
          <h3 className={cx(h4, "mb-4")}>Como instalar e autorizar o agente</h3>
        </div>
        <Step n={1} color="#ededed" soft="rgba(237, 237, 237, 0.06)" title="Baixar e instalar">
          Baixe o{" "}
          <a href={DOWNLOAD} style={{ color: "#ededed" }}>
            {release?.file ?? "SimTraceHubAgentSetup.zip"}
          </a>
          , extraia o arquivo e execute o instalador no seu PC com Windows.
        </Step>
        <Step n={2} color="#a970ff" soft="rgba(237, 237, 237, 0.06)" title="Roda discreto na bandeja">
          O agente fica na bandeja do sistema do Windows e espera em segundo plano até um simulador compatível começar a enviar dados.
        </Step>
        <Step n={3} color="#4cc38a" soft="rgba(76, 195, 138, 0.15)" title="Clique no ícone e autorize">
          Depois de instalado, o <strong>ícone do SimTraceHub</strong> na bandeja fica <strong style={{ color: AGENT_RED }}>vermelho</strong>.
          Clique nele, escolha <strong>Entrar…</strong> e entre com a sua conta. O ícone fica{" "}
          <strong style={{ color: AGENT_GREEN }}>verde</strong> quando estiver tudo pronto.
        </Step>
      </div>

      {/* Step by step */}
      <section className="mb-12" id="install">
        <div className={tag}>Passo a passo</div>
        <h2 className={h3}>Instalando o SimTraceHub Agent no Windows</h2>
        <div className={cx(card, "p-6")}>
          <ol className="list-decimal pl-4 text-muted" style={{ lineHeight: 1.7 }}>
            <li className="mb-4">
              <strong className="text-white">Baixe o instalador.</strong> Clique em{" "}
              <a href={DOWNLOAD} className="underline" style={{ color: "#ededed" }}>
                Baixar {release?.file ?? "SimTraceHubAgentSetup.zip"}
              </a>
              . O navegador salva o arquivo na pasta <em>Downloads</em>
              {size ? ` (cerca de ${size})` : ""}.
            </li>
            <li className="mb-4">
              <strong className="text-white">Extraia o .zip.</strong> Na pasta <em>Downloads</em>, clique com o botão direito no arquivo e
              escolha <strong>Extrair Tudo…</strong>.
            </li>
            <li className="mb-4">
              <strong className="text-white">Execute o instalador.</strong> Dê um duplo clique em <code className={code}>{release?.installer ?? "SimTraceHubAgentSetup.exe"}</code>.
              Se o Windows mostrar a tela azul <em>“O Windows protegeu o computador”</em>, clique em <strong>Mais informações</strong> →{" "}
              <strong>Executar assim mesmo</strong> (veja a solução de problemas abaixo). O agente é instalado só para o seu usuário do
              Windows, então não precisa de permissão de administrador.
            </li>
            <li className="mb-4">
              <strong className="text-white">Conclua e abra.</strong> Na última tela, deixe marcado <em>“Abrir o SimTraceHub Agent agora”</em>{" "}
              e clique em <strong>Concluir</strong>. O ícone do <strong>SimTraceHub</strong> aparece na bandeja, perto do relógio, e a
              página para entrar abre no navegador.
            </li>
            <li>
              <strong className="text-white">Autorize o agente.</strong> Veja a próxima seção. Até lá, o agente não envia dados.
            </li>
          </ol>
        </div>
      </section>

      {/* First run */}
      <section className="mb-12" id="authorize">
        <div className={tag}>Primeira execução</div>
        <h2 className={h3}>Ícone vermelho? Autorize o agente</h2>
        <div className={cx(card, "p-6")}>
          <div className="grid items-center gap-6 md:grid-cols-[2fr_1fr]">
            <div>
              <p className="mb-4 text-muted" style={{ lineHeight: 1.7 }}>
                Logo após instalar, o ícone na bandeja fica <strong style={{ color: AGENT_RED }}>vermelho</strong>. É o esperado: o
                agente está rodando, mas ainda não está ligado à sua conta SimTraceHub.
              </p>
              <ol className="mb-4 list-decimal pl-4 text-muted" style={{ lineHeight: 1.7 }}>
                <li>
                  Clique no ícone vermelho do <strong>SimTraceHub</strong> na bandeja e escolha <strong>Entrar…</strong> (o agente já
                  abre essa página sozinho na primeira vez).
                </li>
                <li>Entre com o e-mail e a senha da sua conta SimTraceHub.</li>
                <li>
                  Clique em <strong>Autorizar agent</strong>. Aparece <em>“Agent autorizado com sucesso!”</em>.
                </li>
              </ol>
              <p className="text-muted" style={{ lineHeight: 1.7 }}>
                O ícone fica <strong style={{ color: AGENT_GREEN }}>verde</strong>. Isso é feito uma vez por PC: o agente guarda a
                autorização e, com <em>Iniciar com o Windows</em> marcado no menu da bandeja, abre junto com o sistema.
              </p>
            </div>
            <div className="text-center">
              <div
                className="inline-flex items-center gap-4 rounded-lg p-4"
                style={{ background: "rgba(0, 0, 0, 0.3)", border: "1px solid rgba(255, 255, 255, 0.06)" }}
              >
                <div className="text-center">
                  <AgentTile color={AGENT_RED} size={44} />
                  <div className="mt-1 text-sm leading-[1.6] text-muted">Não autorizado</div>
                </div>
                <span className="text-muted" aria-hidden>
                  →
                </span>
                <div className="text-center">
                  <AgentTile color={AGENT_GREEN} size={44} />
                  <div className="mt-1 text-sm leading-[1.6] text-muted">Pronto</div>
                </div>
              </div>
            </div>
          </div>
        </div>
      </section>

      {/* First lap */}
      <section className="mb-12" id="first-lap">
        <div className={tag}>Primeira volta</div>
        <h2 className={h3}>Prepare seu simulador</h2>
        <div className="grid gap-6 md:grid-cols-2 min-[992px]:grid-cols-3">
          {SIMULATORS.map((s) => (
            <div key={s.name} className={cx(card, "h-full p-6")}>
              <h3 className="mb-2 text-xl leading-[1.2] font-medium text-white">{s.name}</h3>
              <p className="text-sm leading-[1.6] text-muted" style={{ lineHeight: 1.6 }}>
                {s.setup}
              </p>
            </div>
          ))}
        </div>
        <p className="mt-4 text-muted">
          Vá para a pista e complete uma volta. A sessão aparece em <Link href="/sessions" className="text-text underline">Sessões</Link> em
          poucos segundos.
        </p>
      </section>

      {/* Troubleshooting */}
      <section className="mb-12" id="troubleshooting">
        <div className="mb-6 text-center">
          <span className="mb-2 inline-block text-sm leading-[1.6] font-medium text-muted">Solução de problemas</span>
          <h2 className="mb-4 text-[1.75rem] leading-[1.2] font-medium tracking-[-0.02em] text-white">Problemas comuns e soluções</h2>
        </div>
        <div className="mx-auto min-[992px]:w-10/12">
          <TroubleshootingFaq />
        </div>
        <p className="mt-6 text-center text-muted">
          Ainda com problemas? Ao pedir ajuda, informe a versão do Windows, a versão do agente e o simulador.
        </p>
      </section>

      {/* What the agent does once authorized */}
      <div className={cx(card, "p-7")}>
        <div className="grid items-center gap-6 min-[992px]:grid-cols-[2fr_1fr]">
          <div>
            <span className="mb-1 inline-block text-sm leading-[1.6] font-medium text-muted">Telemetria automática</span>
            <h4 className="mb-2 text-xl leading-[1.2] font-medium text-white">Captura automática e análise das voltas</h4>
            <p className="text-muted" style={{ lineHeight: 1.6 }}>
              Depois de autorizado, o agente percebe sozinho quando você entra em um simulador compatível (Automobilista 2, Assetto Corsa,
              Assetto Corsa Competizione, iRacing, RaceRoom, F1 25 / 26 ou Gran Turismo 7), registra a telemetria a 60 Hz e envia para a sua conta. Depois é só
              abrir suas sessões, analisar cada volta e comparar com as suas melhores ou com as de outros pilotos.
            </p>
          </div>
          <div className="text-center">
            <div
              className="inline-flex flex-col items-center rounded-lg p-4"
              style={{ background: "rgba(237, 237, 237, 0.03)", border: "1px solid rgba(237, 237, 237, 0.08)" }}
            >
              <div className="mb-2 h-2 w-2 rounded-full bg-[#4cc38a]" />
              <span className="text-sm leading-[1.6] font-semibold text-white">Captura a 60 Hz enviada para a sua conta</span>
              <span className="text-sm leading-[1.6] text-muted">Compatível com AMS2 • AC • ACC • iRacing • RaceRoom • F1 25 / 26 • GT7</span>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}

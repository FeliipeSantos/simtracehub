import Link from "next/link";
import { DownloadAgentButton } from "@/components/agent-setup";
import { ButtonLink, Logo } from "@/components/ui";

const FEATURES = [
  {
    title: "Histórico completo de telemetria",
    text: "Velocidade, acelerador, freio, marcha, RPM, volante, posição e temperatura dos pneus de cada volta, guardados por sessão.",
  },
  {
    title: "Comparação de voltas",
    text: "Sobreponha até quatro voltas na mesma pista e veja onde o tempo é ganho ou perdido, curva a curva.",
  },
  {
    title: "Indicadores de desempenho",
    text: "Melhor volta, volta ideal pela soma dos melhores setores, consistência, velocidade máxima e uso de pedal.",
  },
  {
    title: "Sincronização resiliente",
    text: "O agente envia os dados em lotes. Se a internet cair, ele guarda e reenvia sem duplicar nada.",
  },
  {
    title: "Seus dados, só seus",
    text: "Cada dispositivo tem a própria chave e pode ser revogado a qualquer momento. Ninguém além de você vê suas sessões.",
  },
  {
    title: "Feito para crescer",
    text: "Comparação entre pilotos, equipes e rankings estão no roadmap e chegam sobre a mesma base.",
  },
];

const STEPS = [
  { n: "01", title: "Instale o SimTraceHub Agent", text: "Instale no PC do jogo e entre com sua conta. Ele fica perto do relógio do Windows." },
  { n: "02", title: "Pilote normalmente", text: "O agente detecta o jogo, captura a telemetria a 60 Hz em segundo plano e envia em lotes." },
  { n: "03", title: "Analise na web", text: "Sessões, voltas e comparações aparecem no seu painel assim que são sincronizadas." },
];

/** Decorative illustration only — not real telemetry. */
function HeroIllustration() {
  const speed = "M0,120 C60,40 110,30 160,70 S250,150 300,90 S400,20 460,60 S560,140 620,80 S720,30 800,70";
  const speed2 = "M0,128 C60,52 110,38 160,82 S250,158 300,102 S400,30 460,74 S560,150 620,92 S720,40 800,80";
  const throttle = "M0,190 L120,190 L130,230 L220,230 L230,190 L420,190 L432,232 L520,232 L530,190 L800,190";
  return (
    <div className="relative overflow-hidden rounded-2xl border border-border bg-surface/80 p-4 shadow-2xl shadow-black/50">
      <div className="mb-3 flex items-center justify-between text-xs text-faint">
        <span>Comparação de voltas · ilustração</span>
        <span className="flex gap-3">
          <span className="text-accent">● Volta A</span>
          <span style={{ color: "var(--series-2)" }}>● Volta B</span>
        </span>
      </div>
      <svg viewBox="0 0 800 250" className="h-auto w-full" aria-hidden>
        {[40, 90, 140, 190, 240].map((y) => (
          <line key={y} x1="0" x2="800" y1={y} y2={y} stroke="var(--border)" strokeDasharray="3 6" />
        ))}
        <path d={speed2} fill="none" stroke="var(--series-2)" strokeWidth="2" opacity="0.8" />
        <path d={speed} fill="none" stroke="var(--accent)" strokeWidth="2.5" />
        <path d={throttle} fill="none" stroke="var(--text-faint)" strokeWidth="1.5" />
      </svg>
    </div>
  );
}

export default function LandingPage() {
  return (
    <div className="min-h-screen">
      <header className="sticky top-0 z-30 border-b border-border/60 bg-bg/80 backdrop-blur">
        <div className="mx-auto flex h-16 max-w-6xl items-center justify-between px-6">
          <Link href="/">
            <Logo />
          </Link>
          <nav className="flex items-center gap-2 text-sm">
            <a href="#recursos" className="hidden px-3 py-2 text-muted hover:text-text sm:block">
              Recursos
            </a>
            <a href="#como-funciona" className="hidden px-3 py-2 text-muted hover:text-text sm:block">
              Como funciona
            </a>
            <ButtonLink href="/login" variant="ghost">
              Entrar
            </ButtonLink>
            <ButtonLink href="/register">Criar conta</ButtonLink>
          </nav>
        </div>
      </header>

      <section className="bg-grid relative overflow-hidden">
        <div className="pointer-events-none absolute inset-0 bg-[radial-gradient(ellipse_at_top,rgba(45,212,191,0.14),transparent_55%)]" />
        <div className="relative mx-auto grid max-w-6xl items-center gap-12 px-6 py-20 lg:grid-cols-2 lg:py-28">
          <div>
            <p className="mb-4 inline-flex items-center gap-2 rounded-full border border-accent/30 bg-accent-soft px-3 py-1 text-xs text-accent">
              Telemetria para sim racing
            </p>
            <h1 className="text-4xl font-semibold leading-tight tracking-tight sm:text-5xl">
              Entenda cada décimo
              <br />
              <span className="text-accent">da sua volta.</span>
            </h1>
            <p className="mt-5 max-w-lg text-lg text-muted">
              O SimTraceHub guarda a telemetria das suas sessões, organiza suas voltas e mostra, com dados, onde você está ganhando e
              perdendo tempo.
            </p>
            <div className="mt-8 flex flex-wrap gap-3">
              <ButtonLink href="/register" className="px-5 py-3 text-base">
                Começar grátis
              </ButtonLink>
              <ButtonLink href="/login" variant="secondary" className="px-5 py-3 text-base">
                Já tenho conta
              </ButtonLink>
              <DownloadAgentButton variant="secondary" className="px-5 py-3 text-base" />
            </div>
            <p className="mt-4 text-xs text-faint">Agente para Windows: Automobilista 2, ACC, Assetto Corsa, iRacing, RaceRoom e F1 25 / 26.</p>
          </div>
          <HeroIllustration />
        </div>
      </section>

      <section id="recursos" className="mx-auto max-w-6xl px-6 py-20">
        <h2 className="text-2xl font-semibold tracking-tight sm:text-3xl">Tudo o que você precisa para evoluir</h2>
        <p className="mt-2 max-w-2xl text-muted">Dados objetivos em vez de impressões. Do treino livre à corrida.</p>
        <div className="mt-10 grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {FEATURES.map((f) => (
            <div key={f.title} className="rounded-2xl border border-border bg-surface p-6">
              <div className="mb-4 h-1 w-10 rounded-full bg-accent" />
              <h3 className="font-semibold">{f.title}</h3>
              <p className="mt-2 text-sm text-muted">{f.text}</p>
            </div>
          ))}
        </div>
      </section>

      <section id="como-funciona" className="border-y border-border bg-bg-elevated">
        <div className="mx-auto max-w-6xl px-6 py-20">
          <h2 className="text-2xl font-semibold tracking-tight sm:text-3xl">Como funciona</h2>
          <div className="mt-10 grid gap-6 md:grid-cols-3">
            {STEPS.map((s) => (
              <div key={s.n}>
                <p className="font-mono text-sm text-accent">{s.n}</p>
                <h3 className="mt-2 font-semibold">{s.title}</h3>
                <p className="mt-2 text-sm text-muted">{s.text}</p>
              </div>
            ))}
          </div>
        </div>
      </section>

      <section className="mx-auto max-w-6xl px-6 py-20 text-center">
        <h2 className="text-2xl font-semibold tracking-tight sm:text-3xl">Pronto para ir para a pista?</h2>
        <p className="mx-auto mt-2 max-w-xl text-muted">Crie sua conta, registre seu computador e comece a acumular histórico.</p>
        <ButtonLink href="/register" className="mt-8 px-6 py-3 text-base">
          Criar conta grátis
        </ButtonLink>
      </section>

      <footer className="border-t border-border">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-4 px-6 py-8 text-sm text-faint">
          <Logo className="text-text" />
          <p>© {2026} SimTraceHub</p>
        </div>
      </footer>
    </div>
  );
}

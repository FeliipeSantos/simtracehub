"use client";

import { useState, type ReactNode } from "react";

const ITEMS: { q: string; a: ReactNode }[] = [
  {
    q: "“O Windows protegeu o computador” (SmartScreen) bloqueia o instalador",
    a: (
      <>
        O SmartScreen avisa sobre programas que ainda foram pouco baixados. Clique em <strong>Mais informações</strong> e depois em{" "}
        <strong>Executar assim mesmo</strong>. Faça isso só com o instalador baixado desta plataforma.
      </>
    ),
  },
  {
    q: "Nada acontece quando abro o instalador",
    a: (
      <>
        Confira se o download terminou. Se o navegador marcou o arquivo como pouco comum, abra a lista de downloads e escolha{" "}
        <strong>Manter</strong>. Na pasta <em>Downloads</em>, extraia o .zip (botão direito →{" "}
        <strong>Extrair Tudo…</strong>) e execute o instalador que está dentro dele.
      </>
    ),
  },
  {
    q: "O ícone na bandeja está vermelho",
    a: (
      <>
        O agente ainda não foi autorizado. Clique no ícone, escolha <strong>Entrar…</strong> e entre com a sua conta, como explicado{" "}
        <a href="#authorize" style={{ color: "#ededed" }}>
          acima
        </a>
        .
      </>
    ),
  },
  {
    q: "Não encontro o ícone do SimTraceHub",
    a: (
      <>
        O Windows esconde ícones novos da bandeja. Clique na seta <strong>^</strong> ao lado do relógio e arraste o ícone do SimTraceHub
        para a barra de tarefas. Se ele não estiver lá, o agente não está rodando: abra o menu Iniciar e execute{" "}
        <strong>SimTraceHub Agent</strong>.
      </>
    ),
  },
  {
    q: "O ícone está verde, mas minhas sessões não aparecem",
    a: (
      <>
        Complete uma volta inteira na pista. No Automobilista 2, confira <strong>Options → System → Shared Memory</strong> em{" "}
        <strong>Project CARS 2</strong>; no F1 25 / 26, confira se a telemetria UDP está ligada na mesma porta do agente. Veja também se o
        jogo está ligado na página do agente (menu <strong>Entrar…</strong>) e se o PC tem acesso à internet.
      </>
    ),
  },
  {
    q: "Jogo F1 25 / 26 ou GT7 no console e nada chega ao agente",
    a: (
      <>
        Confira na página do agente se o IP do console está certo: se chegarem dados de outro IP, ela mostra qual. No jogo, o IP deve ser
        o do PC. Se nada chegar, abra <strong>Segurança do Windows → Firewall → Permitir um aplicativo pelo firewall</strong> e marque o{" "}
        <strong>SimTraceHub Agent</strong> na rede <strong>Privada</strong>. A rede do PC também precisa estar como privada: veja em{" "}
        <strong>Configurações → Rede e Internet → Propriedades</strong> da sua conexão.
      </>
    ),
  },
  {
    q: "Meu antivírus bloqueia ou apaga o agente",
    a: (
      <>
        Alguns antivírus desconfiam de programas novos sem assinatura digital. Restaure o arquivo da quarentena, adicione a pasta do
        SimTraceHub Agent às exceções e instale de novo.
      </>
    ),
  },
  {
    q: "Como atualizo ou desinstalo?",
    a: (
      <>
        Para atualizar, feche o agente (<strong>Sair</strong> no menu da bandeja) extraia o .zip novo e execute o instalador por cima; a autorização é
        mantida. Para desinstalar, abra <strong>Configurações → Aplicativos → Aplicativos instalados</strong>, encontre{" "}
        <strong>SimTraceHub Agent</strong> e clique em <strong>Desinstalar</strong>.
      </>
    ),
  },
];

function Chevron({ open }: { open: boolean }) {
  return (
    <svg
      viewBox="0 0 16 16"
      className="h-5 w-5 shrink-0 transition-transform duration-200"
      style={{ transform: open ? "rotate(-180deg)" : undefined }}
      fill="none"
      stroke="currentColor"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden
    >
      <path d="M2 5L8 11L14 5" />
    </svg>
  );
}

/** Accordion with one answer open at a time (the first starts open). */
export function TroubleshootingFaq() {
  const [open, setOpen] = useState<number | null>(0);
  return (
    <div>
      {ITEMS.map((item, i) => {
        const isOpen = open === i;
        return (
          <div key={item.q} className="mb-4 overflow-hidden rounded-[14px] border border-[rgba(237,237,237,0.08)] bg-[#19191b]">
            <h3>
              <button
                type="button"
                aria-expanded={isOpen}
                aria-controls={`faq${i + 1}`}
                onClick={() => setOpen(isOpen ? null : i)}
                className="flex w-full items-center gap-4 px-6 py-5 text-left text-[1.05rem] leading-[1.2] font-semibold"
                style={isOpen ? { background: "rgba(237, 237, 237, 0.03)", color: "#ededed" } : { color: "#fff" }}
              >
                {item.q}
                <span className="ml-auto text-muted">
                  <Chevron open={isOpen} />
                </span>
              </button>
            </h3>
            {isOpen && (
              <div id={`faq${i + 1}`} className="px-6 py-5 text-[0.95rem] leading-[1.65] text-muted">
                {item.a}
              </div>
            )}
          </div>
        );
      })}
    </div>
  );
}

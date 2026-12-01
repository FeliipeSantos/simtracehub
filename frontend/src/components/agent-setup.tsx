"use client";

import { cx } from "./ui";

/** Download link for the SimTraceHub Agent installer (served by /downloads/agent). Plain <a>: it is a file, not a page. */
export function DownloadAgentButton({ className, variant = "primary" }: { className?: string; variant?: "primary" | "secondary" }) {
  return (
    <a
      href="/downloads/agent"
      className={cx(
        "inline-flex min-h-11 items-center justify-center gap-2 rounded-[10px] px-[18px] py-2 text-sm font-semibold transition-colors",
        variant === "primary"
          ? "bg-accent text-[#161617] shadow-[inset_0_1px_0_rgba(255,255,255,0.4)] hover:bg-accent-strong"
          : "border border-border-strong bg-[rgba(237,237,237,0.03)] text-text hover:bg-[rgba(237,237,237,0.07)]",
        className,
      )}
    >
      <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
        <path d="M12 3v12m0 0-4-4m4 4 4-4M4 17v3h16v-3" />
      </svg>
      Baixar o SimTraceHub Agent
    </a>
  );
}

const STEPS = [
  "Baixe o SimTraceHub Agent, extraia o .zip e execute o instalador no PC onde você joga (Windows).",
  "Abra o agente e entre com o mesmo e-mail e senha desta conta.",
  "Abra um jogo compatível e vá para a pista. As sessões aparecem aqui automaticamente.",
];

/** How a PC gets connected: only through the agent installation + sign-in (never registered from the web). */
export function AgentSetupSteps({ className }: { className?: string }) {
  return (
    <ol className={cx("space-y-3 text-left text-sm", className)}>
      {STEPS.map((step, i) => (
        <li key={i} className="flex gap-3">
          <span className="grid h-6 w-6 shrink-0 place-items-center rounded-full bg-brand/10 font-mono text-xs text-brand">{i + 1}</span>
          <span className="pt-0.5 text-muted">{step}</span>
        </li>
      ))}
    </ol>
  );
}

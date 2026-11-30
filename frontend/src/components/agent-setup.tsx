"use client";

import { cx } from "./ui";

/** Download link for the SimTraceHub Agent installer (served by /downloads/agent). Plain <a>: it is a file, not a page. */
export function DownloadAgentButton({ className, variant = "primary" }: { className?: string; variant?: "primary" | "secondary" }) {
  return (
    <a
      href="/downloads/agent"
      className={cx(
        "inline-flex items-center justify-center gap-2 rounded-lg px-4 py-2 text-sm transition-colors",
        variant === "primary"
          ? "bg-accent font-semibold text-black hover:bg-accent-strong"
          : "border border-border bg-surface-2 text-text hover:border-border-strong",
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
          <span className="grid h-6 w-6 shrink-0 place-items-center rounded-full bg-accent-soft font-mono text-xs text-accent">{i + 1}</span>
          <span className="pt-0.5 text-muted">{step}</span>
        </li>
      ))}
    </ol>
  );
}

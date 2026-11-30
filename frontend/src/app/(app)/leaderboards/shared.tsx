"use client";

import Link from "next/link";
import type { ReactNode } from "react";
import { cx } from "@/components/ui";
import type { LeaderboardMode } from "@/types/api";

/** Games in the order of the reference platform's tabs. */
export const GAMES: { code: string; label: string }[] = [
  { code: "ams2", label: "AMS2" },
  { code: "ac", label: "Assetto Corsa" },
  { code: "acc", label: "Assetto Corsa Competizione" },
  { code: "f1-25", label: "F1 25 / 26" },
  { code: "gt7", label: "GT7" },
  { code: "iracing", label: "iRacing" },
  { code: "r3e", label: "RaceRoom" },
];

export const PERSONAL_GREEN = "#00e05a";

export function parseMode(v: string | null): LeaderboardMode {
  return v === "overall" ? "overall" : "personal";
}

/** Query string helper keeping only the given values. */
export function qs(values: Record<string, string | null | undefined>) {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries(values)) if (v) p.set(k, v);
  return p.toString();
}

/** Page title block with the mode switch on the right (as on the reference). */
export function LeaderboardHeader({
  tag,
  title,
  subtitle,
  mode,
  hrefFor,
}: {
  tag: string;
  title: string;
  subtitle: string;
  mode: LeaderboardMode;
  hrefFor: (mode: LeaderboardMode) => string;
}) {
  return (
    <div className="mb-6 flex flex-col justify-between gap-4 md:flex-row md:items-center">
      <div className="min-w-0">
        <p className="fx-section-tag">{tag}</p>
        <h1 className="mb-1 truncate text-[2rem] leading-[1.2] font-medium text-white">{title}</h1>
        <p className="text-base text-muted">{subtitle}</p>
      </div>
      <div className="flex shrink-0 gap-1 self-start rounded-[10px] border border-[rgba(237,237,237,0.1)] bg-[rgba(33,33,34,0.85)] p-1 md:self-center">
        <ModeLink active={mode === "personal"} href={hrefFor("personal")} tone="personal">
          Recorde pessoal
        </ModeLink>
        <ModeLink active={mode === "overall"} href={hrefFor("overall")} tone="overall">
          Melhor geral
        </ModeLink>
      </div>
    </div>
  );
}

function ModeLink({ active, href, tone, children }: { active: boolean; href: string; tone: "personal" | "overall"; children: ReactNode }) {
  return (
    <Link
      href={href}
      aria-current={active ? "page" : undefined}
      className={cx(
        "inline-flex h-[39px] items-center rounded-[7px] border px-[18px] text-[0.9rem] transition-colors",
        !active && "border-transparent font-medium text-[#6b6684] hover:text-text",
        active && tone === "personal" && "border-[rgba(76,195,138,0.4)] bg-[rgba(76,195,138,0.14)] font-semibold text-[#4cc38a]",
        active && tone === "overall" && "border-[rgba(237,237,237,0.16)] bg-[rgba(237,237,237,0.06)] font-semibold text-muted",
      )}
    >
      {children}
    </Link>
  );
}

/** "← Voltar para …" button plus the breadcrumb text, as on the reference's lower levels. */
export function BackBar({ href, label, crumb }: { href: string; label: string; crumb: string }) {
  return (
    <div className="mb-4 flex flex-wrap items-center gap-3 text-sm leading-[1.6]">
      <Link
        href={href}
        className="inline-flex min-h-11 items-center rounded-[10px] border border-border-strong bg-[rgba(237,237,237,0.03)] px-[13.6px] text-[0.85rem] font-medium text-text transition-colors hover:bg-[rgba(237,237,237,0.07)]"
      >
        ← {label}
      </Link>
      <span className="text-muted">/</span>
      <span className="font-semibold text-white">{crumb}</span>
    </div>
  );
}

export function Chevron() {
  return (
    <svg viewBox="0 0 24 24" className="ml-auto h-[18px] w-[18px] text-faint transition-colors group-hover:text-text" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <polyline points="9 18 15 12 9 6" />
    </svg>
  );
}

/** "+0.412 s" over "100.351%". */
export function Diff({ ms, pct }: { ms: number | null; pct: number | null }) {
  if (ms === null || pct === null) return <span className="text-muted">—</span>;
  return (
    <>
      <div className="tabular font-mono text-white">
        {ms >= 0 ? "+" : "−"}
        {(Math.abs(ms) / 1000).toFixed(3)} s
      </div>
      <div className="tabular font-mono text-[0.805rem] text-muted">{pct.toFixed(3)}%</div>
    </>
  );
}

export function DriverName({ name, mine }: { name: string; mine: boolean }) {
  return (
    <span className="inline-flex min-w-0 items-center gap-1.5">
      <span className="truncate font-semibold text-white">{name}</span>
      {mine && <span className="rounded border border-border-strong px-1.5 text-[0.65rem] leading-4 text-muted">você</span>}
    </span>
  );
}

export function EmptyCard({ title, text, action }: { title: string; text: string; action?: ReactNode }) {
  return (
    <div className="rounded-[20px] border border-border bg-surface px-7 py-12 text-center">
      <h3 className="text-xl font-medium text-white">{title}</h3>
      <p className="mx-auto mt-2 mb-6 max-w-xl text-base text-muted">{text}</p>
      {action}
    </div>
  );
}

/** Time on track: "25s" under a minute, else "5m" / "1h 12m". */
export function trackTime(ms: number | null | undefined): string {
  if (!ms) return "0s";
  if (ms < 60_000) return `${Math.round(ms / 1000)}s`;
  const totalMinutes = Math.round(ms / 60_000);
  const h = Math.floor(totalMinutes / 60);
  return h > 0 ? `${h}h ${totalMinutes % 60}m` : `${totalMinutes}m`;
}

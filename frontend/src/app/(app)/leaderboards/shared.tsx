"use client";

import Link from "next/link";
import type { ReactNode } from "react";
import { cx, OpenMark, PageHeader } from "@/components/ui";
import { lapTimePadded } from "@/lib/format";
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

export function parseMode(v: string | null): LeaderboardMode {
  return v === "overall" ? "overall" : "personal";
}

/** Query string helper keeping only the given values. */
export function qs(values: Record<string, string | null | undefined>) {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries(values)) if (v) p.set(k, v);
  return p.toString();
}

/** Page title block with the mode switch on the right. */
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
    <PageHeader
      tag={tag}
      title={title}
      description={subtitle}
      action={
        <nav className="fx-seg" aria-label="Tipo de classificação">
          {(
            [
              ["personal", "Recorde pessoal"],
              ["overall", "Melhor geral"],
            ] as const
          ).map(([m, text]) => (
            <Link key={m} href={hrefFor(m)} aria-current={mode === m ? "page" : undefined} data-on={mode === m ? "brand" : undefined} className="fx-tab">
              {text}
            </Link>
          ))}
        </nav>
      }
    />
  );
}

/** Reference lap time of a row. */
export function BestTime({ ms, title, plain }: { ms: number; title?: string; plain?: boolean }) {
  return (
    <span className={cx("tabular font-mono", plain ? "font-semibold text-text" : "fx-best !rounded-lg !px-2.5 !py-[5px] text-base")} title={title}>
      {lapTimePadded(ms)}
    </span>
  );
}

export function Chevron() {
  return <OpenMark />;
}

/** "+0.412 s" over "100.351%". */
export function Diff({ ms, pct }: { ms: number | null; pct: number | null }) {
  if (ms === null || pct === null) return <span className="text-muted">—</span>;
  return (
    <>
      <div className={cx("tabular font-mono text-[13px]", ms <= 0 ? "text-brand" : "text-text")}>
        {ms >= 0 ? "+" : "−"}
        {(Math.abs(ms) / 1000).toFixed(3)} s
      </div>
      <div className="mt-1.5 flex items-center gap-2">
        {/* How close to the reference: full when equal. */}
        <span className="inline-block h-1 w-[64px] overflow-hidden rounded-[2px] bg-surface-2" aria-hidden>
          <span className="block h-full bg-brand" style={{ width: `${Math.min(100, 10000 / pct)}%` }} />
        </span>
        <span className="tabular font-mono text-[11px] text-faint">{pct.toFixed(3)}%</span>
      </div>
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
    <div className="rounded-2xl border border-dashed border-border-strong px-7 py-14 text-center">
      <h3 className="text-base font-semibold text-text">{title}</h3>
      <p className="mx-auto mt-2 mb-6 max-w-xl text-sm text-faint">{text}</p>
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

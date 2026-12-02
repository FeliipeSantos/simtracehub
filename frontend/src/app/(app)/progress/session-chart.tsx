"use client";

import { useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { useUnits } from "@/components/user-context";
import { isoDateTime, shortDateTime } from "@/lib/format";
import type { ProgressSession } from "@/types/api";

/* ───────────── Chart: one point per session ───────────── */

export type ChartSeries = { name: string; color: string; dashed?: boolean; value: (s: ProgressSession) => number | null };

export function SessionChart({
  sessions,
  series,
  format,
  domain,
  mark,
}: {
  sessions: ProgressSession[];
  series: ChartSeries[];
  format: (v: number) => string;
  domain?: [number, number];
  mark?: (s: ProgressSession) => boolean;
}) {
  const router = useRouter();
  const { timeZone } = useUnits();
  const [hover, setHover] = useState<number | null>(null);
  // Drawn at the real width, so the labels keep their size on a phone.
  const box = useRef<HTMLDivElement>(null);
  const [W, setW] = useState(640);
  useEffect(() => {
    const el = box.current;
    if (!el) return;
    const ro = new ResizeObserver(([e]) => setW(Math.max(240, Math.round(e.contentRect.width))));
    ro.observe(el);
    return () => ro.disconnect();
  }, []);
  const H = 210;
  const pad = { l: 78, r: 16, t: 12, b: 26 };
  const values = series.map((se) => sessions.map(se.value));
  const all = values.flat().filter((v): v is number => v !== null);
  if (all.length === 0) return <p className="py-10 text-center text-sm text-faint">Sem dados suficientes nestas sessões.</p>;

  let [lo, hi] = domain ?? [Math.min(...all), Math.max(...all)];
  if (!domain) {
    const span = hi - lo || Math.abs(hi) * 0.02 || 1;
    lo -= span * 0.12;
    hi += span * 0.12;
  }
  const n = sessions.length;
  const x = (i: number) => (n === 1 ? (pad.l + W - pad.r) / 2 : pad.l + (i * (W - pad.l - pad.r)) / (n - 1));
  const y = (v: number) => pad.t + (1 - (v - lo) / (hi - lo || 1)) * (H - pad.t - pad.b);
  const ticks = [0, 1, 2, 3].map((k) => lo + ((hi - lo) * k) / 3);
  const labelEvery = Math.max(1, Math.ceil(n / Math.max(2, Math.floor((W - pad.l - pad.r) / 56))));

  return (
    <div ref={box} className="relative">
      <svg viewBox={`0 0 ${W} ${H}`} className="h-auto w-full select-none" role="group" aria-label={series.map((s) => s.name).join(" e ")} onMouseLeave={() => setHover(null)}>
        {ticks.map((v) => (
          <g key={v}>
            <line x1={pad.l} x2={W - pad.r} y1={y(v)} y2={y(v)} stroke="var(--border)" strokeDasharray="3 5" />
            <text x={pad.l - 8} y={y(v) + 4} textAnchor="end" fontSize="11" fill="var(--text-faint)" className="tabular font-mono">
              {format(v)}
            </text>
          </g>
        ))}
        {sessions.map((s, i) =>
          i % labelEvery === 0 || i === n - 1 ? (
            <text key={s.sessionId} x={x(i)} y={H - 6} textAnchor="middle" fontSize="11" fill="var(--text-faint)" className="tabular font-mono">
              {shortDateTime(s.startedAt, timeZone).slice(0, 5)}
            </text>
          ) : null,
        )}
        {hover !== null && <line x1={x(hover)} x2={x(hover)} y1={pad.t} y2={H - pad.b} stroke="var(--border-strong)" />}
        {series.map((se, k) => {
          let d = "";
          let pen = false;
          values[k].forEach((v, i) => {
            if (v === null) return void (pen = false);
            d += `${pen ? "L" : "M"}${x(i).toFixed(1)},${y(v).toFixed(1)}`;
            pen = true;
          });
          return <path key={se.name} d={d} fill="none" stroke={se.color} strokeWidth={2} strokeDasharray={se.dashed ? "5 5" : undefined} strokeLinejoin="round" />;
        })}
        {[...series.keys()].reverse().map((k) => {
          const se = series[k];
          return values[k].map((v, i) =>
            v === null ? null : (
              <circle
                key={`${se.name}-${i}`}
                cx={x(i)}
                cy={y(v)}
                r={hover === i ? 5 : 3.5}
                fill={k === 0 && mark?.(sessions[i]) ? "var(--best)" : sessions[i].trackCondition === "wet" || sessions[i].trackCondition === "mixed" ? "var(--surface)" : se.color}
                stroke={k === 0 && mark?.(sessions[i]) ? "var(--best)" : se.color}
                strokeWidth={1.5}
              />
            ),
          );
        })}
        {/* Wide invisible bands: hover shows the session, click opens it. */}
        {sessions.map((s, i) => (
          <rect
            key={s.sessionId}
            x={n === 1 ? pad.l : x(i) - (W - pad.l - pad.r) / (2 * (n - 1))}
            y={0}
            width={n === 1 ? W - pad.l - pad.r : (W - pad.l - pad.r) / (n - 1)}
            height={H}
            fill="transparent"
            className="cursor-pointer outline-none focus-visible:fill-[rgba(237,237,237,0.07)]"
            tabIndex={i === (hover ?? n - 1) ? 0 : -1}
            role="link"
            aria-label={`Abrir a sessão de ${isoDateTime(s.startedAt, timeZone)}: ${series
              .map((se, k) => `${se.name} ${values[k][i] === null ? "sem dado" : format(values[k][i]!)}`)
              .join(", ")}`}
            onMouseEnter={() => setHover(i)}
            onFocus={() => setHover(i)}
            onBlur={() => setHover(null)}
            onClick={() => router.push(`/sessions/${s.sessionId}`)}
            onKeyDown={(e) => {
              if (e.key === "Enter") return router.push(`/sessions/${s.sessionId}`);
              // One Tab stop per chart; the arrows go from session to session.
              const to = e.key === "ArrowRight" ? i + 1 : e.key === "ArrowLeft" ? i - 1 : e.key === "Home" ? 0 : e.key === "End" ? n - 1 : null;
              if (to === null || to < 0 || to >= n) return;
              e.preventDefault();
              setHover(to);
              (e.currentTarget.parentNode?.querySelectorAll<SVGRectElement>("rect[role=link]")[to])?.focus();
            }}
          />
        ))}
      </svg>
      {hover !== null && (
        <div
          className="pointer-events-none absolute top-1 z-10 rounded-lg border border-border-strong bg-bg-elevated px-3 py-2 text-xs shadow-xl"
          style={x(hover) > W / 2 ? { right: `${((W - x(hover)) / W) * 100 + 2}%` } : { left: `${(x(hover) / W) * 100 + 2}%` }}
        >
          <p className="tabular mb-1 font-mono text-faint">{isoDateTime(sessions[hover].startedAt, timeZone)}</p>
          {series.map((se, k) => (
            <p key={se.name} className="tabular font-mono" style={{ color: se.color }}>
              {se.name}: <span className="text-text">{values[k][hover] === null ? "—" : format(values[k][hover]!)}</span>
            </p>
          ))}
          {mark?.(sessions[hover]) && <p className="mt-1 text-[var(--best)]">Novo recorde pessoal</p>}
          {sessions[hover].trackCondition && sessions[hover].trackCondition !== "dry" && <p className="mt-1 text-muted">Pista molhada</p>}
        </div>
      )}
    </div>
  );
}

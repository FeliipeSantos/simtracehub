"use client";

import { useEffect, useRef, useState, type ReactNode } from "react";
import type { LapSummary, Segment, SegmentStats } from "@/lib/lap-analysis";
import { interpolate } from "@/lib/lap-analysis";
import type { Insight, InsightEvent } from "@/lib/lap-insights";
import { nearestIndex, type ChannelId } from "@/lib/lap-trace";
import type { ShownLap } from "./trace-charts";
import { cx } from "./ui";

const signed = (v: number, decimals: number) => `${v > 0 ? "+" : v < 0 ? "−" : ""}${Math.abs(v).toFixed(decimals)}`;
const deltaColor = (v: number) => (v > 0.0005 ? "text-danger" : v < -0.0005 ? "text-success" : "text-muted");

export function Panel({ title, hint, children, actions }: { title: string; hint?: string; children: ReactNode; actions?: ReactNode }) {
  return (
    <section className="fx-card mt-4 p-5">
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-lg leading-[1.25] font-bold text-text">{title}</h2>
          {hint && <p className="mt-1 text-sm leading-[1.5] text-muted">{hint}</p>}
        </div>
        {actions}
      </div>
      {children}
    </section>
  );
}

/** Values of every shown lap at the cursor. */
export function CursorPanel({
  laps,
  positions,
  speedUnit,
  toSpeed,
  segment,
}: {
  laps: ShownLap[];
  /** Where the cursor is on each lap (x), by lap key; null when there is no cursor. */
  positions: Record<string, number> | null;
  speedUnit: string;
  toSpeed: (v: number) => number;
  segment?: string;
}) {
  const rows: { label: string; channel: ChannelId; format: (v: number) => string }[] = [
    { label: "Velocidade", channel: "speed", format: (v) => `${toSpeed(v).toFixed(0)} ${speedUnit}` },
    { label: "Acelerador", channel: "throttle", format: (v) => `${v.toFixed(0)}%` },
    { label: "Freio", channel: "brake", format: (v) => `${v.toFixed(0)}%` },
    { label: "Marcha", channel: "gear", format: (v) => (v < 0 ? "R" : v === 0 ? "N" : v.toFixed(0)) },
    { label: "RPM", channel: "rpm", format: (v) => v.toFixed(0) },
    { label: "Volante", channel: "steer", format: (v) => v.toFixed(0) + (laps[0]?.trace.steerUnit ?? "") },
    { label: "Delta", channel: "delta", format: (v) => `${signed(v, 3)} s` },
  ];
  const visible = rows.filter((r) => laps.some((l) => l.trace.channels[r.channel]?.some((v) => v !== null && Number.isFinite(v))));
  return (
    <div className="mb-3 overflow-x-auto rounded-lg border border-white/[0.06] bg-[rgba(17,17,18,0.7)] px-3 py-2">
      <table className="w-full whitespace-nowrap text-[0.76rem]">
        <thead>
          <tr className="text-left text-muted">
            <th className="pr-3 font-semibold">{segment ?? "No cursor"}</th>
            {laps.map((l) => (
              <th key={l.key} className="pl-3 text-right font-mono font-semibold" style={{ color: l.color }}>
                {l.label}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {visible.map((r) => (
            <tr key={r.channel}>
              <td className="pr-3 leading-[1.5] text-muted">{r.label}</td>
              {laps.map((l) => {
                const x = positions?.[l.key];
                const v = x === undefined ? null : l.trace.channels[r.channel]?.[nearestIndex(l.trace.x, x)];
                const ok = v !== null && v !== undefined && Number.isFinite(v);
                return (
                  <td key={l.key} className={cx("tabular pl-3 text-right font-mono", ok && r.channel === "delta" ? deltaColor(v) : "text-text")}>
                    {ok ? r.format(v) : "—"}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export type SyncMode = "place" | "time";

const SPEEDS = [0.25, 0.5, 1, 2, 4];

/** Plays the lap: moves the cursor along the first lap at real time (times the chosen speed). */
export function ReplayBar({
  lap,
  hover,
  onHover,
  segments,
  sync,
  onSync,
  comparing,
  onPlaying,
}: {
  lap: ShownLap;
  hover: number | null;
  onHover: (x: number) => void;
  segments: Segment[];
  sync: SyncMode;
  onSync: (m: SyncMode) => void;
  comparing: boolean;
  onPlaying: (playing: boolean) => void;
}) {
  const { x, time } = lap.trace;
  const end = time[time.length - 1] ?? 0;
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState(1);
  const clock = useRef(0);
  const now = hover === null ? 0 : interpolate(x, time, hover);

  // The frame loop reads the latest handlers without restarting.
  const latest = useRef({ onHover, speed });
  useEffect(() => {
    latest.current = { onHover, speed };
  });

  useEffect(() => {
    if (!playing) return;
    let frame = 0;
    let last = performance.now();
    const step = (t: number) => {
      clock.current += (Math.min(t - last, 250) / 1000) * latest.current.speed;
      last = t;
      if (clock.current >= end) {
        latest.current.onHover(x[x.length - 1]);
        setPlaying(false);
        return;
      }
      latest.current.onHover(interpolate(time, x, clock.current));
      frame = requestAnimationFrame(step);
    };
    frame = requestAnimationFrame(step);
    return () => cancelAnimationFrame(frame);
  }, [playing, end, x, time]);

  useEffect(() => onPlaying(playing), [playing, onPlaying]);

  function toggle() {
    clock.current = now >= end - 0.05 ? 0 : now;
    setPlaying((p) => !p);
  }

  function seek(t: number) {
    clock.current = t;
    onHover(interpolate(time, x, t));
  }

  const label = (t: number) => `${Math.floor(t / 60)}:${(t % 60).toFixed(1).padStart(4, "0")}`;
  return (
    <div className="mb-3 flex flex-wrap items-center gap-x-3 gap-y-2 rounded-lg border border-white/[0.06] bg-[rgba(17,17,18,0.7)] px-3 py-2">
      <button
        type="button"
        onClick={toggle}
        disabled={end <= 0}
        aria-label={playing ? "Pausar replay" : "Reproduzir volta"}
        className="inline-flex h-9 w-9 items-center justify-center rounded-lg border border-border-strong text-text hover:bg-surface-2"
      >
        <svg viewBox="0 0 24 24" className="h-4 w-4" fill="currentColor" aria-hidden>
          {playing ? <path d="M6 5h4v14H6zM14 5h4v14h-4z" /> : <path d="M7 4v16l13-8z" />}
        </svg>
      </button>
      <div className="relative min-w-[160px] flex-1">
        <input
          type="range"
          min={0}
          max={end}
          step={0.05}
          value={now}
          onChange={(e) => seek(Number(e.target.value))}
          aria-label="Posição na volta"
          aria-valuetext={label(now)}
          className="w-full accent-[var(--accent)]"
        />
        <div className="pointer-events-none absolute inset-x-0 -bottom-1 h-1" aria-hidden>
          {segments
            .filter((s) => s.kind === "corner")
            .map((s) => (
              <span
                key={s.label}
                className="absolute top-0 h-1 rounded bg-white/20"
                style={{ left: `${(interpolate(x, time, s.from) / (end || 1)) * 100}%`, width: `${((interpolate(x, time, s.to) - interpolate(x, time, s.from)) / (end || 1)) * 100}%` }}
              />
            ))}
        </div>
      </div>
      <span className="tabular font-mono text-xs text-muted">
        {label(now)} / {label(end)}
      </span>
      <label className="flex items-center gap-1 text-xs text-muted">
        <span className="sr-only">Velocidade do replay</span>
        <select value={speed} onChange={(e) => setSpeed(Number(e.target.value))} className="rounded border border-border bg-surface px-1.5 py-1 text-xs text-text">
          {SPEEDS.map((v) => (
            <option key={v} value={v}>
              {v}×
            </option>
          ))}
        </select>
      </label>
      {comparing && (
        <label className="flex items-center gap-1 text-xs text-muted">
          <span>Carros no mesmo</span>
          <select value={sync} onChange={(e) => onSync(e.target.value as SyncMode)} className="rounded border border-border bg-surface px-1.5 py-1 text-xs text-text">
            <option value="place">ponto da pista</option>
            <option value="time">instante</option>
          </select>
        </label>
      )}
    </div>
  );
}

/** Time and figures of each corner and straight, for every shown lap. */
export function SegmentTable({
  laps,
  refKey,
  segments,
  stats,
  toSpeed,
  speedUnit,
  active,
  onSelect,
}: {
  laps: ShownLap[];
  refKey: string;
  segments: Segment[];
  stats: Record<string, SegmentStats[]>;
  toSpeed: (v: number) => number;
  speedUnit: string;
  active?: string;
  onSelect: (s: Segment) => void;
}) {
  const others = laps.filter((l) => l.key !== refKey);
  const ref = laps.find((l) => l.key === refKey);
  const metres = (v: number | null) => (v === null ? "—" : `${Math.round(v)} m`);
  // Where the largest loss of each lap is.
  const worst = new Map(
    others.map((l) => {
      const diffs = segments.map((_, i) => (stats[l.key]?.[i]?.time ?? NaN) - (stats[refKey]?.[i]?.time ?? NaN));
      const max = Math.max(...diffs.filter(Number.isFinite));
      return [l.key, max > 0.005 ? diffs.indexOf(max) : -1];
    }),
  );
  return (
    <div className="max-h-[520px] overflow-auto rounded-xl border border-border">
      <table className="fx-table fx-table-compact w-full whitespace-nowrap text-left">
        <thead className="sticky top-0 z-10 bg-surface">
          <tr>
            <th>Trecho</th>
            {laps.map((l) => (
              <th key={l.key} className="text-right" style={{ color: l.color }}>
                {l.label}
                {laps.length > 1 && l === ref ? " (ref.)" : ""}
              </th>
            ))}
            {others.map((l) => (
              <th key={`d${l.key}`} className="text-right" style={{ color: l.color }}>
                Dif.
              </th>
            ))}
            <th className="text-right" title={`Menor velocidade no trecho (${speedUnit})`}>
              Vel. mín.
            </th>
            <th className="text-right" title="Metros antes do ponto mais lento em que a freada começa">
              Freada
            </th>
            <th className="text-right" title="Metros depois do ponto mais lento em que o acelerador passa de 20% (negativo: antes dele)">
              Aceleração
            </th>
          </tr>
        </thead>
        <tbody>
          {segments.map((s, i) => (
            <tr key={s.label} className={cx("relative", active === s.label && "bg-[rgba(237,237,237,0.06)]")} title="Mostrar este trecho nos gráficos">
              <td>
                {/* The whole row is the button's target. */}
                <button
                  type="button"
                  onClick={() => onSelect(s)}
                  aria-pressed={active === s.label}
                  className={cx("fx-row-link cursor-pointer font-semibold", s.kind === "corner" ? "text-text" : "text-muted")}
                >
                  {s.label}
                </button>
              </td>
              {laps.map((l) => (
                <td key={l.key} className="tabular text-right font-mono text-text">
                  {stats[l.key]?.[i]?.time?.toFixed(3) ?? "—"}
                </td>
              ))}
              {others.map((l) => {
                const a = stats[l.key]?.[i]?.time;
                const b = stats[refKey]?.[i]?.time;
                const d = a == null || b == null ? null : a - b;
                return (
                  <td key={`d${l.key}`} className={cx("tabular text-right font-mono", d === null ? "text-muted" : deltaColor(d), worst.get(l.key) === i && "font-bold")}>
                    {d === null ? "—" : signed(d, 3)}
                  </td>
                );
              })}
              {(["minSpeed", "brakeBefore", "throttleAfter"] as const).map((field) => (
                <td key={field} className="tabular text-right font-mono">
                  {laps.map((l, li) => {
                    const v = stats[l.key]?.[i]?.[field] ?? null;
                    return (
                      <span key={l.key}>
                        {li > 0 && <span className="text-faint"> / </span>}
                        <span style={laps.length > 1 ? { color: l.color } : undefined}>
                          {field === "minSpeed" ? (v === null ? "—" : toSpeed(v).toFixed(0)) : metres(v)}
                        </span>
                      </span>
                    );
                  })}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function SummaryTable({ laps, summaries, toSpeed, speedUnit }: { laps: ShownLap[]; summaries: Record<string, LapSummary>; toSpeed: (v: number) => number; speedUnit: string }) {
  const pct = (v: number | null) => (v === null ? null : `${(v * 100).toFixed(0)}%`);
  const speed = (v: number | null) => (v === null ? null : `${toSpeed(v).toFixed(0)} ${speedUnit}`);
  const rows: [string, (s: LapSummary) => string | null][] = [
    ["Acelerador no fundo", (s) => pct(s.fullThrottle)],
    ["Freando", (s) => pct(s.braking)],
    ["Sem pedal", (s) => pct(s.coasting)],
    ["Trocas de marcha", (s) => s.shifts?.toString() ?? null],
    ["Velocidade máxima", (s) => speed(s.maxSpeed)],
    ["Velocidade mínima", (s) => speed(s.minSpeed)],
  ];
  return (
    <div className="overflow-x-auto">
      <table className="fx-table fx-table-compact w-full whitespace-nowrap text-left">
        {laps.length > 1 && (
          <thead>
            <tr>
              <th aria-label="Indicador" />
              {laps.map((l) => (
                <th key={l.key} className="text-right" style={{ color: l.color }}>
                  {l.label}
                </th>
              ))}
            </tr>
          </thead>
        )}
        <tbody>
          {rows
            .filter(([, f]) => laps.some((l) => summaries[l.key] && f(summaries[l.key]) !== null))
            .map(([name, f]) => (
              <tr key={name}>
                <td className="text-muted">{name}</td>
                {laps.map((l) => (
                  <td key={l.key} className="tabular text-right font-mono text-text">
                    {(summaries[l.key] && f(summaries[l.key])) ?? "—"}
                  </td>
                ))}
              </tr>
            ))}
        </tbody>
      </table>
    </div>
  );
}

export function InsightList({ insights, where, onSelect }: { insights: Insight[]; where: (e: InsightEvent) => string; onSelect: (e: InsightEvent) => void }) {
  if (insights.length === 0) return <p className="text-sm text-muted">Nenhuma observação nesta volta com os dados que o jogo envia.</p>;
  return (
    <ul className="space-y-3">
      {insights.map((i) => (
        <li key={i.id} className="rounded-lg border border-white/[0.06] bg-[rgba(17,17,18,0.7)] px-4 py-3">
          <p className="flex flex-wrap items-center gap-x-2 gap-y-1 text-sm">
            <span className={cx("h-2 w-2 rounded-full", i.level === "attention" ? "bg-warning" : "bg-brand")} aria-hidden />
            <span className="font-semibold text-text">{i.title}</span>
            <span className="text-muted">{i.detail}</span>
            {i.level === "attention" && <span className="sr-only">(atenção)</span>}
          </p>
          <p className="mt-1 text-xs leading-[1.5] text-faint">{i.note}</p>
          {i.events.length > 0 && (
            <div className="mt-2 flex flex-wrap gap-1.5">
              {i.events.map((e) => (
                <button
                  key={`${e.from}-${e.to}`}
                  type="button"
                  onClick={() => onSelect(e)}
                  title="Mostrar nos gráficos"
                  className="rounded-md border border-border-strong px-2 py-1 text-xs text-muted hover:bg-surface-2 hover:text-text"
                >
                  {where(e)}
                </button>
              ))}
            </div>
          )}
        </li>
      ))}
    </ul>
  );
}

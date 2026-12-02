"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { interpolate } from "@/lib/lap-analysis";
import type { CornerReport, Spread } from "@/lib/corner-analysis";
import { nearestIndex, type LapTrace } from "@/lib/lap-trace";
import { cx } from "./ui";

export type CornerLap = { key: string; number: number; label: string; trace: LapTrace };

const HIGHLIGHT = "var(--series-2)";
const REFERENCE = "var(--series-1)";
const OTHERS = "rgba(237,237,237,0.28)";

const num = (v: number, decimals: number) => v.toFixed(decimals).replace(".", ",");
const signed = (v: number, decimals: number) => {
  const text = num(Math.abs(v), decimals);
  return Number(text.replace(",", ".")) === 0 ? text : `${v > 0 ? "+" : "−"}${text}`;
};

/** Colour from grey to amber to red, by the share of the largest value. */
export function heat(share: number): string {
  const s = Math.min(1, Math.max(0, share));
  return s < 0.5 ? `color-mix(in srgb, #f5a524 ${Math.round(s * 200)}%, #5b5b62)` : `color-mix(in srgb, var(--danger) ${Math.round((s - 0.5) * 200)}%, #f5a524)`;
}

// ---------------------------------------------------------------- table

type Column = { id: string; title: string; hint: string; value: (i: number) => number | null; format: (v: number) => string; heat?: boolean };

/** One row per corner; click to open it, click on a heading to order by it. */
export function CornerTable({
  report,
  active,
  onSelect,
  toSpeed,
  speedUnit,
}: {
  report: CornerReport;
  active: number;
  onSelect: (zone: number) => void;
  toSpeed: (v: number) => number;
  speedUnit: string;
}) {
  const [sort, setSort] = useState<string | null>(null);
  const s = report.summary;
  const sd = (x: Spread | null) => x?.sd ?? null;
  const columns: Column[] = [
    { id: "best", title: "Melhor", hint: "Sua passagem mais rápida (s)", value: (i) => s[i].time?.min ?? null, format: (v) => num(v, 3) },
    { id: "mean", title: "Média", hint: "Tempo médio das voltas (s)", value: (i) => s[i].time?.mean ?? null, format: (v) => num(v, 3) },
    { id: "loss", title: "Perda média", hint: "Média menos a sua melhor passagem: quanto fica nesta curva por volta (s)", value: (i) => s[i].loss, format: (v) => `+${num(v, 3)}`, heat: true },
    { id: "time", title: "Variação", hint: "Desvio padrão do tempo (s)", value: (i) => sd(s[i].time), format: (v) => `±${num(v, 2)}`, heat: true },
    { id: "brake", title: "Frenagem", hint: "Desvio padrão do ponto onde começa a frear (m)", value: (i) => sd(s[i].brakeAt), format: (v) => `±${num(v, 1)} m`, heat: true },
    { id: "speed", title: "Vel. mín.", hint: `Velocidade mínima média e desvio padrão (${speedUnit})`, value: (i) => sd(s[i].minSpeed), format: (v) => `±${num(toSpeed(v), 1)}`, heat: true },
    { id: "throttle", title: "Retomada", hint: "Desvio padrão do ponto onde o acelerador passa de 20% (m)", value: (i) => sd(s[i].throttleAt), format: (v) => `±${num(v, 1)} m`, heat: true },
    { id: "line", title: "Linha", hint: "Desvio padrão lateral médio do traçado dentro da curva (m)", value: (i) => s[i].line?.mean ?? null, format: (v) => `±${num(v, 2)} m`, heat: true },
  ];
  const shown = columns.filter((c) => s.some((_, i) => c.value(i) !== null));
  const largest = new Map(shown.map((c) => [c.id, Math.max(...s.map((_, i) => c.value(i) ?? 0))]));
  const order = report.zones.map((_, i) => i);
  const by = shown.find((c) => c.id === sort);
  if (by) order.sort((a, b) => (by.value(b) ?? -1) - (by.value(a) ?? -1));

  return (
    <div className="overflow-x-auto rounded-xl border border-border">
      <table className="fx-table fx-table-compact w-full whitespace-nowrap text-left">
        <thead>
          <tr>
            <th>
              <button type="button" onClick={() => setSort(null)} className={cx(!by && "text-text")} title="Na ordem da pista">
                Curva
              </button>
            </th>
            {shown.map((c) => (
              <th key={c.id} className="text-right" aria-sort={by?.id === c.id ? "descending" : undefined}>
                <button type="button" onClick={() => setSort(sort === c.id ? null : c.id)} title={`${c.hint}. Clique para ordenar.`} className={cx(by?.id === c.id && "text-text")}>
                  {c.title}
                  {by?.id === c.id && " ↓"}
                </button>
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {order.map((i) => (
            <tr key={report.zones[i].label} className={cx("relative", active === i && "bg-[rgba(237,237,237,0.06)]")}>
              <td>
                <button type="button" onClick={() => onSelect(i)} className="fx-row-link cursor-pointer font-semibold text-text" aria-pressed={active === i}>
                  {report.zones[i].label}
                </button>
              </td>
              {shown.map((c) => {
                const v = c.value(i);
                const max = largest.get(c.id) ?? 0;
                return (
                  <td key={c.id} className="tabular text-right font-mono">
                    {v === null ? (
                      <span className="text-muted">—</span>
                    ) : (
                      <span className="inline-flex items-center justify-end gap-2">
                        {c.id === "speed" && s[i].minSpeed && <span className="text-muted">{num(toSpeed(s[i].minSpeed!.mean), 0)}</span>}
                        <span className="text-text">{c.format(v)}</span>
                        {c.heat && <span className="h-3 w-1 rounded-full" style={{ background: heat(max > 0 ? v / max : 0) }} aria-hidden />}
                      </span>
                    )}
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

// ---------------------------------------------------------------- map

export type CornerMapMode = "loss" | "time" | "line";
const MODES: { id: CornerMapMode; label: string }[] = [
  { id: "loss", label: "Perda média" },
  { id: "time", label: "Variação de tempo" },
  { id: "line", label: "Variação da linha" },
];

type Point = { x: number; a: number; b: number };

function pointsOf(trace: LapTrace, xs: ArrayLike<number>, from: number, to: number, step: number): Point[] {
  const p = trace.path;
  if (!p) return [];
  const out: Point[] = [];
  let last = -Infinity;
  for (let i = 0; i < xs.length; i++) {
    if (xs[i] < from || xs[i] > to || xs[i] - last < step) continue;
    const a = p.a[i];
    const b = p.b[i];
    if (a === null || b === null || !Number.isFinite(a) || !Number.isFinite(b)) continue;
    out.push({ x: xs[i], a, b });
    last = xs[i];
  }
  return out;
}

const pathOf = (pts: Point[]) => pts.map((p, i) => `${i === 0 ? "M" : "L"}${p.a.toFixed(2)} ${p.b.toFixed(2)}`).join("");

/** Box around the points, square, with room on every side. */
function viewBoxOf(pts: Point[], room: number): { x: number; y: number; size: number } {
  const a = pts.map((p) => p.a);
  const b = pts.map((p) => p.b);
  const [a0, a1, b0, b1] = [Math.min(...a), Math.max(...a), Math.min(...b), Math.max(...b)];
  const size = Math.max(a1 - a0, b1 - b0, 1) * (1 + 2 * room);
  return { x: (a0 + a1) / 2 - size / 2, y: (b0 + b1) / 2 - size / 2, size };
}

/** The whole track, each corner coloured by what is chosen. Click a corner to open it. */
export function CornerMap({ report, reference, active, onSelect }: { report: CornerReport; reference: LapTrace; active: number; onSelect: (zone: number) => void }) {
  const [wanted, setMode] = useState<CornerMapMode>("loss");
  const modes = MODES.filter((m) => (m.id === "line" ? report.line !== null : report.summary.some((s) => (m.id === "loss" ? s.loss : s.time?.sd) != null)));
  const mode = modes.some((m) => m.id === wanted) ? wanted : (modes[0]?.id ?? "loss");
  const all = useMemo(() => pointsOf(reference, reference.x, 0, Infinity, 4), [reference]);
  if (all.length < 2) return <p className="rounded-xl border border-border p-6 text-center text-sm text-muted">Este jogo não envia a posição do carro: não há mapa nem variação da linha.</p>;

  const box = viewBoxOf(all, 0.08);
  const unit = box.size / 1000;
  const valueOf = (i: number) => (mode === "loss" ? report.summary[i].loss : mode === "time" ? (report.summary[i].time?.sd ?? null) : (report.summary[i].line?.max ?? null));
  const largest = Math.max(...report.zones.map((_, i) => valueOf(i) ?? 0));
  const lineMax = report.line ? report.line.sd.reduce((m, v) => (Number.isFinite(v) ? Math.max(m, v) : m), 0) : 0;
  const unitLabel = mode === "line" ? " m" : " s";

  return (
    <div>
      <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
        <select value={mode} onChange={(e) => setMode(e.target.value as CornerMapMode)} aria-label="O que o mapa mostra" className="min-h-9 rounded-[10px] border border-border-strong bg-surface-2 px-2 text-sm text-text">
          {modes.map((m) => (
            <option key={m.id} value={m.id}>
              {m.label}
            </option>
          ))}
        </select>
        <span className="flex items-center gap-2 text-xs text-muted">
          0
          <span className="h-2 w-24 rounded-full" style={{ background: `linear-gradient(90deg, ${heat(0)}, ${heat(0.5)}, ${heat(1)})` }} aria-hidden />
          {num(mode === "line" ? lineMax : largest, 2)}
          {unitLabel}
        </span>
      </div>
      <svg viewBox={`${box.x} ${box.y} ${box.size} ${box.size}`} className="max-h-[460px] w-full rounded-xl border border-border bg-bg-elevated" role="img" aria-label="Mapa da pista com as curvas coloridas">
        <path d={pathOf(all)} fill="none" stroke="#3a3a3f" strokeWidth={6} vectorEffect="non-scaling-stroke" strokeLinejoin="round" />
        {mode === "line" && report.line
          ? all.slice(1).map((p, i) => {
              const v = report.line!.sd[Math.round(p.x / report.line!.step)];
              if (!Number.isFinite(v)) return null;
              return <path key={p.x} d={pathOf([all[i], p])} stroke={heat(lineMax > 0 ? v / lineMax : 0)} strokeWidth={5} vectorEffect="non-scaling-stroke" strokeLinecap="round" />;
            })
          : report.zones.map((z, i) => {
              const v = valueOf(i);
              const pts = all.filter((p) => p.x >= z.corner.from && p.x <= z.corner.to);
              if (v === null || pts.length < 2) return null;
              return <path key={z.label} d={pathOf(pts)} fill="none" stroke={heat(largest > 0 ? v / largest : 0)} strokeWidth={5} vectorEffect="non-scaling-stroke" strokeLinecap="round" strokeLinejoin="round" />;
            })}
        {report.zones.map((z, i) => {
          const mid = all.reduce((best, p) => (Math.abs(p.x - (z.corner.from + z.corner.to) / 2) < Math.abs(best.x - (z.corner.from + z.corner.to) / 2) ? p : best), all[0]);
          const v = valueOf(i);
          return (
            <g key={z.label} onClick={() => onSelect(i)} className="cursor-pointer">
              <title>{`${z.label}${v === null ? "" : `: ${num(v, 2)}${unitLabel}`}`}</title>
              <circle cx={mid.a} cy={mid.b} r={24 * unit} fill={active === i ? "#ededed" : "#19191b"} stroke={active === i ? "#ededed" : "var(--text-faint)"} strokeWidth={2 * unit} />
              <text x={mid.a} y={mid.b} fontSize={22 * unit} fontWeight={600} textAnchor="middle" dominantBaseline="central" fill={active === i ? "#111" : "#ededed"}>
                {z.label}
              </text>
            </g>
          );
        })}
      </svg>
    </div>
  );
}

// ---------------------------------------------------------------- one corner

/** The part of each lap drawn for one corner: from just before the first braking to just after the last pick-up. */
function linesOf(report: CornerReport, laps: CornerLap[], zone: number): Point[][] {
  const z = report.zones[zone];
  const marks = report.figures.flatMap((f) => [f[zone].brakeAt, f[zone].fullAt ?? f[zone].throttleAt]).filter((v): v is number => v !== null);
  const from = Math.min(z.corner.from, ...marks) - 20;
  const to = Math.max(z.corner.to, ...marks.filter((m) => m < z.to)) + 20;
  return laps.map((l, i) => pointsOf(l.trace, report.aligned[i], from, to, 1));
}

/** Lines of every lap through one corner, with where each one brakes and picks up the throttle. */
export function CornerLines({ report, laps, refIndex, zone, selected, hover }: { report: CornerReport; laps: CornerLap[]; refIndex: number; zone: number; selected: string | null; hover: number | null }) {
  const lines = useMemo(() => linesOf(report, laps, zone), [report, laps, zone]);
  const ref = lines[refIndex];
  if (ref.length < 2) return null;
  const box = viewBoxOf(ref, 0.12);
  const unit = box.size / 1000;
  // Reference last but one, chosen lap on top.
  const order = laps.map((_, i) => i).sort((a, b) => rank(a) - rank(b));
  function rank(i: number) {
    return laps[i].key === selected ? 2 : i === refIndex ? 1 : 0;
  }
  const color = (i: number) => (laps[i].key === selected ? HIGHLIGHT : i === refIndex ? REFERENCE : OTHERS);
  const at = (i: number, x: number | null): Point | null => {
    if (x === null || lines[i].length === 0) return null;
    const p = lines[i][nearestIndex(lines[i].map((q) => q.x), x)];
    return p ?? null;
  };
  return (
    <svg viewBox={`${box.x} ${box.y} ${box.size} ${box.size}`} className="max-h-[420px] w-full rounded-xl border border-border bg-bg-elevated" role="img" aria-label={`Linhas das voltas na ${report.zones[zone].label}`}>
      {order.map((i) => (
        <path key={laps[i].key} d={pathOf(lines[i])} fill="none" stroke={color(i)} strokeWidth={rank(i) ? 2 : 1.2} vectorEffect="non-scaling-stroke" strokeLinejoin="round" />
      ))}
      {order.map((i) => {
        const b = at(i, report.figures[i][zone].brakeAt);
        const t = at(i, report.figures[i][zone].throttleAt);
        const r = (rank(i) ? 9 : 5) * unit;
        return (
          <g key={laps[i].key} opacity={rank(i) ? 1 : 0.6}>
            {b && <circle cx={b.a} cy={b.b} r={r} fill="var(--danger)" />}
            {t && <circle cx={t.a} cy={t.b} r={r} fill="#4cc38a" />}
          </g>
        );
      })}
      {hover !== null &&
        order.filter((i) => rank(i) > 0).map((i) => {
          const p = at(i, hover);
          return p && <circle key={laps[i].key} cx={p.a} cy={p.b} r={11 * unit} fill={color(i)} stroke="#fff" strokeWidth={2 * unit} />;
        })}
    </svg>
  );
}

const CHANNELS = [
  { id: "speed", title: "Velocidade" },
  { id: "brake", title: "Freio (%)" },
  { id: "throttle", title: "Acelerador (%)" },
] as const;

const H = 110;

/** Values and drawing of each channel of every lap, between two places of the track. */
function drawChannels(report: CornerReport, laps: CornerLap[], from: number, to: number, width: number, toSpeed: (v: number) => number) {
  return CHANNELS.filter((c) => laps.some((l) => l.trace.channels[c.id])).map((c) => {
    const xs: number[][] = [];
    const ys: number[][] = [];
    laps.forEach((l, i) => {
      const values = l.trace.channels[c.id] ?? [];
      const at = report.aligned[i];
      const x: number[] = [];
      const y: number[] = [];
      for (let k = 0; k < at.length; k++) {
        const v = values[k];
        if (at[k] < from - 5 || at[k] > to + 5 || v === null || v === undefined || !Number.isFinite(v)) continue;
        x.push(at[k]);
        y.push(c.id === "speed" ? toSpeed(v) : v);
      }
      xs.push(x);
      ys.push(y);
    });
    const all = ys.flat();
    const lo = c.id === "speed" && all.length ? all.reduce((a, b) => Math.min(a, b)) - 4 : -3;
    const hi = c.id === "speed" && all.length ? all.reduce((a, b) => Math.max(a, b)) + 4 : 103;
    const px = (x: number) => ((x - from) / Math.max(1, to - from)) * width;
    const py = (v: number) => H - 4 - ((v - lo) / Math.max(1, hi - lo)) * (H - 8);
    const paths = xs.map((x, i) => x.map((v, k) => `${k === 0 ? "M" : "L"}${px(v).toFixed(1)} ${py(ys[i][k]).toFixed(1)}`).join(""));
    return { ...c, xs, ys, paths };
  });
}

/** Speed and pedals of every lap through one corner, at the same place of the track. */
export function CornerCharts({
  report,
  laps,
  refIndex,
  zone,
  selected,
  hover,
  onHover,
  toSpeed,
  speedUnit,
}: {
  report: CornerReport;
  laps: CornerLap[];
  refIndex: number;
  zone: number;
  selected: string | null;
  hover: number | null;
  onHover: (x: number | null) => void;
  toSpeed: (v: number) => number;
  speedUnit: string;
}) {
  const ref = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(0);
  useEffect(() => {
    if (!ref.current) return;
    const ro = new ResizeObserver(([e]) => setWidth(Math.floor(e.contentRect.width)));
    ro.observe(ref.current);
    return () => ro.disconnect();
  }, []);
  const z = report.zones[zone];
  const first = Math.min(z.from, ...report.figures.map((f) => f[zone].brakeAt ?? z.from));
  // The exit of a corner before a long straight does not need the whole straight.
  const lastMark = Math.max(z.corner.to, ...report.figures.map((f) => f[zone].fullAt ?? f[zone].throttleAt ?? z.corner.to));
  const firstMark = Math.min(z.corner.from, ...report.figures.map((f) => f[zone].brakeAt ?? z.corner.from));
  const from = Math.max(first, firstMark - 120);
  const to = Math.min(z.to, lastMark + 150);
  const px = (x: number) => ((x - from) / Math.max(1, to - from)) * width;
  const rank = (i: number) => (laps[i].key === selected ? 2 : i === refIndex ? 1 : 0);
  const order = laps.map((_, i) => i).sort((a, b) => rank(a) - rank(b));
  const color = (i: number) => (rank(i) === 2 ? HIGHLIGHT : rank(i) === 1 ? REFERENCE : OTHERS);
  const drawn = useMemo(() => drawChannels(report, laps, from, to, width, toSpeed), [report, laps, from, to, width, toSpeed]);

  return (
    <div
      ref={ref}
      className="space-y-2"
      onMouseMove={(e) => {
        const r = ref.current!.getBoundingClientRect();
        onHover(from + Math.min(1, Math.max(0, (e.clientX - r.left) / Math.max(1, r.width))) * (to - from));
      }}
      onMouseLeave={() => onHover(null)}
    >
      {width > 0 &&
        drawn.map((c) => {
          const readout = order.filter((i) => rank(i) > 0).reverse();
          return (
            <div key={c.id} className="overflow-hidden rounded-lg border border-white/[0.06] bg-[rgba(17,17,18,0.7)]">
              <div className="flex flex-wrap items-center justify-between gap-2 px-3 py-1.5 text-xs text-muted">
                <span className="font-semibold">{c.id === "speed" ? `${c.title} (${speedUnit})` : c.title}</span>
                <span className="tabular flex gap-3 font-mono">
                  {hover !== null &&
                    readout.map((i) => {
                      const v = c.xs[i].length ? interpolate(c.xs[i], c.ys[i], hover) : NaN;
                      return (
                        <span key={laps[i].key} style={{ color: color(i) }}>
                          {Number.isFinite(v) ? num(v, 0) : "—"}
                        </span>
                      );
                    })}
                </span>
              </div>
              <svg width={width} height={H} aria-hidden>
                <rect x={px(z.corner.from)} width={Math.max(0, px(z.corner.to) - px(z.corner.from))} y={0} height={H} fill="rgba(237,237,237,0.035)" />
                {order.map((i) => (
                  <path
                    key={laps[i].key}
                    d={c.paths[i]}
                    fill="none"
                    stroke={color(i)}
                    strokeWidth={rank(i) ? 1.7 : 1}
                    strokeLinejoin="round"
                  />
                ))}
                {hover !== null && hover >= from && hover <= to && <line x1={px(hover)} x2={px(hover)} y1={0} y2={H} stroke="rgba(255,255,255,0.6)" />}
              </svg>
            </div>
          );
        })}
      <p className="text-xs text-faint">Faixa clara: a curva. Todas as voltas aparecem no mesmo lugar da pista.</p>
    </div>
  );
}

/** What each lap did in one corner. Places are relative to the reference lap: negative is earlier. */
export function CornerLapTable({
  report,
  laps,
  refIndex,
  zone,
  selected,
  onSelect,
  toSpeed,
  speedUnit,
}: {
  report: CornerReport;
  laps: CornerLap[];
  refIndex: number;
  zone: number;
  selected: string | null;
  onSelect: (key: string | null) => void;
  toSpeed: (v: number) => number;
  speedUnit: string;
}) {
  const ref = report.figures[refIndex][zone];
  const best = report.summary[zone].time?.min ?? null;
  const order = laps.map((_, i) => i).sort((a, b) => (report.figures[a][zone].time ?? Infinity) - (report.figures[b][zone].time ?? Infinity));
  const place = (v: number | null, r: number | null, isRef: boolean) => (v === null ? "—" : r === null ? "—" : isRef ? "ref." : `${signed(v - r, 1)} m`);
  return (
    <div className="max-h-[420px] overflow-auto rounded-xl border border-border">
      <table className="fx-table fx-table-compact w-full whitespace-nowrap text-left">
        <thead className="sticky top-0 z-10 bg-surface">
          <tr>
            <th>Volta</th>
            <th className="text-right">Tempo</th>
            <th className="text-right" title="Diferença para a passagem mais rápida">
              Dif.
            </th>
            <th className="text-right" title="Onde começa a frear, em relação à volta de referência (negativo: antes)">
              Frenagem
            </th>
            <th className="text-right" title="Maior pressão de freio">
              Pico
            </th>
            <th className="text-right" title={speedUnit}>
              Vel. mín.
            </th>
            <th className="text-right" title="Onde o acelerador passa de 20%, em relação à volta de referência (negativo: antes)">
              Retomada
            </th>
            <th className="text-right" title="Onde o acelerador chega a 95%, em relação à volta de referência (negativo: antes)">
              Pleno
            </th>
          </tr>
        </thead>
        <tbody>
          {order.map((i) => {
            const f = report.figures[i][zone];
            const isRef = i === refIndex;
            const chosen = laps[i].key === selected;
            return (
              <tr key={laps[i].key} onClick={() => onSelect(chosen ? null : laps[i].key)} className={cx("cursor-pointer", chosen && "bg-[rgba(237,237,237,0.06)]")}>
                <td>
                  <button type="button" aria-pressed={chosen} className="font-semibold" style={{ color: chosen ? HIGHLIGHT : isRef ? REFERENCE : "var(--text)" }}>
                    #{laps[i].number}
                    {isRef && " (ref.)"}
                  </button>
                </td>
                <td className="tabular text-right font-mono text-text">{f.time === null ? "—" : num(f.time, 3)}</td>
                <td className="tabular text-right font-mono text-muted">{f.time === null || best === null ? "—" : f.time - best < 0.0005 ? "melhor" : `+${num(f.time - best, 3)}`}</td>
                <td className="tabular text-right font-mono text-text">{place(f.brakeAt, ref.brakeAt, isRef)}</td>
                <td className="tabular text-right font-mono text-text">{f.brakePeak === null ? "—" : `${num(f.brakePeak, 0)}%`}</td>
                <td className="tabular text-right font-mono text-text">{f.minSpeed === null ? "—" : num(toSpeed(f.minSpeed), 0)}</td>
                <td className="tabular text-right font-mono text-text">{place(f.throttleAt, ref.throttleAt, isRef)}</td>
                <td className="tabular text-right font-mono text-text">{place(f.fullAt, ref.fullAt, isRef)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

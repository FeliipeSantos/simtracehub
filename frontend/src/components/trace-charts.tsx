"use client";

import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { nearestIndex, type ChannelId, type LapTrace } from "@/lib/lap-trace";
import { cx } from "./ui";

/** A lap drawn in the charts: its data, color and the label used in legends (the lap time). */
export type ShownLap = { key: string; label: string; color: string; trace: LapTrace };

export type ChartSeries = {
  channel: ChannelId;
  /** Short name in the legend line (e.g. "Thr", "Brk"). */
  name: string;
  unit: string;
  dashed?: boolean;
  decimals?: number;
  /** Fixed color (tyres); otherwise the lap color. */
  color?: string;
  /** Fixed scale; otherwise min/max of the visible data. */
  domain?: [number, number];
  /** Value transform (e.g. km/h → mph). */
  map?: (v: number) => number;
  /** Series with the same group share one scale (e.g. the four tyres). */
  scaleGroup?: string;
  /** Smallest visible range of the scale, so near-constant values are not blown up (e.g. 20 °C for tyres). */
  minSpan?: number;
};

export type Domain = [number, number];

const DEFAULT_HEIGHT = 110;

/** Element width, kept current with a ResizeObserver. */
function useWidth<T extends HTMLElement>() {
  const ref = useRef<T>(null);
  const [width, setWidth] = useState(0);
  useEffect(() => {
    const el = ref.current;
    if (!el) return;
    const ro = new ResizeObserver(([entry]) => setWidth(Math.floor(entry.contentRect.width)));
    ro.observe(el);
    return () => ro.disconnect();
  }, []);
  return [ref, width] as const;
}

const fmt = (v: number | null | undefined, decimals = 0) =>
  v === null || v === undefined || !Number.isFinite(v) ? null : v.toFixed(decimals);

/**
 * One telemetry chart in the lap view. All charts share the x domain (zoom) and the cursor position (hover),
 * so moving over one moves the cursor everywhere, including the track map.
 */
export function TraceChart({
  title,
  legend,
  laps,
  series,
  domain,
  hover,
  onZoom,
  extra,
  legendLayout = "inline",
  height: HEIGHT = DEFAULT_HEIGHT,
}: {
  title: string;
  legend?: ReactNode;
  laps: ShownLap[];
  series: ChartSeries[];
  domain: Domain;
  hover: number | null;
  onZoom: (d: Domain | null) => void;
  extra?: ReactNode;
  /** "inline": one line per lap; "grouped": lap header, then one entry per series with its color chip (tyres). */
  legendLayout?: "inline" | "grouped";
  /** Plot height in px (110 by default; steering 90, tyres 100). */
  height?: number;
}) {
  const [ref, width] = useWidth<HTMLDivElement>();
  const [drag, setDrag] = useState<{ from: number; to: number } | null>(null);
  const [x0, x1] = domain;
  const fromPx = (px: number) => x0 + (px / Math.max(1, width)) * (x1 - x0 || 1);

  // The lap view builds the series as a new array on every render; their content only changes with the chart set or
  // the units, so this key keeps the work below from running again on every cursor move.
  const seriesKey = series
    .map((s) => [s.channel, s.unit, s.color, s.dashed, s.domain?.join(","), s.scaleGroup, s.minSpan, !!s.map].join(":"))
    .join("|");
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const stableSeries = useMemo(() => series, [seriesKey]);

  // Extents, scales and line paths depend on the data, the zoom and the width, not on the cursor.
  const drawn = useMemo(() => {
    const span = x1 - x0 || 1;
    const toPx = (x: number) => ((x - x0) / span) * width;

    // Min/max of each lap and series in the visible part (also shown in the legend).
    const extents: Extent[][] = laps.map((lap) =>
      stableSeries.map((s) => {
        let min = Infinity;
        let max = -Infinity;
        const ys = lap.trace.channels[s.channel];
        const xs = lap.trace.x;
        if (ys) {
          for (let i = 0; i < xs.length; i++) {
            if (xs[i] < x0 || xs[i] > x1) continue;
            const raw = ys[i];
            if (raw === null || raw === undefined || !Number.isFinite(raw)) continue;
            const v = s.map ? s.map(raw) : raw;
            if (v < min) min = v;
            if (v > max) max = v;
          }
        }
        return { min: Number.isFinite(min) ? min : null, max: Number.isFinite(max) ? max : null };
      }),
    );

    // Scale per series (or per scale group), shared by all laps, from the visible part.
    const ranges = stableSeries.map((_, si) => {
      let min = Infinity;
      let max = -Infinity;
      for (const e of extents) {
        const { min: lo, max: hi } = e[si];
        if (lo !== null && lo < min) min = lo;
        if (hi !== null && hi > max) max = hi;
      }
      return [min, max] as Domain;
    });
    const scales = stableSeries.map((s, i) => {
      if (s.domain) return s.domain;
      let [min, max] = ranges[i];
      if (s.scaleGroup) {
        stableSeries.forEach((o, j) => {
          if (o.scaleGroup !== s.scaleGroup) return;
          min = Math.min(min, ranges[j][0]);
          max = Math.max(max, ranges[j][1]);
        });
      }
      if (!Number.isFinite(min)) return [0, 1] as Domain;
      const spanY = Math.max(max - min, s.minSpan ?? 0, 2);
      const mid = (min + max) / 2;
      const pad = spanY * 0.08;
      return [mid - spanY / 2 - pad, mid + spanY / 2 + pad] as Domain;
    });

    function pathFor(lap: ShownLap, s: ChartSeries, scale: Domain) {
      const ys = lap.trace.channels[s.channel];
      if (!ys || width === 0) return "";
      const xs = lap.trace.x;
      const from = Math.max(0, nearestIndex(xs, x0) - 1);
      const to = Math.min(xs.length - 1, nearestIndex(xs, x1) + 1);
      const stride = Math.max(1, Math.floor((to - from) / (width * 2)));
      const [lo, hi] = scale;
      let d = "";
      let pen = false;
      for (let i = from; i <= to; i += stride) {
        const raw = ys[i];
        if (raw === null || raw === undefined || !Number.isFinite(raw)) {
          pen = false;
          continue;
        }
        const v = s.map ? s.map(raw) : raw;
        const px = toPx(xs[i]).toFixed(1);
        const py = (HEIGHT - 4 - ((v - lo) / (hi - lo)) * (HEIGHT - 8)).toFixed(1);
        d += `${pen ? "L" : "M"}${px} ${py}`;
        pen = true;
      }
      return d;
    }

    return { extents, paths: laps.map((lap) => stableSeries.map((s, si) => pathFor(lap, s, scales[si]))) };
  }, [laps, stableSeries, x0, x1, width, HEIGHT]);

  function localX(e: React.MouseEvent) {
    const rect = (e.currentTarget as HTMLElement).getBoundingClientRect();
    return Math.min(Math.max(0, e.clientX - rect.left), rect.width);
  }

  return (
    <div className="mb-[9px] overflow-hidden rounded-lg border border-white/[0.06] bg-[rgba(17,17,18,0.7)] last:mb-0">
      <div className="flex min-h-[31px] flex-wrap items-center justify-between gap-2 bg-white/[0.02] px-3 py-[5.6px]">
        <p className="text-[0.74rem] leading-[1.6] font-semibold text-muted">{title}</p>
        {legend && <div className="flex items-center gap-1 text-[0.68rem] font-semibold text-muted">{legend}</div>}
      </div>
      <div
        ref={ref}
        data-plot
        className="relative cursor-crosshair select-none"
        style={{ height: HEIGHT }}
        onMouseMove={(e) => {
          if (drag) setDrag({ ...drag, to: localX(e) });
        }}
        onMouseLeave={() => setDrag(null)}
        onMouseDown={(e) => {
          if (e.button !== 0) return;
          const px = localX(e);
          setDrag({ from: px, to: px });
        }}
        onMouseUp={(e) => {
          if (drag) {
            const to = localX(e);
            if (Math.abs(to - drag.from) > 6) onZoom([fromPx(Math.min(drag.from, to)), fromPx(Math.max(drag.from, to))]);
          }
          setDrag(null);
        }}
        onDoubleClick={() => onZoom(null)}
      >
        {width > 0 && (
          <svg width={width} height={HEIGHT} className="absolute inset-0" aria-hidden>
            {[0.25, 0.5, 0.75].map((f) => (
              <line key={`v${f}`} x1={width * f} x2={width * f} y1={0} y2={HEIGHT} stroke="rgba(255,255,255,0.05)" />
            ))}
            {[1 / 3, 2 / 3].map((f) => (
              <line key={`h${f}`} x1={0} x2={width} y1={HEIGHT * f} y2={HEIGHT * f} stroke="rgba(255,255,255,0.05)" />
            ))}
            {laps.map((lap, li) =>
              series.map((s, si) => (
                <path
                  key={`${lap.key}-${s.channel}`}
                  d={drawn.paths[li][si]}
                  fill="none"
                  stroke={s.color ?? lap.color}
                  strokeOpacity={1}
                  strokeWidth={li === 0 ? 1.6 : 1.3}
                  strokeDasharray={s.dashed || (s.color && li > 0) ? "4 3" : undefined}
                  strokeLinejoin="round"
                />
              )),
            )}
            {drag && Math.abs(drag.to - drag.from) > 2 && (
              <rect
                x={Math.min(drag.from, drag.to)}
                width={Math.abs(drag.to - drag.from)}
                y={0}
                height={HEIGHT}
                fill="rgba(255,255,255,0.08)"
                stroke="rgba(255,255,255,0.3)"
              />
            )}
          </svg>
        )}
      </div>
      <div className="space-y-1 border-t border-white/5 bg-[rgba(30,30,31,0.95)] px-[13.6px] py-[6.4px]">
        {laps.map((lap, li) =>
          legendLayout === "grouped" ? (
            <GroupedLegend key={lap.key} lap={lap} series={series} extents={drawn.extents[li]} hover={hover} />
          ) : (
            <LegendRow key={lap.key} lap={lap} series={series} extents={drawn.extents[li]} hover={hover} />
          ),
        )}
        {extra}
      </div>
    </div>
  );
}

/**
 * Wraps the charts of the lap view: one cursor line crosses every chart (titles and legends included) and the
 * cursor follows the mouse anywhere inside the stack, so it does not vanish between charts.
 */
export function ChartStack({
  domain,
  hover,
  onHover,
  children,
}: {
  domain: Domain;
  hover: number | null;
  onHover: (x: number | null) => void;
  children: ReactNode;
}) {
  const ref = useRef<HTMLDivElement>(null);
  const [plot, setPlot] = useState<{ left: number; width: number } | null>(null);

  // Keep the plot geometry current (also needed when the cursor comes from the track map).
  useEffect(() => {
    const wrap = ref.current;
    if (!wrap) return;
    const ro = new ResizeObserver(() => {
      const box = plotBox();
      setPlot(box ? { left: box.left, width: box.width } : null);
    });
    ro.observe(wrap);
    return () => ro.disconnect();
  }, []);

  function plotBox() {
    const wrap = ref.current;
    const first = wrap?.querySelector<HTMLElement>("[data-plot]");
    if (!wrap || !first) return null;
    const a = wrap.getBoundingClientRect();
    const b = first.getBoundingClientRect();
    return { left: b.left - a.left, width: b.width, absLeft: b.left };
  }

  const [x0, x1] = domain;
  const hoverPx = plot && hover !== null && hover >= x0 && hover <= x1 ? plot.left + ((hover - x0) / (x1 - x0 || 1)) * plot.width : null;

  return (
    <div
      ref={ref}
      className="relative space-y-3"
      onMouseMove={(e) => {
        const box = plotBox();
        if (!box || box.width <= 0) return;
        const px = Math.min(Math.max(0, e.clientX - box.absLeft), box.width);
        onHover(x0 + (px / box.width) * (x1 - x0));
      }}
      onMouseLeave={() => onHover(null)}
    >
      {children}
      {hoverPx !== null && (
        <div className="pointer-events-none absolute bottom-0 top-0 z-10 w-px bg-white/60" style={{ left: hoverPx }} aria-hidden />
      )}
    </div>
  );
}

/** Min and max of one lap and series in the visible part. */
type Extent = { min: number | null; max: number | null };

/** Value of one lap and series at the cursor. */
function valueAt(lap: ShownLap, s: ChartSeries, hover: number | null) {
  const idx = hover !== null ? nearestIndex(lap.trace.x, hover) : -1;
  const raw = idx >= 0 ? lap.trace.channels[s.channel]?.[idx] : null;
  return raw !== null && raw !== undefined && Number.isFinite(raw) ? (s.map ? s.map(raw) : raw) : null;
}

/** Coloured label chip (tyre position). */
export function SeriesChip({ label, color, title }: { label: string; color: string; title?: string }) {
  return (
    <span
      title={title}
      className="inline-flex h-5 min-w-6 items-center justify-center rounded px-[5px] py-px text-[0.65rem] font-semibold"
      style={{ color, border: `1px solid ${color}66`, background: `${color}26` }}
    >
      {label}
    </span>
  );
}

function GroupedLegend({ lap, series, extents, hover }: { lap: ShownLap; series: ChartSeries[]; extents: Extent[]; hover: number | null }) {
  const v = (n: number | null, s: ChartSeries) => (n === null ? "—" : `${fmt(n, s.decimals)}${s.unit}`);
  return (
    <div className="font-mono">
      <p className="flex items-center gap-1.5 text-[0.76rem] leading-[1.35] font-semibold" style={{ color: lap.color }}>
        <span className="h-[7px] w-[7px] rounded-full" style={{ background: lap.color }} />
        {lap.label}:
      </p>
      <div className="mt-1 grid grid-cols-[repeat(auto-fill,217px)] gap-y-px">
        {series.map((s, si) => {
          const st = { ...extents[si], at: valueAt(lap, s, hover) };
          return (
            <span key={s.channel} className="flex h-5 items-center gap-1 whitespace-nowrap">
              <span
                className="inline-flex h-[15px] min-w-[21px] items-center justify-center rounded-[3px] border px-1 text-[0.62rem] font-semibold"
                style={{ color: s.color, borderColor: `${s.color}66`, background: `${s.color}26` }}
              >
                {s.name}
              </span>
              <span className="w-[67px] text-right text-[0.76rem] font-semibold" style={{ color: lap.color }}>
                {st.at === null ? `--.-${s.unit}` : v(st.at, s)}
              </span>
              <span className="ml-1 text-[0.64rem] font-semibold text-muted">Min</span>
              <span className="text-[0.68rem] font-semibold text-text">{v(st.min, s)}</span>
              <span className="ml-0.5 text-[0.64rem] font-semibold text-muted">Max</span>
              <span className="text-[0.68rem] font-semibold text-text">{v(st.max, s)}</span>
            </span>
          );
        })}
      </div>
    </div>
  );
}

function LegendRow({ lap, series, extents, hover }: { lap: ShownLap; series: ChartSeries[]; extents: Extent[]; hover: number | null }) {
  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-1 font-mono text-[0.76rem] leading-[1.35]" style={{ color: lap.color }}>
      <span className="inline-flex items-center gap-1.5 font-semibold">
        <span className="h-2 w-2 rounded-full" style={{ background: lap.color }} />
        {lap.label}:
      </span>
      {series.map((s, si) => {
        const { min, max } = extents[si];
        const at = valueAt(lap, s, hover);
        const color = s.color ?? lap.color;
        return (
          <span key={s.channel} className="inline-flex items-center gap-1.5" style={{ color }}>
            <span>{s.name}</span>
            <span className="min-w-[3.5rem] text-right">
              {fmt(at, s.decimals) ?? "---"}
              {s.unit}
            </span>
            <Pill label="Min" value={min !== null ? `${fmt(min, s.decimals)}${s.unit}` : "—"} />
            <Pill label="Max" value={max !== null ? `${fmt(max, s.decimals)}${s.unit}` : "—"} />
          </span>
        );
      })}
    </div>
  );
}

function Pill({ label, value }: { label: string; value: string }) {
  return (
    <span
      className={cx(
        "inline-flex h-[17px] items-center gap-1 rounded-[3px] border bg-white/[0.04] px-1",
        label === "Max" ? "border-[rgba(229,72,77,0.25)]" : "border-[rgba(237,237,237,0.1)]",
      )}
    >
      <span className="text-[0.64rem] font-semibold text-muted">{label}</span>
      <span className="text-[0.72rem] font-semibold text-text">{value}</span>
    </span>
  );
}

export function LegendKey({ label, dashed }: { label: string; dashed?: boolean }) {
  return (
    <span className="inline-flex items-center gap-1.5">
      <span className={cx("inline-block w-3.5 border-t", dashed ? "border-dashed border-muted" : "border-muted")} />
      {label}
    </span>
  );
}

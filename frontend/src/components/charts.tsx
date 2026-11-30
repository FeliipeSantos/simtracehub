"use client";

import { useId, useMemo, useState } from "react";

export const SERIES_COLORS = ["var(--series-1)", "var(--series-2)", "var(--series-3)", "var(--series-4)"];

export type Series = { name: string; color?: string; x: number[]; y: (number | null)[] };

/**
 * Dependency-free SVG line chart for telemetry traces. All series share the X domain.
 * Hovering shows a crosshair with the values of every series at that X.
 */
export function LineChart({
  series,
  height = 180,
  yLabel,
  xLabel,
  yDomain,
  formatX = (v) => v.toFixed(0),
  formatY = (v) => v.toFixed(1),
}: {
  series: Series[];
  height?: number;
  yLabel?: string;
  xLabel?: string;
  yDomain?: [number, number];
  formatX?: (v: number) => string;
  formatY?: (v: number) => string;
}) {
  const width = 1000;
  const pad = { l: 44, r: 12, t: 10, b: 24 };
  const clipId = useId();
  const [hover, setHover] = useState<number | null>(null);

  const { xMin, xMax, yMin, yMax } = useMemo(() => {
    const xs = series.flatMap((s) => s.x);
    const ys = series.flatMap((s) => s.y.filter((v): v is number => v !== null));
    const yMinRaw = yDomain?.[0] ?? (ys.length ? Math.min(...ys) : 0);
    const yMaxRaw = yDomain?.[1] ?? (ys.length ? Math.max(...ys) : 1);
    const span = yMaxRaw - yMinRaw || 1;
    return {
      xMin: xs.length ? Math.min(...xs) : 0,
      xMax: xs.length ? Math.max(...xs) : 1,
      yMin: yDomain ? yMinRaw : yMinRaw - span * 0.05,
      yMax: yDomain ? yMaxRaw : yMaxRaw + span * 0.05,
    };
  }, [series, yDomain]);

  const sx = (x: number) => pad.l + ((x - xMin) / (xMax - xMin || 1)) * (width - pad.l - pad.r);
  const sy = (y: number) => pad.t + (1 - (y - yMin) / (yMax - yMin || 1)) * (height - pad.t - pad.b);

  const paths = series.map((s) => {
    let d = "";
    let pen = false;
    s.x.forEach((x, i) => {
      const y = s.y[i];
      if (y === null || y === undefined) {
        pen = false;
        return;
      }
      d += `${pen ? "L" : "M"}${sx(x).toFixed(1)},${sy(y).toFixed(1)}`;
      pen = true;
    });
    return d;
  });

  const ticks = 4;
  const yTicks = Array.from({ length: ticks + 1 }, (_, i) => yMin + ((yMax - yMin) * i) / ticks);
  const xTicks = Array.from({ length: 6 }, (_, i) => xMin + ((xMax - xMin) * i) / 5);

  const hoverX = hover !== null ? xMin + ((hover - pad.l) / (width - pad.l - pad.r)) * (xMax - xMin) : null;
  const valuesAt = hoverX === null ? [] : series.map((s) => {
    if (!s.x.length) return null;
    let best = 0;
    for (let i = 1; i < s.x.length; i++) if (Math.abs(s.x[i] - hoverX) < Math.abs(s.x[best] - hoverX)) best = i;
    return s.y[best];
  });

  return (
    <div className="relative">
      {yLabel && <p className="mb-1 text-xs text-faint">{yLabel}</p>}
      <svg
        viewBox={`0 0 ${width} ${height}`}
        className="h-auto w-full select-none"
        preserveAspectRatio="none"
        onMouseMove={(e) => {
          const rect = e.currentTarget.getBoundingClientRect();
          const px = ((e.clientX - rect.left) / rect.width) * width;
          setHover(px >= pad.l && px <= width - pad.r ? px : null);
        }}
        onMouseLeave={() => setHover(null)}
        role="img"
        aria-label={yLabel ?? "gráfico"}
      >
        <defs>
          <clipPath id={clipId}>
            <rect x={pad.l} y={pad.t} width={width - pad.l - pad.r} height={height - pad.t - pad.b} />
          </clipPath>
        </defs>
        {yTicks.map((v, i) => (
          <g key={i}>
            <line x1={pad.l} x2={width - pad.r} y1={sy(v)} y2={sy(v)} stroke="var(--border)" strokeDasharray="3 5" />
            <text x={pad.l - 6} y={sy(v) + 4} textAnchor="end" fontSize="11" fill="var(--text-faint)">
              {formatY(v)}
            </text>
          </g>
        ))}
        {xTicks.map((v, i) => (
          <text key={i} x={sx(v)} y={height - 6} textAnchor="middle" fontSize="11" fill="var(--text-faint)">
            {formatX(v)}
          </text>
        ))}
        <g clipPath={`url(#${clipId})`}>
          {paths.map((d, i) => (
            <path key={i} d={d} fill="none" stroke={series[i].color ?? SERIES_COLORS[i % 4]} strokeWidth="1.6" vectorEffect="non-scaling-stroke" />
          ))}
        </g>
        {hover !== null && <line x1={hover} x2={hover} y1={pad.t} y2={height - pad.b} stroke="var(--text-muted)" strokeWidth="1" vectorEffect="non-scaling-stroke" />}
      </svg>
      {hoverX !== null && (
        <div className="pointer-events-none absolute right-2 top-5 rounded-md border border-border bg-bg/90 px-2 py-1 text-xs">
          <p className="text-faint">
            {xLabel ?? "x"}: {formatX(hoverX)}
          </p>
          {series.map((s, i) => (
            <p key={s.name} className="tabular font-mono" style={{ color: s.color ?? SERIES_COLORS[i % 4] }}>
              {s.name}: {valuesAt[i] === null || valuesAt[i] === undefined ? "—" : formatY(valuesAt[i]!)}
            </p>
          ))}
        </div>
      )}
    </div>
  );
}

/** Daily activity bars (e.g. laps per day over the last 100 days). */
export function ActivityBars({ data, valueLabel }: { data: { date: string; value: number; secondary?: number }[]; valueLabel: string }) {
  const [hover, setHover] = useState<number | null>(null);
  const max = Math.max(1, ...data.map((d) => d.value));
  const width = 1000;
  const height = 120;
  const barW = width / Math.max(1, data.length);

  return (
    <div className="relative">
      <svg viewBox={`0 0 ${width} ${height}`} className="h-32 w-full" preserveAspectRatio="none" onMouseLeave={() => setHover(null)} role="img" aria-label={valueLabel}>
        <line x1="0" x2={width} y1={height - 1} y2={height - 1} stroke="var(--border)" />
        {data.map((d, i) => {
          const h = (d.value / max) * (height - 8);
          const hs = d.secondary !== undefined ? (d.secondary / max) * (height - 8) : 0;
          return (
            <g key={d.date} onMouseEnter={() => setHover(i)}>
              <rect x={i * barW} y={0} width={barW} height={height} fill="transparent" />
              <rect x={i * barW + 1} y={height - 1 - h} width={Math.max(1, barW - 2)} height={h} rx="1.5" fill="var(--surface-2)" />
              {hs > 0 && <rect x={i * barW + 1} y={height - 1 - hs} width={Math.max(1, barW - 2)} height={hs} rx="1.5" fill="var(--accent)" opacity={hover === i ? 1 : 0.8} />}
            </g>
          );
        })}
      </svg>
      {hover !== null && data[hover] && (
        <div className="pointer-events-none absolute right-0 top-0 rounded-md border border-border bg-bg/90 px-2 py-1 text-xs">
          <p className="text-faint">{new Date(data[hover].date + "T00:00:00Z").toLocaleDateString("pt-BR", { timeZone: "UTC" })}</p>
          <p className="tabular font-mono text-text">
            {data[hover].value} {valueLabel}
            {data[hover].secondary !== undefined && <span className="text-accent"> · {data[hover].secondary} válidas</span>}
          </p>
        </div>
      )}
    </div>
  );
}

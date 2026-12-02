"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { nearestIndex } from "@/lib/lap-trace";
import type { ShownLap } from "./trace-charts";

const SIZE = 1000;
const MAX_ZOOM = 20;

type View = { k: number; tx: number; ty: number };

export type MapColor = "lap" | "speed" | "pedals" | "delta";

const COLOR_NAMES: Record<MapColor, string> = { lap: "Cor da volta", speed: "Velocidade", pedals: "Acelerador e freio", delta: "Ganho e perda" };

/** Colour of each stretch of the first lap. */
function stretchColor(mode: MapColor, v: { speed: number; throttle: number; brake: number; change: number }, min: number, max: number): string {
  if (mode === "speed") return `hsl(${Math.round(((v.speed - min) / Math.max(1, max - min)) * 220)} 85% 55%)`;
  if (mode === "pedals") return v.brake >= 5 ? "var(--danger)" : v.throttle >= 20 ? "var(--success)" : "var(--text-faint)";
  return v.change > 0.002 ? "var(--danger)" : v.change < -0.002 ? "var(--success)" : "var(--text-faint)";
}

/**
 * Top-down path of the shown laps, from the positions the game records. The first lap is drawn with a glow.
 * Mouse wheel zooms at the cursor, left drag pans, hovering moves the shared cursor (charts follow), double click resets.
 */
export function TrackMap({
  laps,
  hover,
  onHover,
  limits,
  positions,
}: {
  laps: ShownLap[];
  hover: number | null;
  onHover: (x: number | null) => void;
  /** Registered track limits (left/right edges as [x, z] world points), drawn under the laps. */
  limits?: { left: number[][]; right: number[][] } | null;
  /** Where each car is (x on its own lap), by lap key. Without it every lap follows `hover`. */
  positions?: Record<string, number> | null;
}) {
  const [color, setColor] = useState<MapColor>("lap");
  const svgRef = useRef<SVGSVGElement>(null);
  const [view, setView] = useState<View>({ k: 1, tx: 0, ty: 0 });
  const [pan, setPan] = useState<{ x: number; y: number; view: View } | null>(
    null,
  );
  const withPath = useMemo(() => laps.filter((l) => l.trace.path), [laps]);

  // React wheel listeners are passive: block the page scroll natively while zooming the map.
  useEffect(() => {
    const el = svgRef.current;
    if (!el) return;
    const stop = (e: WheelEvent) => e.preventDefault();
    el.addEventListener("wheel", stop, { passive: false });
    return () => el.removeEventListener("wheel", stop);
  });

  // World → map coordinates, fitted to a square with the same scale on both axes.
  const fit = useMemo(() => {
    let minA = Infinity,
      maxA = -Infinity,
      minB = Infinity,
      maxB = -Infinity;
    const add = (x: number | null, y: number | null) => {
      if (x === null || y === null || !Number.isFinite(x) || !Number.isFinite(y)) return;
      minA = Math.min(minA, x);
      maxA = Math.max(maxA, x);
      minB = Math.min(minB, y);
      maxB = Math.max(maxB, y);
    };
    for (const l of withPath) {
      const { a, b } = l.trace.path!;
      for (let i = 0; i < a.length; i++) add(a[i], b[i]);
    }
    for (const p of [...(limits?.left ?? []), ...(limits?.right ?? [])]) add(p[0], p[1]);
    if (!Number.isFinite(minA)) return null;
    const scale = (SIZE * 0.84) / Math.max(maxA - minA, maxB - minB, 1);
    const offA = (SIZE - (maxA - minA) * scale) / 2;
    const offB = (SIZE - (maxB - minB) * scale) / 2;
    return {
      map: (x: number, y: number) =>
        [offA + (x - minA) * scale, offB + (y - minB) * scale] as const,
    };
  }, [withPath, limits]);

  const limitPaths = useMemo(() => {
    if (!fit || !limits) return [];
    return [limits.left, limits.right].map((side) =>
      side
        .map((p, i) => {
          const [x, y] = fit.map(p[0], p[1]);
          return `${i === 0 ? "M" : "L"}${x.toFixed(1)} ${y.toFixed(1)}`;
        })
        .join(""),
    );
  }, [fit, limits]);

  const paths = useMemo(() => {
    if (!fit) return [];
    return withPath.map((l) => {
      const { a, b } = l.trace.path!;
      const stride = Math.max(1, Math.floor(a.length / 1500));
      let d = "";
      let pen = false;
      const pts: { i: number; x: number; y: number }[] = [];
      for (let i = 0; i < a.length; i += stride) {
        const x = a[i],
          y = b[i];
        if (x === null || y === null) {
          pen = false;
          continue;
        }
        const [px, py] = fit.map(x, y);
        d += `${pen ? "L" : "M"}${px.toFixed(1)} ${py.toFixed(1)}`;
        pen = true;
        pts.push({ i, x: px, y: py });
      }
      return { lap: l, d, pts };
    });
  }, [withPath, fit]);

  // Stretches of the first lap, coloured by the chosen figure.
  const available = useMemo(() => {
    const has = (c: "speed" | "throttle" | "brake" | "delta") => withPath[0]?.trace.channels[c]?.some((v) => v !== null && Number.isFinite(v));
    const out: MapColor[] = ["lap"];
    if (has("speed")) out.push("speed");
    if (has("throttle") && has("brake")) out.push("pedals");
    if (has("delta") && laps.length > 1) out.push("delta");
    return out;
  }, [withPath, laps.length]);
  const mode = available.includes(color) ? color : "lap";
  const stretches = useMemo(() => {
    const first = paths[0];
    if (!first || mode === "lap") return [];
    const { speed, throttle, brake, delta } = first.lap.trace.channels;
    const at = (c: (number | null)[] | undefined, i: number) => c?.[i] ?? 0;
    const speeds = first.pts.map((p) => at(speed, p.i));
    const min = speeds.reduce((a, b) => Math.min(a, b), Infinity);
    const max = speeds.reduce((a, b) => Math.max(a, b), -Infinity);
    const size = Math.max(2, Math.ceil(first.pts.length / 400));
    const out: { d: string; stroke: string }[] = [];
    for (let k = 0; k + 1 < first.pts.length; k += size) {
      const part = first.pts.slice(k, k + size + 1);
      const mid = part[part.length >> 1].i;
      const change = at(delta, part[part.length - 1].i) - at(delta, part[0].i);
      out.push({
        d: part.map((p, i) => `${i === 0 ? "M" : "L"}${p.x.toFixed(1)} ${p.y.toFixed(1)}`).join(""),
        stroke: stretchColor(mode, { speed: at(speed, mid), throttle: at(throttle, mid), brake: at(brake, mid), change }, min, max),
      });
    }
    return out;
  }, [paths, mode]);

  if (!fit || paths.length === 0) {
    return (
      <div className="flex h-full min-h-[320px] items-center justify-center rounded-xl border border-border bg-bg-elevated p-6 text-center text-sm text-muted">
        Este jogo não enviou a posição do carro nesta volta.
      </div>
    );
  }

  function toMap(e: React.MouseEvent | React.WheelEvent) {
    const rect = svgRef.current!.getBoundingClientRect();
    const s = SIZE / Math.min(rect.width, rect.height);
    const ox = (rect.width - Math.min(rect.width, rect.height)) / 2;
    const oy = (rect.height - Math.min(rect.width, rect.height)) / 2;
    return {
      x: (e.clientX - rect.left - ox) * s,
      y: (e.clientY - rect.top - oy) * s,
      s,
    };
  }

  function hoverAt(e: React.MouseEvent) {
    const p = toMap(e);
    const wx = (p.x - view.tx) / view.k;
    const wy = (p.y - view.ty) / view.k;
    let best = -1;
    let bestD = Infinity;
    for (const pt of paths[0].pts) {
      const d = (pt.x - wx) ** 2 + (pt.y - wy) ** 2;
      if (d < bestD) {
        bestD = d;
        best = pt.i;
      }
    }
    // Only follow the mouse when it is near the track (40 map units ≈ a few % of the drawing).
    if (best >= 0 && bestD < (40 / view.k) ** 2)
      onHover(paths[0].lap.trace.x[best]);
  }

  /** Zooms around a map point (mouse wheel). */
  function zoomAt(factor: number, cx = SIZE / 2, cy = SIZE / 2) {
    const k = Math.min(MAX_ZOOM, Math.max(1, view.k * factor));
    const f = k / view.k;
    setView(
      k === 1
        ? { k: 1, tx: 0, ty: 0 }
        : { k, tx: cx - (cx - view.tx) * f, ty: cy - (cy - view.ty) * f },
    );
  }

  return (
    <div className="relative h-full min-h-[320px]">
      {available.length > 1 && (
        <label className="absolute top-2 left-2 z-10 text-xs text-muted">
          <span className="sr-only">Cor do traçado</span>
          <select
            value={mode}
            onChange={(e) => setColor(e.target.value as MapColor)}
            className="rounded border border-border bg-surface/90 px-1.5 py-1 text-xs text-text"
          >
            {available.map((m) => (
              <option key={m} value={m}>
                {COLOR_NAMES[m]}
              </option>
            ))}
          </select>
        </label>
      )}
      <svg
        ref={svgRef}
        viewBox={`0 0 ${SIZE} ${SIZE}`}
        className="h-full min-h-[320px] w-full cursor-grab touch-none select-none rounded-lg border border-white/[0.08] active:cursor-grabbing"
        onWheel={(e) => {
          const p = toMap(e);
          zoomAt(e.deltaY < 0 ? 1.2 : 1 / 1.2, p.x, p.y);
        }}
        onMouseDown={(e) => {
          if (e.button !== 0) return;
          const p = toMap(e);
          setPan({ x: p.x, y: p.y, view });
        }}
        onMouseMove={(e) => {
          if (pan) {
            const p = toMap(e);
            setView({
              ...pan.view,
              tx: pan.view.tx + (p.x - pan.x),
              ty: pan.view.ty + (p.y - pan.y),
            });
          } else hoverAt(e);
        }}
        onMouseUp={() => setPan(null)}
        onMouseLeave={() => {
          setPan(null);
          onHover(null);
        }}
        onDoubleClick={() => setView({ k: 1, tx: 0, ty: 0 })}
        role="img"
        aria-label="Traçado da pista"
      >
        <defs>
          <filter id="track-glow" x="-20%" y="-20%" width="140%" height="140%">
            <feGaussianBlur stdDeviation="3" result="blur" />
            <feMerge>
              <feMergeNode in="blur" />
              <feMergeNode in="SourceGraphic" />
            </feMerge>
          </filter>
        </defs>
        <g transform={`translate(${view.tx} ${view.ty}) scale(${view.k})`}>
          {limitPaths.map((d, i) => (
            <path
              key={i === 0 ? "limit-left" : "limit-right"}
              d={d}
              fill="none"
              stroke="rgba(237,237,237,0.35)"
              strokeWidth={1.2}
              strokeLinejoin="round"
              vectorEffect="non-scaling-stroke"
            />
          ))}
          {[...paths].reverse().map(({ lap, d }, i) => {
            const first = i === paths.length - 1;
            return (
              <path
                key={lap.key}
                d={d}
                fill="none"
                stroke={lap.color}
                strokeWidth={first ? 2.2 : 1.4}
                strokeOpacity={first ? 1 : 0.8}
                strokeLinejoin="round"
                strokeLinecap="round"
                vectorEffect="non-scaling-stroke"
                filter={first ? "url(#track-glow)" : undefined}
              />
            );
          })}
          {stretches.map((s, i) => (
            <path key={i} d={s.d} fill="none" stroke={s.stroke} strokeWidth={4} strokeLinecap="round" strokeLinejoin="round" vectorEffect="non-scaling-stroke" />
          ))}
          {hover !== null &&
            paths.map(({ lap }) => {
              const idx = nearestIndex(lap.trace.x, positions?.[lap.key] ?? hover);
              const x = lap.trace.path!.a[idx];
              const y = lap.trace.path!.b[idx];
              if (idx < 0 || x === null || y === null) return null;
              const [px, py] = fit.map(x, y);
              return (
                <g key={lap.key}>
                  <circle
                    cx={px}
                    cy={py}
                    r={34 / view.k}
                    fill={lap.color}
                    fillOpacity={0.25}
                  />
                  <circle
                    cx={px}
                    cy={py}
                    r={18 / view.k}
                    fill={lap.color}
                    stroke="#fff"
                    strokeWidth={5 / view.k}
                  />
                </g>
              );
            })}
        </g>
      </svg>
    </div>
  );
}

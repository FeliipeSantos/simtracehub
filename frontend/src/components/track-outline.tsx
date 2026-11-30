"use client";

import { useMemo } from "react";
import { useApi } from "@/lib/api";
import type { TelemetrySeries } from "@/types/api";

const W = 72;
const H = 52;
const PAD = 4;

const finite = (v: number | null | undefined): v is number => v !== null && v !== undefined && Number.isFinite(v);

/** Path of the lap fitted to the box, in the same orientation as the lap page (world X to the right, Z downwards). */
function outlineOf(series: TelemetrySeries | undefined): string | null {
  if (!series) return null;
  const { posX = [], posY = [], posZ = [] } = series.channels;
  // Some games report the ground plane as X/Y.
  const b = posZ.some(finite) ? posZ : posY;
  const pts = posX.map((x, i) => [x, b[i]] as const).filter((p): p is readonly [number, number] => finite(p[0]) && finite(p[1]));
  if (pts.length < 20) return null;
  const xs = pts.map((p) => p[0]);
  const ys = pts.map((p) => p[1]);
  const [x0, x1, y0, y1] = [Math.min(...xs), Math.max(...xs), Math.min(...ys), Math.max(...ys)];
  const size = Math.max(x1 - x0, y1 - y0);
  if (!(size > 50)) return null; // metres: the car did not go around a track
  const scale = Math.min((W - 2 * PAD) / Math.max(x1 - x0, 1), (H - 2 * PAD) / Math.max(y1 - y0, 1));
  const left = (W - (x1 - x0) * scale) / 2;
  const top = (H - (y1 - y0) * scale) / 2;
  const d = pts.map(([x, y], i) => `${i === 0 ? "M" : "L"}${(left + (x - x0) * scale).toFixed(1)} ${(top + (y - y0) * scale).toFixed(1)}`).join("");
  const last = pts[pts.length - 1];
  // The samples do not land exactly on the line: close the loop only when the lap really ends where it began.
  const closes = Math.hypot(last[0] - pts[0][0], last[1] - pts[0][1]) < size * 0.15;
  return closes ? `${d}Z` : d;
}

/** Outline of the track as driven in a lap. A neutral flag when the game does not send the position of the car. */
export function TrackOutline({ lapId, track }: { lapId: string; track: string }) {
  const { data, loading } = useApi<TelemetrySeries>(`comparison/laps/${lapId}/telemetry?channels=posX,posY,posZ&maxPoints=400`);
  const path = useMemo(() => outlineOf(data), [data]);
  return (
    <svg width={W} height={H} viewBox={`0 0 ${W} ${H}`} className="shrink-0" role="img" aria-label={path ? `Traçado de ${track}` : `Traçado de ${track} indisponível`}>
      {path ? (
        <path d={path} fill="none" stroke="var(--brand)" strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />
      ) : (
        !loading && (
          <g fill="none" stroke="var(--text-faint)" strokeWidth={2} strokeLinecap="round" strokeLinejoin="round">
            <title>O jogo não enviou a posição do carro nesta volta.</title>
            <path d="M28 40V13M28 14h16l-4 6 4 6H28" />
          </g>
        )
      )}
    </svg>
  );
}

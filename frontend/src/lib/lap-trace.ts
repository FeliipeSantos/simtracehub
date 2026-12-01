"use client";

import { useEffect, useRef, useState } from "react";
import { loadPackedLap, type LoadProgress } from "@/lib/packed-telemetry";
import type { TelemetrySeries } from "@/types/api";

/**
 * A lap to show in the lap view. The driver's own laps are read through their session (session + lap number);
 * laps shared by other drivers carry their lap id and are read through the comparison endpoint.
 */
export type LapRef = { sessionId: string; lapNumber: number; lapId?: string };

export const lapKey = (r: LapRef) => (r.lapId ? `lap:${r.lapId}` : `${r.sessionId}:${r.lapNumber}`);

/** Packed (compressed binary) telemetry of a lap: own laps through the session, shared laps through comparison. */
export const packedLapPath = (r: LapRef) =>
  r.lapId ? `comparison/laps/${r.lapId}/telemetry/packed` : `sessions/${r.sessionId}/laps/${r.lapNumber}/telemetry/packed`;

export type ChannelId =
  | "speed"
  | "throttle"
  | "brake"
  | "gear"
  | "rpm"
  | "steer"
  | "tyreFL"
  | "tyreFR"
  | "tyreRL"
  | "tyreRR"
  /** Accelerations in g: to the right and forward. */
  | "gLat"
  | "gLong"
  /** Intervention of the aids (%). */
  | "abs"
  | "tc"
  | "brakeTempFL"
  | "brakeTempFR"
  | "brakeTempRL"
  | "brakeTempRR"
  /** psi */
  | "pressFL"
  | "pressFR"
  | "pressRL"
  | "pressRR"
  /** % worn */
  | "wearFL"
  | "wearFR"
  | "wearRL"
  | "wearRR"
  | "fuel"
  /** Seconds against the reference lap (computed, see lap-analysis). */
  | "delta";

/** Telemetry of one lap, ready for charts: x is the distance from the line (or seconds when no position exists). */
export type LapTrace = {
  x: number[];
  /** Seconds driven since the start of the lap (pauses do not count). */
  time: number[];
  axis: "distance" | "time";
  channels: Partial<Record<ChannelId, (number | null)[]>>;
  /** Steering unit: normalised input in % (most games) or wheel angle in degrees (iRacing, R3E). */
  steerUnit: "%" | "°";
  /** Games report litres, except F1 (kilograms). */
  fuelUnit: "L" | "kg";
  /** Top-down track path (world X and Z), null when the game gives no position. */
  path: { a: (number | null)[]; b: (number | null)[] } | null;
  samples: number;
};

const finite = (v: number | null | undefined): v is number => v !== null && v !== undefined && Number.isFinite(v);

/** Points kept per lap for the charts (the packed lap has every sample). */
const CHART_POINTS = 12000;

/** Loads (and caches) the telemetry of each requested lap, reporting download/decode progress per lap. */
export function useLapTraces(refs: LapRef[]) {
  const [cache, setCache] = useState<Record<string, LapTrace | Error>>({});
  const [progress, setProgress] = useState<Record<string, LoadProgress>>({});
  const requested = useRef(new Set<string>());
  // Stable dependency describing the requested laps (the array itself changes identity on every render).
  const wanted = JSON.stringify(refs.map((r) => [r.sessionId, r.lapNumber, r.lapId ?? null]));

  useEffect(() => {
    const list = (JSON.parse(wanted) as [string, number, string | null][]).map(
      ([sessionId, lapNumber, lapId]): LapRef => ({ sessionId, lapNumber, lapId: lapId ?? undefined }),
    );
    for (const r of list) {
      const k = lapKey(r);
      if (requested.current.has(k)) continue;
      requested.current.add(k);
      loadPackedLap(packedLapPath(r), {
        maxPoints: CHART_POINTS,
        onProgress: (p) => setProgress((c) => ({ ...c, [k]: p })),
      })
        .then((s) => setCache((c) => ({ ...c, [k]: buildTrace(s) })))
        .catch((e: Error) => {
          requested.current.delete(k);
          setCache((c) => ({ ...c, [k]: e }));
        });
    }
  }, [wanted]);

  return { traces: cache, progress };
}

export function buildTrace(s: TelemetrySeries): LapTrace {
  const ch = s.channels;
  const n = s.time.length;
  const pct = (v: (number | null)[] | undefined) => v?.map((x) => (finite(x) ? x * 100 : null));

  const a = ch.posX ?? [];
  const zHas = (ch.posZ ?? []).some(finite);
  const b = zHas ? ch.posZ : ch.posY;
  const hasPath = a.filter(finite).length > n * 0.5 && (b ?? []).filter(finite).length > n * 0.5;
  // Top-down view with world X to the right and world Z downwards (same orientation as the reference platform).
  const path = hasPath ? { a, b: b! } : null;

  const steeringDeg = ch.steering ?? [];
  const useDegrees = steeringDeg.some(finite);

  let x = gameDistance(ch.distance ?? []);
  let axis: LapTrace["axis"] = "distance";
  if (!x && path) x = pathDistance(path.a, path.b);
  if (!x) {
    const t0 = n ? Date.parse(s.time[0]) : 0;
    x = s.time.map((t) => (Date.parse(t) - t0) / 1000);
    axis = "time";
  }

  const time = drivenTime(s.time);
  const steer = useDegrees ? steeringDeg : pct(ch.steerInput);
  const fuelKg = (ch.fuelKg ?? []).some(finite);
  const four = (name: string) => [hold(ch[`${name}FL`]), hold(ch[`${name}FR`]), hold(ch[`${name}RL`]), hold(ch[`${name}RR`])];
  const [brakeTempFL, brakeTempFR, brakeTempRL, brakeTempRR] = four("brakeTemp");
  const [pressFL, pressFR, pressRL, pressRR] = four("tyrePress");
  const [wearFL, wearFR, wearRL, wearRR] = four("tyreWear");

  return {
    x,
    time,
    axis,
    samples: n,
    path,
    steerUnit: useDegrees ? "°" : "%",
    fuelUnit: fuelKg ? "kg" : "L",
    channels: {
      speed: ch.speed,
      throttle: pct(ch.throttle),
      brake: pct(ch.brake),
      gear: ch.gear,
      rpm: ch.rpm,
      steer,
      tyreFL: ch.tyreTempFL,
      tyreFR: ch.tyreTempFR,
      tyreRL: ch.tyreTempRL,
      tyreRR: ch.tyreTempRR,
      gLat: sameSign(ch.gLat, steer),
      gLong: sameSign(ch.gLong, rateOf(ch.speed, time)),
      abs: pct(ch.abs),
      tc: pct(ch.tc),
      brakeTempFL,
      brakeTempFR,
      brakeTempRL,
      brakeTempRR,
      pressFL,
      pressFR,
      pressRL,
      pressRR,
      wearFL,
      wearFR,
      wearRL,
      wearRR,
      fuel: hold(fuelKg ? ch.fuelKg : ch.fuel),
    },
  };
}

type Values = (number | null)[];

/** Channels that change slowly are sent a few times per second: the last value stands until the next one. */
function hold(values: Values | undefined): Values | undefined {
  if (!values) return undefined;
  let last: number | null = null;
  return values.map((v) => (finite(v) ? (last = v) : last));
}

/** How fast a channel changes, over about a tenth of a second. */
function rateOf(values: Values | undefined, time: number[]): Values | undefined {
  return values?.map((v, i) => {
    const j = Math.max(0, i - 6);
    const dt = time[i] - time[j];
    const before = values[j];
    return finite(v) && finite(before) && dt > 0 ? (v - before) / dt : null;
  });
}

/**
 * Games disagree on which way an acceleration is positive. The car settles it: it accelerates forward when the speed
 * rises, and to the side it is steered to. Turned around when the two go against each other over the lap.
 */
function sameSign(values: Values | undefined, guide: Values | undefined): Values | undefined {
  if (!values || !guide) return values;
  let sum = 0;
  values.forEach((v, i) => {
    const g = guide[i];
    if (finite(v) && finite(g)) sum += v * g;
  });
  return sum < 0 ? values.map((v) => (finite(v) ? -v : v)) : values;
}

/** Nothing is recorded while the game is paused: a hole longer than this is not driving time. */
const PAUSE = 2;

function drivenTime(iso: string[]): number[] {
  let total = 0;
  let last = NaN;
  return iso.map((t) => {
    const now = Date.parse(t) / 1000;
    const step = now - last;
    if (step > 0 && step <= PAUSE) total += step;
    last = now;
    return total;
  });
}

/** Lap distance published by the game, from 0 at the line. Null when missing or not plausible. */
function gameDistance(d: (number | null)[]): number[] | null {
  const vals = d.filter(finite);
  if (vals.length < d.length * 0.9 || vals.length < 2) return null;
  const max = Math.max(...vals);
  if (max < 100) return null;
  // The first samples can still carry the previous lap's distance (just before the line): treat them as 0.
  let wrap = 0;
  for (let i = 1; i < Math.min(d.length, Math.ceil(d.length * 0.1)); i++) {
    if (finite(d[i]) && finite(d[i - 1]) && d[i]! < d[i - 1]! - max / 2) wrap = i;
  }
  const out: number[] = [];
  let last = 0;
  d.forEach((v, i) => {
    const value = i < wrap || !finite(v) ? last : Math.max(last, v);
    out.push(value);
    last = value;
  });
  const start = out[0];
  return out.map((v) => v - start);
}

/** Distance along the recorded path (used when the game has no lap distance). */
function pathDistance(a: (number | null)[], b: (number | null)[]): number[] | null {
  const out: number[] = [];
  let total = 0;
  let pa: number | null = null;
  let pb: number | null = null;
  for (let i = 0; i < a.length; i++) {
    const x = a[i];
    const y = b[i];
    if (finite(x) && finite(y)) {
      if (pa !== null && pb !== null) {
        const step = Math.hypot(x - pa, y - pb);
        if (step < 200) total += step; // ignore teleports (reset to pits)
      }
      pa = x;
      pb = y;
    }
    out.push(total);
  }
  return total > 100 ? out : null;
}

/** Index of the sample closest to x (x is sorted). */
export function nearestIndex(xs: number[], x: number): number {
  let lo = 0;
  let hi = xs.length - 1;
  if (hi < 0) return -1;
  while (lo < hi) {
    const mid = (lo + hi) >> 1;
    if (xs[mid] < x) lo = mid + 1;
    else hi = mid;
  }
  if (lo > 0 && Math.abs(xs[lo - 1] - x) <= Math.abs(xs[lo] - x)) return lo - 1;
  return lo;
}

/** CSV with one row per sample of every shown lap. */
export function tracesToCsv(rows: { label: string; trace: LapTrace }[]): string {
  const all: ChannelId[] = [
    "speed", "throttle", "brake", "gear", "rpm", "steer", "tyreFL", "tyreFR", "tyreRL", "tyreRR", "gLat", "gLong", "abs", "tc",
    "brakeTempFL", "brakeTempFR", "brakeTempRL", "brakeTempRR", "pressFL", "pressFR", "pressRL", "pressRR",
    "wearFL", "wearFR", "wearRL", "wearRR", "fuel",
  ];
  // The first ten are always there; the others only when some lap has them.
  const cols = all.filter((c, i) => i < 10 || rows.some((r) => r.trace.channels[c]?.some(finite)));
  const header = ["volta", rows[0]?.trace.axis === "time" ? "tempo_s" : "distancia_m", ...cols].join(";");
  const lines = [header];
  for (const { label, trace } of rows) {
    trace.x.forEach((x, i) => {
      const values = cols.map((c) => {
        const v = trace.channels[c]?.[i];
        return finite(v) ? String(Math.round(v * 1000) / 1000) : "";
      });
      lines.push([label, x.toFixed(1), ...values].join(";"));
    });
  }
  return lines.join("\n");
}

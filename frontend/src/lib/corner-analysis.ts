import { alignTo, interpolate, segmentsOf } from "./lap-analysis";
import type { LapTrace } from "./lap-trace";

/**
 * A corner with everything that belongs to it: from the fastest point before it (so its braking is included) to the
 * fastest point after it (so its exit is included). The zones of a lap are contiguous: their times add up to the lap.
 * Positions are metres of the reference lap.
 */
export type CornerZone = { label: string; from: number; to: number; corner: { from: number; to: number } };

/** What one lap did in one zone. Positions are metres of the reference lap; null when it was not observed. */
export type CornerFigures = {
  time: number | null;
  minSpeed: number | null;
  /** Where the main braking of the corner starts. */
  brakeAt: number | null;
  /** Highest brake in that braking (%). */
  brakePeak: number | null;
  /** Where the throttle passes 20% for the exit. */
  throttleAt: number | null;
  /** Where it reaches 95%. */
  fullAt: number | null;
};

/** Spread of a figure over the laps. `sd` (sample standard deviation) needs at least MIN_SPREAD laps. */
export type Spread = { n: number; mean: number; min: number; max: number; sd: number | null };

export type CornerSummary = {
  time: Spread | null;
  /** Mean time minus the best one: what is lost per lap, on average, against one's own best pass. */
  loss: number | null;
  minSpeed: Spread | null;
  brakeAt: Spread | null;
  brakePeak: Spread | null;
  throttleAt: Spread | null;
  fullAt: Spread | null;
  /** Lateral spread of the line inside the corner (m): mean and largest of the standard deviation along it. */
  line: { mean: number; max: number } | null;
};

export type LineSpread = { step: number; sd: Float64Array };

export type CornerReport = {
  zones: CornerZone[];
  aligned: Float64Array[];
  /** [lap][zone] */
  figures: CornerFigures[][];
  summary: CornerSummary[];
  line: LineSpread | null;
  /** Sum of the best time of each zone; null when a zone has none. */
  bestSum: number | null;
};

export const MIN_SPREAD = 3;
const LINE_STEP = 5;
/** Farther than this from the reference the car was not on the same road (pits, run-off): not line variation. */
const MAX_OFFSET = 25;
/** Braking shorter than this (s) is a touch, not the braking of the corner. */
const MIN_BRAKE = 0.1;
/** How far apart (m) the braking of two laps for the same corner can be. */
const BRAKE_REACH = 120;

const ok = (v: number | null | undefined): v is number => v !== null && v !== undefined && Number.isFinite(v);

export function spreadOf(values: (number | null)[]): Spread | null {
  const v = values.filter(ok);
  if (v.length === 0) return null;
  const mean = v.reduce((a, b) => a + b, 0) / v.length;
  return {
    n: v.length,
    mean,
    min: Math.min(...v),
    max: Math.max(...v),
    sd: v.length >= MIN_SPREAD ? Math.sqrt(v.reduce((a, b) => a + (b - mean) ** 2, 0) / (v.length - 1)) : null,
  };
}

/** Index of the first x ≥ v (xs sorted). */
function firstAtOrAbove(xs: ArrayLike<number>, v: number): number {
  let lo = 0;
  let hi = xs.length;
  while (lo < hi) {
    const mid = (lo + hi) >> 1;
    if (xs[mid] < v) lo = mid + 1;
    else hi = mid;
  }
  return lo;
}

export function cornerZones(ref: LapTrace): CornerZone[] {
  const speed = ref.channels.speed;
  if (!speed) return [];
  const corners = segmentsOf(ref).filter((s) => s.kind === "corner");
  const end = ref.x[ref.x.length - 1];
  const extreme = (from: number, to: number, sign: 1 | -1) => {
    let best = -1;
    for (let i = firstAtOrAbove(ref.x, from); i < ref.x.length && ref.x[i] <= to; i++) {
      if (ok(speed[i]) && (best < 0 || speed[i]! * sign > speed[best]! * sign)) best = i;
    }
    return best < 0 ? (from + to) / 2 : ref.x[best];
  };
  const apex = corners.map((c) => extreme(c.from, c.to, -1));
  const cut = corners.slice(1).map((c, i) => {
    const prev = corners[i];
    // Between the two slowest points, but never inside the part of a corner before its slowest point.
    return Math.min(Math.max(extreme(apex[i], apex[i + 1], 1), Math.min(prev.from, apex[i])), apex[i + 1]);
  });
  return corners.map((c, i) => ({
    label: c.label,
    from: i === 0 ? 0 : cut[i - 1],
    to: i === corners.length - 1 ? end : cut[i],
    corner: { from: c.from, to: c.to },
  }));
}

type Braking = { start: number; mid: number; peak: number };

/** Every braking of the lap, in metres of the reference. One already under way at the line has no known start. */
function brakings(lap: LapTrace, aligned: Float64Array): Braking[] {
  const brake = lap.channels.brake;
  const out: Braking[] = [];
  if (!brake) return out;
  for (let i = 0; i < brake.length; ) {
    if (!((brake[i] ?? 0) >= 10)) {
      i++;
      continue;
    }
    let s = i;
    while (s > 0 && (brake[s - 1] ?? 0) >= 5) s--;
    let e = i;
    let peak = 0;
    while (e < brake.length && (brake[e] ?? 0) >= 5) peak = Math.max(peak, brake[e++] ?? 0);
    if (s > 0 && lap.time[e - 1] - lap.time[s] >= MIN_BRAKE) out.push({ start: aligned[s], mid: (aligned[s] + aligned[e - 1]) / 2, peak });
    i = e;
  }
  return out;
}

/** The braking of each zone on the reference lap: the strongest one with its middle in the zone, up to the end of the corner. */
function brakingsByZone(all: Braking[], zones: CornerZone[]): (Braking | null)[] {
  return zones.map((z) => {
    const own = all.filter((b) => b.mid >= z.from && b.mid < Math.max(z.corner.to, z.from + 1) && b.mid < z.to);
    return own.reduce<Braking | null>((best, b) => (!best || b.peak > best.peak ? b : best), null);
  });
}

/** The same braking on another lap: the closest one, as long as the reference has none closer to it. */
function matching(b: Braking | null, own: Braking[], reference: Braking[]): Braking | null {
  if (!b) return null;
  const near = own.filter((o) => Math.abs(o.mid - b.mid) <= BRAKE_REACH && reference.every((r) => Math.abs(r.mid - o.mid) >= Math.abs(b.mid - o.mid)));
  return near.reduce<Braking | null>((best, o) => (!best || Math.abs(o.mid - b.mid) < Math.abs(best.mid - b.mid) ? o : best), null);
}

function figuresOf(lap: LapTrace, aligned: Float64Array, zones: CornerZone[], refEnd: number, reference: Braking[], byZone: (Braking | null)[]): CornerFigures[] {
  const own = brakings(lap, aligned);
  const { speed, throttle } = lap.channels;
  const n = lap.x.length;
  const at = (x: number) => interpolate(aligned, lap.time, x);
  return zones.map((z, zi) => {
    const a = firstAtOrAbove(aligned, z.from);
    const b = Math.min(n - 1, firstAtOrAbove(aligned, z.to));
    const none = { time: null, minSpeed: null, brakeAt: null, brakePeak: null, throttleAt: null, fullAt: null };
    if (a >= b) return none;
    const covered = aligned[0] <= z.from + 30 && aligned[n - 1] >= Math.min(z.to, refEnd) - 30;
    const t0 = zi === 0 ? 0 : at(z.from);
    const t1 = zi === zones.length - 1 ? lap.time[n - 1] : at(z.to);

    const c0 = firstAtOrAbove(aligned, z.corner.from);
    const c1 = Math.min(n - 1, firstAtOrAbove(aligned, z.corner.to));
    let apex = -1;
    for (let i = c0; i <= c1; i++) if (ok(speed?.[i]) && (apex < 0 || speed![i]! < speed![apex]!)) apex = i;

    const braking = matching(byZone[zi], own, reference);

    let throttleAt: number | null = null;
    let fullAt: number | null = null;
    if (throttle && apex >= 0) {
      // The last time the foot is off the throttle before the corner ends; a corner taken flat has no pick-up.
      let off = -1;
      const last = firstAtOrAbove(aligned, z.corner.to);
      for (let i = a; i <= Math.min(last, b); i++) if (ok(throttle[i]) && throttle[i]! < 20) off = i;
      if (off >= 0) {
        let i = off;
        while (i < b && !((throttle[i] ?? 0) >= 20)) i++;
        if ((throttle[i] ?? 0) >= 20) {
          throttleAt = aligned[i];
          while (i < b && !((throttle[i] ?? 0) >= 95)) i++;
          if ((throttle[i] ?? 0) >= 95) fullAt = aligned[i];
        }
      }
    }
    return { time: covered ? t1 - t0 : null, minSpeed: apex >= 0 ? speed![apex]! : null, brakeAt: braking?.start ?? null, brakePeak: braking?.peak ?? null, throttleAt, fullAt };
  });
}

/** Sideways distance of a lap from the reference line, every LINE_STEP metres (positive to one side, negative to the other). */
export function lineOffsets(lap: LapTrace, aligned: Float64Array, ref: LapTrace): Float64Array | null {
  if (!lap.path || !ref.path) return null;
  const clean = (xs: ArrayLike<number>, p: NonNullable<LapTrace["path"]>) => {
    const x: number[] = [];
    const a: number[] = [];
    const b: number[] = [];
    for (let i = 0; i < xs.length; i++) {
      if (!ok(p.a[i]) || !ok(p.b[i]) || (x.length > 0 && xs[i] <= x[x.length - 1])) continue;
      x.push(xs[i]);
      a.push(p.a[i]!);
      b.push(p.b[i]!);
    }
    return { x, a, b };
  };
  const r = clean(ref.x, ref.path);
  const l = clean(aligned, lap.path);
  if (r.x.length < 2 || l.x.length < 2) return null;
  const end = r.x[r.x.length - 1];
  const out = new Float64Array(Math.floor(end / LINE_STEP) + 1);
  for (let i = 0; i < out.length; i++) {
    const x = i * LINE_STEP;
    if (x < l.x[0] - LINE_STEP || x > l.x[l.x.length - 1] + LINE_STEP) {
      out[i] = NaN;
      continue;
    }
    const x0 = Math.max(0, x - LINE_STEP);
    const x1 = Math.min(end, x + LINE_STEP);
    const ux = interpolate(r.x, r.a, x1) - interpolate(r.x, r.a, x0);
    const uy = interpolate(r.x, r.b, x1) - interpolate(r.x, r.b, x0);
    const len = Math.hypot(ux, uy);
    const dx = interpolate(l.x, l.a, x) - interpolate(r.x, r.a, x);
    const dy = interpolate(l.x, l.b, x) - interpolate(r.x, r.b, x);
    const off = len > 0 ? (ux * dy - uy * dx) / len : NaN;
    out[i] = Math.abs(off) <= MAX_OFFSET ? off : NaN;
  }
  return out;
}

function lineSpread(laps: LapTrace[], aligned: Float64Array[], ref: LapTrace): LineSpread | null {
  const all = laps.map((l, i) => lineOffsets(l, aligned[i], ref)).filter((o): o is Float64Array => o !== null);
  if (all.length < MIN_SPREAD) return null;
  const sd = new Float64Array(all[0].length);
  for (let i = 0; i < sd.length; i++) sd[i] = spreadOf(all.map((o) => o[i] ?? null))?.sd ?? NaN;
  return { step: LINE_STEP, sd };
}

/** Compares laps of the same car and track corner by corner. `ref` is the index of the lap the positions refer to. */
export function cornerReport(laps: LapTrace[], ref = 0): CornerReport | null {
  const base = laps[ref];
  if (!base || base.axis !== "distance" || base.samples < 50) return null;
  const zones = cornerZones(base);
  if (zones.length === 0) return null;
  const refEnd = base.x[base.x.length - 1];
  const aligned = laps.map((l) => alignTo(l, base));
  const reference = brakings(base, aligned[ref]);
  const byZone = brakingsByZone(reference, zones);
  const figures = laps.map((l, i) => figuresOf(l, aligned[i], zones, refEnd, reference, byZone));
  const line = lineSpread(laps, aligned, base);
  const summary = zones.map((z, zi): CornerSummary => {
    const of = (f: keyof CornerFigures) => spreadOf(figures.map((x) => x[zi][f]));
    const time = of("time");
    const sds = line
      ? Array.from(line.sd.subarray(Math.ceil(z.corner.from / line.step), Math.floor(z.corner.to / line.step) + 1)).filter(Number.isFinite)
      : [];
    return {
      time,
      loss: time && time.n > 1 ? time.mean - time.min : null,
      minSpeed: of("minSpeed"),
      brakeAt: of("brakeAt"),
      brakePeak: of("brakePeak"),
      throttleAt: of("throttleAt"),
      fullAt: of("fullAt"),
      line: sds.length ? { mean: sds.reduce((a, b) => a + b, 0) / sds.length, max: Math.max(...sds) } : null,
    };
  });
  const bests = summary.map((s) => s.time?.min);
  return { zones, aligned, figures, summary, line, bestSum: bests.every(ok) ? bests.reduce((a, b) => a! + b!, 0)! : null };
}

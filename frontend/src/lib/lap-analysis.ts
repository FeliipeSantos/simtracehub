import type { LapTrace } from "./lap-trace";

/** A stretch of the lap: corners are numbered by us (T1, T2…) and may differ from the official numbering. */
export type Segment = { label: string; kind: "corner" | "straight"; from: number; to: number };

export type SegmentStats = {
  /** Seconds spent in the segment, null when the lap does not cover it. */
  time: number | null;
  minSpeed: number | null;
  /** Metres before the slowest point where braking starts (corners). */
  brakeBefore: number | null;
  /** Metres after the slowest point where the throttle is picked up (corners). */
  throttleAfter: number | null;
};

export type LapSummary = {
  fullThrottle: number | null;
  braking: number | null;
  coasting: number | null;
  shifts: number | null;
  maxSpeed: number | null;
  minSpeed: number | null;
};

const finite = (v: number | null | undefined): v is number => v !== null && v !== undefined && Number.isFinite(v);

/** Index of the last element ≤ v (xs sorted), or -1. */
function lastAtOrBelow(xs: ArrayLike<number>, v: number): number {
  let lo = 0;
  let hi = xs.length;
  while (lo < hi) {
    const mid = (lo + hi) >> 1;
    if (xs[mid] <= v) lo = mid + 1;
    else hi = mid;
  }
  return lo - 1;
}

/** Linear interpolation of ys at x (xs sorted); clamped to the ends. */
export function interpolate(xs: ArrayLike<number>, ys: ArrayLike<number>, x: number): number {
  const n = xs.length;
  if (n === 0) return NaN;
  const i = lastAtOrBelow(xs, x);
  if (i < 0) return ys[0];
  if (i >= n - 1) return ys[n - 1];
  const span = xs[i + 1] - xs[i];
  return span > 0 ? ys[i] + ((x - xs[i]) / span) * (ys[i + 1] - ys[i]) : ys[i + 1];
}

/** A lap that starts or ends this close to the line starts or ends on it (the sample is not exactly there). */
const LINE = 60;

/** How far off the reference line a car can be and still be matched to it (run-off areas, pit lane). */
const MAX_OFF_LINE = 50;
/** How far ahead to look, on top of the distance driven since the last match. */
const LOOK_AHEAD = 60;

/**
 * Where each sample of a lap is on the reference lap (reference x, never going back). With positions on both laps the
 * match is geometric, so different lines and lap distances do not accumulate an error; otherwise it is proportional.
 */
export function alignTo(lap: LapTrace, ref: LapTrace): Float64Array {
  const n = lap.x.length;
  const out = new Float64Array(n);
  const refEnd = ref.x[ref.x.length - 1] ?? 0;
  const lapEnd = lap.x[n - 1] || 1;
  const p = lap.path;
  const q = ref.path;
  if (lap === ref) return Float64Array.from(lap.x);
  if (!p || !q) {
    for (let i = 0; i < n; i++) out[i] = (lap.x[i] / lapEnd) * refEnd;
    return out;
  }

  const m = ref.x.length;
  let seg = 0;
  let last = 0;
  let lastX = lap.x[0] ?? 0;
  for (let i = 0; i < n; i++) {
    out[i] = NaN;
    const x = p.a[i];
    const y = p.b[i];
    if (!finite(x) || !finite(y)) continue;
    let best = Infinity;
    let off = Infinity;
    let at = last;
    let found = seg;
    const expected = last + (lap.x[i] - lastX);
    const limit = expected + (lap.x[i] - lastX) * 0.3 + LOOK_AHEAD;
    // Where the car is heading (over about 10 samples), to tell apart stretches of road that run side by side.
    const prev = Math.max(0, i - 5);
    const next = Math.min(n - 1, i + 5);
    const hx = (p.a[next] ?? x) - (p.a[prev] ?? x);
    const hy = (p.b[next] ?? y) - (p.b[prev] ?? y);
    for (let j = Math.max(0, seg - 3); j + 1 < m && ref.x[j] <= limit; j++) {
      const ax = q.a[j];
      const ay = q.b[j];
      const bx = q.a[j + 1];
      const by = q.b[j + 1];
      if (!finite(ax) || !finite(ay) || !finite(bx) || !finite(by)) continue;
      const dx = bx - ax;
      const dy = by - ay;
      const len = dx * dx + dy * dy;
      const t = len > 0 ? Math.min(1, Math.max(0, ((x - ax) * dx + (y - ay) * dy) / len)) : 0;
      if (hx * dx + hy * dy < 0) continue;
      const d = (ax + t * dx - x) ** 2 + (ay + t * dy - y) ** 2;
      const here = ref.x[j] + t * (ref.x[j + 1] - ref.x[j]);
      const cost = d + (0.15 * (here - expected)) ** 2;
      if (cost < best) {
        best = cost;
        off = d;
        at = here;
        found = j;
      }
    }
    if (off > MAX_OFF_LINE ** 2) continue;
    seg = found;
    last = Math.max(last, at);
    lastX = lap.x[i];
    out[i] = last;
  }
  // The line is the start and the end of both laps; gaps (car far from the reference) are bridged along the distance driven.
  if (n > 0) {
    if (!(out[0] > LINE)) out[0] = 0;
    if (!(out[n - 1] < refEnd - LINE)) out[n - 1] = refEnd;
  }
  let known = 0;
  for (let i = 1; i < n; i++) {
    if (Number.isNaN(out[i])) continue;
    for (let k = known + 1; k < i; k++) {
      const span = lap.x[i] - lap.x[known];
      out[k] = out[known] + (span > 0 ? (lap.x[k] - lap.x[known]) / span : 0) * (out[i] - out[known]);
    }
    known = i;
  }
  return out;
}

/** Seconds gained (−) or lost (+) against the reference at each sample of the lap. */
export function deltaAgainst(lap: LapTrace, ref: LapTrace, aligned = alignTo(lap, ref)): number[] {
  return Array.from(lap.time, (t, i) => t - interpolate(ref.x, ref.time, aligned[i]));
}

const STEP = 4;
const ENTER = 0.0035; // curvature (1/m): radius below about 285 m
const LEAVE = 0.002;
const MIN_TURN = 0.2; // rad: about 11°
const MERGE_GAP = 25;
const MIN_STRAIGHT = 60;

/** Corners and straights of a lap, from the shape of the path (or from the speed when there are no positions). */
export function segmentsOf(trace: LapTrace): Segment[] {
  if (trace.axis !== "distance" || trace.x.length < 50) return [];
  const corners = trace.path ? cornersFromPath(trace) : cornersFromSpeed(trace);
  const end = trace.x[trace.x.length - 1];
  const out: Segment[] = [];
  let at = 0;
  let straights = 0;
  corners.forEach((c, i) => {
    const gap = c.from - at;
    if (gap >= MIN_STRAIGHT) out.push({ label: `Reta ${++straights}`, kind: "straight", from: at, to: c.from });
    out.push({ label: `T${i + 1}`, kind: "corner", from: gap >= MIN_STRAIGHT ? c.from : at, to: c.to });
    at = c.to;
  });
  if (out.length === 0) return [];
  if (end - at >= MIN_STRAIGHT) out.push({ label: `Reta ${++straights}`, kind: "straight", from: at, to: end });
  else out[out.length - 1].to = end;
  return out;
}

type Span = { from: number; to: number };

function cornersFromPath(trace: LapTrace): Span[] {
  const { a, b } = trace.path!;
  const xs: number[] = [];
  const pa: number[] = [];
  const pb: number[] = [];
  trace.x.forEach((x, i) => {
    if (!finite(a[i]) || !finite(b[i]) || (xs.length > 0 && x <= xs[xs.length - 1])) return;
    xs.push(x);
    pa.push(a[i]!);
    pb.push(b[i]!);
  });
  const end = xs[xs.length - 1] ?? 0;
  const n = Math.floor(end / STEP) + 1;
  if (n < 30) return [];
  const px = Array.from({ length: n }, (_, i) => interpolate(xs, pa, i * STEP));
  const py = Array.from({ length: n }, (_, i) => interpolate(xs, pb, i * STEP));
  const k = 4;
  const raw = new Float64Array(n);
  for (let i = k; i < n - k; i++) {
    const ux = px[i] - px[i - k];
    const uy = py[i] - py[i - k];
    const vx = px[i + k] - px[i];
    const vy = py[i + k] - py[i];
    raw[i] = Math.atan2(ux * vy - uy * vx, ux * vx + uy * vy) / (k * STEP);
  }
  const curv = smooth(raw, 3);

  const spans: (Span & { turn: number })[] = [];
  let i = 0;
  while (i < n) {
    if (Math.abs(curv[i]) < ENTER) {
      i++;
      continue;
    }
    const sign = Math.sign(curv[i]);
    let s = i;
    while (s > 0 && curv[s - 1] * sign > LEAVE) s--;
    let e = i;
    while (e < n - 1 && curv[e + 1] * sign > LEAVE) e++;
    let turn = 0;
    for (let j = s; j <= e; j++) turn += curv[j] * STEP;
    const prev = spans[spans.length - 1];
    if (prev && Math.sign(prev.turn) === sign && s * STEP - prev.to < MERGE_GAP) {
      prev.to = e * STEP;
      prev.turn += turn;
    } else {
      spans.push({ from: s * STEP, to: e * STEP, turn });
    }
    i = e + 1;
  }
  return spans.filter((s) => Math.abs(s.turn) >= MIN_TURN).map(({ from, to }) => ({ from, to: Math.min(to, end) }));
}

/** Without positions: a corner is a clear dip of the speed, from the start of the slowing to the recovery. */
function cornersFromSpeed(trace: LapTrace): Span[] {
  const speed = trace.channels.speed;
  if (!speed) return [];
  const v = smooth(Float64Array.from(speed, (s) => (finite(s) ? s : 0)), 5);
  const n = v.length;
  const out: Span[] = [];
  let high = 0; // last high point
  let low = -1; // lowest point since then
  for (let i = 1; i < n; i++) {
    if (low < 0) {
      if (v[i] >= v[high]) high = i;
      else if (v[i] < v[high] * 0.9 && v[high] - v[i] > 15) low = i;
    } else if (v[i] < v[low]) {
      low = i;
    } else if (v[i] - v[low] > 10 && v[i] > v[low] * 1.08) {
      const from = trace.x[low] - Math.min(80, (trace.x[low] - trace.x[high]) / 2);
      const prev = out[out.length - 1];
      out.push({ from: Math.max(from, prev?.to ?? 0), to: Math.min(trace.x[low] + 60, trace.x[n - 1]) });
      high = i;
      low = -1;
    }
  }
  return out.filter((s) => s.to - s.from >= 20);
}

function smooth(values: Float64Array, half: number): Float64Array {
  const out = new Float64Array(values.length);
  let sum = 0;
  let count = 0;
  for (let i = 0; i < Math.min(half, values.length); i++) {
    sum += values[i];
    count++;
  }
  for (let i = 0; i < values.length; i++) {
    if (i + half < values.length) {
      sum += values[i + half];
      count++;
    }
    if (i - half - 1 >= 0) {
      sum -= values[i - half - 1];
      count--;
    }
    out[i] = sum / count;
  }
  return out;
}

/** Figures of one lap in each segment of the reference. `aligned` is the result of alignTo(lap, reference). */
export function segmentStats(lap: LapTrace, aligned: ArrayLike<number>, segments: Segment[]): SegmentStats[] {
  const { speed, brake, throttle } = lap.channels;
  const n = lap.x.length;
  const end = aligned[n - 1] ?? 0;
  return segments.map((s, si) => {
    const from = lastAtOrBelow(aligned, s.from) + 1;
    const to = lastAtOrBelow(aligned, s.to);
    if (to <= from) return { time: null, minSpeed: null, brakeBefore: null, throttleAfter: null };
    const at = (x: number) => interpolate(aligned, lap.time, x);
    const covered = aligned[0] <= s.from + 30 && end >= s.to - 30;
    // The first and last segments go from line to line, even if the first sample is a few metres after it.
    const t0 = si === 0 ? 0 : at(s.from);
    const t1 = si === segments.length - 1 ? lap.time[n - 1] : at(s.to);

    let apex = -1;
    for (let i = from; i <= to; i++) if (finite(speed?.[i]) && (apex < 0 || speed![i]! < speed![apex]!)) apex = i;
    let brakeBefore: number | null = null;
    let throttleAfter: number | null = null;
    if (s.kind === "corner" && apex >= 0) {
      if (brake) {
        // Last braking zone that ends close to the slowest point, followed back to where it starts.
        let i = apex;
        while (i > 0 && lap.x[apex] - lap.x[i] < 120 && !((brake[i] ?? 0) >= 10)) i--;
        if ((brake[i] ?? 0) >= 10) {
          while (i > 0 && (brake[i - 1] ?? 0) >= 5 && lap.x[apex] - lap.x[i] < 600) i--;
          brakeBefore = lap.x[apex] - lap.x[i];
        }
      }
      if (throttle) {
        let i = apex;
        // Already on the throttle at the slowest point: look back for where it was picked up.
        if ((throttle[i] ?? 0) >= 20) {
          while (i > 0 && (throttle[i - 1] ?? 0) >= 20 && lap.x[apex] - lap.x[i] < 120) i--;
          throttleAfter = lap.x[apex] - lap.x[i] < 120 ? lap.x[i] - lap.x[apex] : null;
        } else {
          while (i < n - 1 && !((throttle[i] ?? 0) >= 20) && lap.x[i] - lap.x[apex] < 300) i++;
          if ((throttle[i] ?? 0) >= 20) throttleAfter = lap.x[i] - lap.x[apex];
        }
      }
    }
    return { time: covered ? t1 - t0 : null, minSpeed: apex >= 0 ? speed![apex]! : null, brakeBefore, throttleAfter };
  });
}

/** Share of the lap time spent on each pedal, gear changes and speed extremes. */
export function summarize(lap: LapTrace): LapSummary {
  const { throttle, brake, gear, speed } = lap.channels;
  const n = lap.x.length;
  let total = 0;
  let full = 0;
  let braking = 0;
  let coasting = 0;
  for (let i = 1; i < n; i++) {
    const dt = lap.time[i] - lap.time[i - 1];
    if (!(dt > 0)) continue;
    const t = throttle?.[i];
    const b = brake?.[i];
    total += dt;
    if (finite(t) && t >= 98) full += dt;
    if (finite(b) && b >= 5) braking += dt;
    if (finite(t) && finite(b) && t < 2 && b < 2) coasting += dt;
  }
  const speeds = (speed ?? []).filter(finite);
  let shifts = 0;
  let current: number | null = null;
  for (const g of gear ?? []) {
    if (!finite(g) || g <= 0) continue; // neutral while the gear engages
    if (current !== null && g !== current) shifts++;
    current = g;
  }
  const has = (c: (number | null)[] | undefined) => total > 0 && (c ?? []).some(finite);
  return {
    fullThrottle: has(throttle) ? full / total : null,
    braking: has(brake) ? braking / total : null,
    coasting: has(throttle) && has(brake) ? coasting / total : null,
    shifts: current === null ? null : shifts,
    maxSpeed: speeds.length ? speeds.reduce((a, b) => Math.max(a, b)) : null,
    minSpeed: speeds.length ? speeds.reduce((a, b) => Math.min(a, b)) : null,
  };
}

export function segmentAt(segments: Segment[], x: number): Segment | undefined {
  return segments.find((s) => x >= s.from && x <= s.to);
}

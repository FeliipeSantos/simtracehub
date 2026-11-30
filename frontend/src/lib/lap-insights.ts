/*
 * SPDX-License-Identifier: AGPL-3.0-only
 *
 * Derived from RaceIQ (https://github.com/SpeedHQ/RaceIQ), AGPL-3.0, commit 29ccc0d9cf9f0adc002da464c1ad6363602edb00:
 *   packages/analysis-core/src/racing/analysis/laps/insights/types.ts (event runs)
 *   packages/analysis-core/src/racing/analysis/laps/insights/driving-core.ts
 *   packages/analysis-core/src/racing/analysis/laps/insights/driving-advanced.ts
 *
 * Changed for SimTraceHub (2026): works on the decoded lap trace (arrays of channels, pedals in %) instead of packets;
 * steering is relative to the largest angle of the lap, because games report different units; only the observations that
 * need pedals, steering, speed, gear and tyre temperature were kept; no time loss is estimated; texts rewritten.
 */
import type { LapTrace } from "./lap-trace";

export type InsightId =
  | "coasting"
  | "brake-throttle"
  | "trail-braking"
  | "coast-after-braking"
  | "corner-slowing"
  | "abrupt-throttle"
  | "micro-lifts"
  | "steering-sawing"
  | "tyre-axles";

export type InsightEvent = { from: number; to: number };

export type Insight = {
  id: InsightId;
  title: string;
  detail: string;
  /** What the observation does and does not say. */
  note: string;
  level: "info" | "attention";
  /** Places on the lap (x), empty when it is about the whole lap. */
  events: InsightEvent[];
};

const finite = (v: number | null | undefined): v is number => v !== null && v !== undefined && Number.isFinite(v);

/** Intervals longer than this are holes in the recording: an event does not cross them. */
const MAX_INTERVAL = 0.1;

/** Collects the runs where a condition holds for long enough; short interruptions do not end a run. */
class EventRun {
  readonly events: [number, number][] = [];
  seconds = 0;
  private start = -1;
  private last = -1;
  private active = 0;
  private gap = 0;

  constructor(
    private readonly minimum: number,
    private readonly mergeGap = 0,
  ) {}

  feed(i: number, dt: number, on: boolean) {
    if (dt <= 0) return this.close();
    if (on) {
      if (this.start < 0) this.start = i;
      this.last = i;
      this.active += dt;
      this.gap = 0;
    } else if (this.start >= 0) {
      this.gap += dt;
      if (this.gap > this.mergeGap) this.close();
    }
  }

  close() {
    if (this.start >= 0 && this.active >= this.minimum - 1e-9) {
      this.events.push([this.start, this.last]);
      this.seconds += this.active;
    }
    this.start = this.last = -1;
    this.active = this.gap = 0;
  }
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;
const secs = (s: number) => `${s.toFixed(1).replace(".", ",")} s`;

/** Observations about how the lap was driven. Each one needs its channels: without them it does not appear. */
export function lapInsights(lap: LapTrace): Insight[] {
  const { throttle, brake, steer, speed, tyreFL, tyreFR, tyreRL, tyreRR } = lap.channels;
  const n = lap.x.length;
  const out: Insight[] = [];
  if (n < 100) return out;
  const has = (c: (number | null)[] | undefined): c is (number | null)[] => (c?.filter(finite).length ?? 0) > n * 0.9;
  const dt = new Float64Array(n);
  for (let i = 0; i + 1 < n; i++) {
    const d = lap.time[i + 1] - lap.time[i];
    dt[i] = d > 0 && d <= MAX_INTERVAL ? d : 0;
  }
  const at = (events: [number, number][]): InsightEvent[] => events.map(([a, b]) => ({ from: lap.x[a], to: lap.x[b] }));
  const scan = (minimum: number, gap: number, on: (i: number) => boolean) => {
    const run = new EventRun(minimum, gap);
    for (let i = 0; i < n; i++) run.feed(i, dt[i], on(i));
    run.close();
    return run;
  };

  if (!has(throttle) || !has(brake) || !has(speed)) return out.concat(tyreInsight(lap));
  const T = (i: number) => throttle[i] ?? 0;
  const B = (i: number) => brake[i] ?? 0;
  const V = (i: number) => speed[i] ?? 0;

  // Both pedals released.
  const coast = scan(0.5, 0, (i) => T(i) < 2 && B(i) < 2 && V(i) > 32);
  if (coast.events.length)
    out.push({
      id: "coasting",
      title: "Sem pedal",
      detail: `${plural(coast.events.length, "trecho", "trechos")}, ${secs(coast.seconds)} no total`,
      note: "Nem acelerador nem freio por pelo menos meio segundo. Pode ser proposital, para poupar combustível ou girar o carro.",
      level: coast.seconds > 2 ? "attention" : "info",
      events: at(coast.events),
    });

  // Both pedals pressed.
  const drag = scan(0.25, 0, (i) => T(i) > 50 && B(i) > 0.5 && B(i) < 25);
  if (drag.events.length)
    out.push({
      id: "brake-throttle",
      title: "Freio junto com o acelerador",
      detail: `${plural(drag.events.length, "vez", "vezes")}, ${secs(drag.seconds)} no total`,
      note: "Freio leve com mais de metade do acelerador. Também acontece quando o pedal do freio não zera.",
      level: drag.seconds > 1 ? "attention" : "info",
      events: at(drag.events),
    });

  // Braking zones and what happens when the brake is released.
  const braking = scan(0.05, 0.15, (i) => B(i) > 10);
  const hasSteer = has(steer);
  const peak = hasSteer ? percentile(steer.filter(finite).map(Math.abs), 0.995) : 0;
  const turning = (i: number, share: number) => peak > 0 && Math.abs(steer![i] ?? 0) > peak * share;

  if (hasSteer && peak > 0 && braking.events.length) {
    const trail = braking.events.filter(([a, b]) => {
      for (let i = a; i <= b; i++) if (turning(i, 0.15)) return true;
      return false;
    });
    out.push({
      id: "trail-braking",
      title: "Freada com o volante virado",
      detail: `${trail.length} de ${plural(braking.events.length, "freada", "freadas")} (${Math.round((trail.length / braking.events.length) * 100)}%)`,
      note: "Trail braking: continuar freando ao entrar na curva. É uma técnica, não um erro.",
      level: "info",
      events: at(trail),
    });

    const after: [number, number][] = [];
    for (const [, end] of braking.events) {
      let elapsed = 0;
      let low = 0;
      for (let i = end + 1; i < n && dt[i] > 0 && B(i) <= 10 && elapsed < 1.5; i++) {
        elapsed += dt[i];
        if (T(i) < 20) low += dt[i];
        else if (T(i) > 55 && turning(i, 0.2)) {
          if (low >= 0.25) after.push([end, i]);
          break;
        }
      }
    }
    if (after.length)
      out.push({
        id: "coast-after-braking",
        title: "Demora entre freio e acelerador",
        detail: plural(after.length, "curva", "curvas"),
        note: "Pelo menos 0,25 s sem acelerar depois de soltar o freio, ainda virando. Não prova que a freada foi cedo demais.",
        level: "info",
        events: at(after),
      });

    const slow: [number, number][] = [];
    for (const [, end] of braking.events) {
      if (V(end) < 40) continue;
      let min = end;
      for (let i = end + 1, t = 0; i < n && t < 2 && dt[i] > 0 && B(i) <= 10; i++) {
        t += dt[i];
        if (V(i) < V(min)) min = i;
      }
      if ((V(end) - V(min)) / V(end) < 0.08) continue;
      for (let i = min, t = 0; i < n && t < 1 && dt[i] > 0 && B(i) <= 10; i++) {
        t += dt[i];
        if (T(i) > 31 && turning(i, 0.2)) {
          slow.push([end, min]);
          break;
        }
      }
    }
    if (slow.length)
      out.push({
        id: "corner-slowing",
        title: "Perda de velocidade depois do freio",
        detail: plural(slow.length, "curva", "curvas"),
        note: "A velocidade ainda caiu 8% ou mais depois de soltar o freio. O traçado e a aderência podem exigir isso.",
        level: "info",
        events: at(slow),
      });

    // High → low throttle within one turn, after having come from low.
    const abrupt: [number, number][] = [];
    for (let i = 1; i < n; i++) {
      if (!(T(i - 1) >= 10 && T(i) < 10) || B(i) > 4 || V(i) < 48) continue;
      const dir = Math.sign(steer[i] ?? 0);
      let high = 0;
      let start = -1;
      let end = -1;
      let wasLow = false;
      for (let j = i - 1, t = 0; j >= 0 && t < 1; j--) {
        if (dt[j] <= 0 || B(j) > 4 || Math.sign(steer[j] ?? 0) !== dir || !turning(j, 0.2)) break;
        t += dt[j];
        if (T(j) >= 85) {
          if (end < 0 && t > 0.25) break;
          start = j;
          if (end < 0) end = j;
          high += dt[j];
        } else if (start >= 0 && T(j) < 10) {
          wasLow = true;
          break;
        }
      }
      if (!wasLow || high < 0.1) continue;
      let low = 0;
      for (let j = i; j < n && dt[j] > 0 && T(j) < 10 && Math.sign(steer[j] ?? 0) === dir && turning(j, 0.16) && low < 0.1; j++) low += dt[j];
      if (low >= 0.1 - 1e-9) abrupt.push([start, end]);
    }
    const merged = mergeEvents(abrupt, lap.time, 0.3);
    if (merged.length)
      out.push({
        id: "abrupt-throttle",
        title: "Acelerador pisado e tirado na curva",
        detail: plural(merged.length, "vez", "vezes"),
        note: "Quase todo o acelerador seguido de alívio rápido, ainda virando para o mesmo lado.",
        level: merged.length >= 3 ? "attention" : "info",
        events: at(merged),
      });

    // Steering corrections: reversals of the steering rate while turned.
    const sawing: [number, number][] = [];
    const minRate = peak * 2; // per second: twice the largest angle of the lap
    let window: number[] = [];
    let lastSign = 0;
    let anchor = 0;
    for (let i = 1; i < n; i++) {
      if (dt[i - 1] <= 0 || V(i) < 64 || !turning(i, 0.12)) {
        window = [];
        lastSign = 0;
        continue;
      }
      // Rate over about 50 ms, so that the resolution of the channel does not look like a correction.
      anchor = Math.max(anchor, i - 12);
      while (anchor < i - 1 && lap.time[i] - lap.time[anchor + 1] >= 0.05) anchor++;
      const span = lap.time[i] - lap.time[anchor];
      if (!(span > 0.03 && span < 0.2)) continue;
      const rate = ((steer[i] ?? 0) - (steer[anchor] ?? 0)) / span;
      if (Math.abs(rate) < minRate) continue;
      const sign = Math.sign(rate);
      if (lastSign !== 0 && sign !== lastSign) {
        window.push(i);
        window = window.filter((k) => lap.time[i] - lap.time[k] <= 1);
        if (window.length >= 4) {
          sawing.push([window[0], i]);
          window = [];
        }
      }
      lastSign = sign;
    }
    const saw = mergeEvents(sawing, lap.time, 0.5);
    if (saw.length)
      out.push({
        id: "steering-sawing",
        title: "Correções seguidas no volante",
        detail: plural(saw.length, "trecho", "trechos"),
        note: "Quatro ou mais inversões rápidas do volante em um segundo, com o carro virando.",
        level: saw.length >= 3 ? "attention" : "info",
        events: at(saw),
      });
  }

  // Short lifts: a quick drop of the throttle that recovers.
  const lifts: [number, number][] = [];
  for (let i = 1; i < n; i++) {
    if (dt[i - 1] <= 0 || B(i) > 4 || V(i) < 48) continue;
    let from = i;
    while (from > 0 && lap.time[i] - lap.time[from - 1] <= 0.1 && dt[from - 1] > 0) from--;
    const before = T(from);
    if (before - T(i) < 24 || before < 50) continue;
    let end = -1;
    for (let j = i; j < n && dt[j] > 0 && lap.time[j] - lap.time[i] <= 1 / 3 && B(j) <= 4; j++) {
      if (T(j) >= T(i) + (before - T(i)) * 0.7) {
        end = j;
        break;
      }
    }
    if (end < 0) continue;
    lifts.push([from, end]);
    i = end;
  }
  // Gear changes cut the throttle in several games: those are not lifts of the driver.
  const gear = lap.channels.gear;
  const real = lifts.filter(([a, b]) => {
    if (!gear) return true;
    const lo = Math.max(0, a - 12);
    const hi = Math.min(n - 1, b + 12);
    for (let i = lo + 1; i <= hi; i++) if (gear[i] !== gear[i - 1]) return false;
    return true;
  });
  if (real.length >= 2)
    out.push({
      id: "micro-lifts",
      title: "Alívios curtos do acelerador",
      detail: plural(real.length, "vez", "vezes"),
      note: "Tiradas de pé de menos de meio segundo, fora das trocas de marcha.",
      level: real.length >= 8 ? "attention" : "info",
      events: at(real),
    });

  return out.concat(tyreInsight(lap));

  function tyreInsight(l: LapTrace): Insight[] {
    if (![tyreFL, tyreFR, tyreRL, tyreRR].every(has)) return [];
    let front = 0;
    let rear = 0;
    let total = 0;
    for (let i = 0; i < n; i++) {
      const v = [tyreFL, tyreFR, tyreRL, tyreRR].map((c) => c![i]);
      if (!v.every(finite) || dt[i] <= 0 || !((l.channels.speed?.[i] ?? 100) > 25)) continue;
      front += ((v[0]! + v[1]!) / 2) * dt[i];
      rear += ((v[2]! + v[3]!) / 2) * dt[i];
      total += dt[i];
    }
    if (total < 5 / 3) return [];
    const diff = (front - rear) / total;
    if (Math.abs(diff) < 12) return [];
    return [
      {
        id: "tyre-axles",
        title: diff > 0 ? "Pneus dianteiros mais quentes" : "Pneus traseiros mais quentes",
        detail: `${Math.abs(diff).toFixed(0)} °C de diferença média entre os eixos`,
        note: "Média da volta com o carro em movimento. O que é normal depende do carro e do composto.",
        level: Math.abs(diff) > 22 ? "attention" : "info",
        events: [],
      },
    ];
  }
}

function mergeEvents(events: [number, number][], time: ArrayLike<number>, maxGap: number): [number, number][] {
  const out: [number, number][] = [];
  for (const e of [...events].sort((a, b) => a[0] - b[0])) {
    const last = out[out.length - 1];
    if (last && time[e[0]] - time[last[1]] <= maxGap) last[1] = Math.max(last[1], e[1]);
    else out.push([...e]);
  }
  return out;
}

function percentile(values: number[], p: number): number {
  if (!values.length) return 0;
  const sorted = [...values].sort((a, b) => a - b);
  return sorted[Math.min(sorted.length - 1, Math.floor(sorted.length * p))];
}

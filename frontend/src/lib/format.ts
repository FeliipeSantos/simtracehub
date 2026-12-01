export type Units = "metric" | "imperial";

/** 83456 → "1:23.456" */
export function lapTime(ms: number | null | undefined): string {
  if (ms === null || ms === undefined) return "—";
  const minutes = Math.floor(ms / 60000);
  const seconds = Math.floor((ms % 60000) / 1000);
  const millis = Math.round(ms % 1000);
  return `${minutes}:${String(seconds).padStart(2, "0")}.${String(millis).padStart(3, "0")}`;
}

/** Signed delta: +0.412 / −1.050 */
export function delta(ms: number | null | undefined): string {
  if (ms === null || ms === undefined) return "—";
  if (ms === 0) return "±0.000";
  const sign = ms > 0 ? "+" : "−";
  return `${sign}${(Math.abs(ms) / 1000).toFixed(3)}`;
}

/** 5_400_000 → "1h 30m" */
export function duration(ms: number | null | undefined): string {
  if (!ms) return "0m";
  const totalMinutes = Math.round(ms / 60000);
  const h = Math.floor(totalMinutes / 60);
  const m = totalMinutes % 60;
  return h > 0 ? `${h}h ${m}m` : `${m}m`;
}

export function speed(kph: number | null | undefined, units: Units = "metric"): string {
  if (kph === null || kph === undefined) return "—";
  return units === "imperial" ? `${(kph * 0.621371).toFixed(0)} mph` : `${kph.toFixed(0)} km/h`;
}

export function percent(ratio: number | null | undefined): string {
  if (ratio === null || ratio === undefined) return "—";
  return `${(ratio * 100).toFixed(1)}%`;
}

export function dateTime(iso: string | null | undefined, timeZone = "UTC"): string {
  if (!iso) return "—";
  try {
    return new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short", timeZone }).format(new Date(iso));
  } catch {
    return new Date(iso).toLocaleString("pt-BR");
  }
}

export function date(iso: string | null | undefined, timeZone = "UTC"): string {
  if (!iso) return "—";
  try {
    return new Intl.DateTimeFormat("pt-BR", { dateStyle: "medium", timeZone }).format(new Date(iso));
  } catch {
    return new Date(iso).toLocaleDateString("pt-BR");
  }
}

export function relative(iso: string | null | undefined): string {
  if (!iso) return "nunca";
  const diff = Date.now() - new Date(iso).getTime();
  const minutes = Math.round(diff / 60000);
  if (minutes < 1) return "agora";
  if (minutes < 60) return `há ${minutes} min`;
  const hours = Math.round(minutes / 60);
  if (hours < 24) return `há ${hours} h`;
  const days = Math.round(hours / 24);
  return `há ${days} d`;
}

/** Catalog entries are created from codes; show the name when curated, else a readable code. */
export function label(ref: { code: string; name: string } | undefined): string {
  if (!ref) return "—";
  return ref.name && ref.name !== ref.code ? ref.name : ref.code.replace(/[-_]+/g, " ");
}

export const sessionTypeLabel: Record<string, string> = {
  practice: "Treino",
  qualifying: "Classificação",
  race: "Corrida",
  hotlap: "Hotlap",
  "time-trial": "Prova de tempo",
};

/** Games whose sectors are worked out by the platform, with the explanation shown next to them. */
export function sectorNote(simulator: string): string | null {
  return simulator === "gt7"
    ? "O GT7 não informa setores: a pista é dividida em três partes iguais, com o cronômetro do jogo. Não são os setores mostrados no jogo."
    : null;
}

/** Simulator code → display name. */
export const simulatorNames: Record<string, string> = {
  ams2: "Automobilista 2",
  acc: "Assetto Corsa Competizione",
  ac: "Assetto Corsa",
  iracing: "iRacing",
  r3e: "RaceRoom Racing Experience",
  "f1-25": "EA SPORTS F1 25 / 26",
  gt7: "Gran Turismo 7",
};

export function simulatorName(ref: { code: string; name: string } | undefined): string {
  if (!ref) return "—";
  return simulatorNames[ref.code] ?? displayName(ref);
}

/** "red-bull-ring" / "red bull ring" → "Red Bull Ring" */
export function titleCase(value: string): string {
  return value
    .replace(/[-_]+/g, " ")
    .split(" ")
    .filter(Boolean)
    .map((w) => (w.length <= 3 && /\d/.test(w) ? w.toUpperCase() : w[0].toUpperCase() + w.slice(1)))
    .join(" ");
}

/** Catalog name for display: as curated ("Porsche 911 GT3 R (992) '22"), or a readable version of the code. */
export function prettyName(value: string): string {
  return /^[a-z0-9._-]+$/.test(value) ? titleCase(value) : value;
}

export function displayName(ref: { code: string; name: string } | undefined): string {
  return ref ? prettyName(ref.name || ref.code) : "—";
}

/** 305000 → "00:05:05" */
export function clock(ms: number | null | undefined): string {
  const total = Math.max(0, Math.round((ms ?? 0) / 1000));
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  return [h, m, s].map((v) => String(v).padStart(2, "0")).join(":");
}

/** 117135 → "01:57.135" (fixed width) */
export function lapTimePadded(ms: number | null | undefined): string {
  if (ms === null || ms === undefined) return "—";
  const minutes = Math.floor(ms / 60000);
  const seconds = Math.floor((ms % 60000) / 1000);
  return `${String(minutes).padStart(2, "0")}:${String(seconds).padStart(2, "0")}.${String(Math.round(ms % 1000)).padStart(3, "0")}`;
}

/** ISO-like local date time: "2026-11-26 23:25" in the user time zone. */
export function isoDateTime(iso: string | null | undefined, timeZone = "UTC"): string {
  if (!iso) return "—";
  try {
    const parts = new Intl.DateTimeFormat("en-CA", {
      timeZone, year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", hourCycle: "h23",
    }).formatToParts(new Date(iso));
    const get = (t: string) => parts.find((p) => p.type === t)?.value ?? "";
    return `${get("year")}-${get("month")}-${get("day")} ${get("hour")}:${get("minute")}`;
  } catch {
    return iso.slice(0, 16).replace("T", " ");
  }
}

/** "29/11 18:15" in the user time zone. */
export function shortDateTime(iso: string, timeZone = "UTC"): string {
  const text = isoDateTime(iso, timeZone);
  return `${text.slice(8, 10)}/${text.slice(5, 7)} ${text.slice(11)}`;
}

/** Sector time: "32.650" under a minute, "01:49.655" above. */
export function sectorTime(ms: number | null | undefined): string {
  if (ms === null || ms === undefined) return "—";
  return ms < 60000 ? (ms / 1000).toFixed(3) : lapTimePadded(ms);
}

/** Laps that do not measure pace. */
export const lapKindLabel: Record<string, { label: string; hint: string }> = {
  out: { label: "Saída do box", hint: "A volta começou no box." },
  in: { label: "Entrada no box", hint: "A volta terminou no box." },
  pit: { label: "Parada no box", hint: "O carro passou pelo box durante a volta." },
  start: { label: "Largada", hint: "Primeira volta da corrida." },
  caution: { label: "Amarela", hint: "Bandeira amarela ou safety car durante a volta." },
};

/** Short simulator labels for filters and tags. */
export const simulatorShortNames: Record<string, string> = {
  ams2: "AMS2",
  ac: "AC",
  acc: "ACC",
  iracing: "iRacing",
  "f1-25": "F1 25 / 26",
  gt7: "GT7",
  r3e: "R3E",
};

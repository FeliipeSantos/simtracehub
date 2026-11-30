"use client";

import { ApiError } from "@/lib/api";
import type { TelemetrySeries } from "@/types/api";

/**
 * Packed lap telemetry: every sample of a lap in a compact column-oriented binary format, gzip-compressed.
 * Decoder for backend/SimTraceHub.Application/Telemetry/LapTelemetryCodec.cs (format "STL1"): keep both in sync.
 */

export type LoadStage = "download" | "decompress" | "decode";
export type LoadProgress = { stage: LoadStage; /** 0..1 across all stages */ ratio: number };

const EXTRA_PREFIX = "x:";

/** Downloads, decompresses and decodes one lap. maxPoints down-samples (every k-th sample) like the JSON endpoint did. */
export async function loadPackedLap(
  path: string,
  options: { maxPoints?: number; onProgress?: (p: LoadProgress) => void; signal?: AbortSignal } = {},
): Promise<TelemetrySeries> {
  const { onProgress, maxPoints, signal } = options;
  onProgress?.({ stage: "download", ratio: 0 });

  let res: Response;
  try {
    res = await fetch(`/bff/api/${path}`, { credentials: "same-origin", signal });
  } catch (e) {
    if ((e as Error).name === "AbortError") throw e;
    throw new ApiError(0, { title: "Sem conexão", detail: "Não foi possível falar com o servidor." });
  }
  if (!res.ok) {
    const text = await res.text().catch(() => "");
    let problem = { title: res.statusText };
    try {
      problem = text ? JSON.parse(text) : problem;
    } catch {
      /* not JSON */
    }
    throw new ApiError(res.status, problem);
  }

  const compressed = await readWithProgress(res, Number(res.headers.get("X-Packed-Bytes")) || 0, (r) =>
    onProgress?.({ stage: "download", ratio: r * 0.6 }),
  );
  onProgress?.({ stage: "decompress", ratio: 0.6 });
  // Yield so the stage text is painted before the (synchronous) decode.
  await new Promise((r) => setTimeout(r, 0));
  const raw = await gunzip(compressed);
  onProgress?.({ stage: "decode", ratio: 0.85 });
  await new Promise((r) => setTimeout(r, 0));
  const series = decode(raw, maxPoints);
  onProgress?.({ stage: "decode", ratio: 1 });
  return series;
}

async function readWithProgress(res: Response, total: number, onRatio: (r: number) => void): Promise<Uint8Array<ArrayBuffer>> {
  if (!res.body) return new Uint8Array(await res.arrayBuffer());
  const reader = res.body.getReader();
  const chunks: Uint8Array[] = [];
  let received = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    chunks.push(value);
    received += value.length;
    if (total > 0) onRatio(Math.min(1, received / total));
  }
  const out = new Uint8Array(received);
  let offset = 0;
  for (const c of chunks) {
    out.set(c, offset);
    offset += c.length;
  }
  onRatio(1);
  return out;
}

async function gunzip(data: Uint8Array<ArrayBuffer>): Promise<Uint8Array> {
  const stream = new Blob([data]).stream().pipeThrough(new DecompressionStream("gzip"));
  return new Uint8Array(await new Response(stream).arrayBuffer());
}

/** Decodes the uncompressed "STL1" payload into the same shape as the JSON telemetry series. */
export function decode(buf: Uint8Array, maxPoints?: number): TelemetrySeries {
  let pos = 0;
  const view = new DataView(buf.buffer, buf.byteOffset, buf.byteLength);
  const fail = (): never => {
    throw new Error("Telemetria compactada inválida.");
  };
  const byte = () => (pos < buf.length ? buf[pos++] : fail());
  // Varints are read as plain numbers: values stay far below 2^53.
  const varuint = () => {
    let result = 0;
    let mul = 1;
    for (let i = 0; i < 10; i++) {
      const b = byte();
      result += (b & 0x7f) * mul;
      if (b < 0x80) return result;
      mul *= 128;
    }
    return fail();
  };
  const zigzag = () => {
    const u = varuint();
    return u % 2 === 0 ? u / 2 : -(u + 1) / 2;
  };

  if (byte() !== 0x53 || byte() !== 0x54 || byte() !== 0x4c || byte() !== 0x31) fail(); // "STL1"
  const n = varuint();
  const lapNumber = zigzag();
  if (pos + 8 > buf.length) fail();
  let t = Number(view.getBigInt64(pos, true));
  pos += 8;

  const timeUs = new Float64Array(n);
  for (let i = 0; i < n; i++) {
    if (i > 0) t += zigzag();
    timeUs[i] = t;
  }

  const channels: Record<string, (number | null)[]> = {};
  const count = byte();
  const decoder = new TextDecoder();
  for (let c = 0; c < count; c++) {
    const len = byte();
    if (pos + len > buf.length) fail();
    const name = decoder.decode(buf.subarray(pos, pos + len));
    pos += len;
    const exp = (byte() << 24) >> 24; // signed byte
    const bitmapLen = (n + 7) >> 3;
    if (pos + bitmapLen > buf.length) fail();
    const bitmap = buf.subarray(pos, pos + bitmapLen);
    pos += bitmapLen;
    const scale = 10 ** exp;
    const decimals = Math.max(0, -exp);
    const values: (number | null)[] = new Array(n).fill(null);
    let q = 0;
    for (let i = 0; i < n; i++) {
      if ((bitmap[i >> 3] & (1 << (i & 7))) === 0) continue;
      q += zigzag();
      values[i] = Number((q * scale).toFixed(decimals));
    }
    channels[name.startsWith(EXTRA_PREFIX) ? name.slice(EXTRA_PREFIX.length) : name] = values;
  }

  const stride = maxPoints && n > maxPoints ? Math.ceil(n / maxPoints) : 1;
  const pick = <T,>(arr: ArrayLike<T>) => {
    const out: T[] = [];
    for (let i = 0; i < arr.length; i += stride) out.push(arr[i]);
    return out;
  };
  const picked = pick(timeUs);
  return {
    sessionId: "",
    lap: lapNumber,
    totalSamples: n,
    returnedSamples: picked.length,
    time: picked.map((us) => new Date(us / 1000).toISOString()),
    lapNumber: picked.map(() => lapNumber),
    channels: Object.fromEntries(Object.entries(channels).map(([k, v]) => [k, pick(v)])),
  };
}

"use client";

import { loadPackedLap } from "@/lib/packed-telemetry";
import type { Lap, SessionSummary, TelemetrySeries } from "@/types/api";

/** Telemetry channels exported for a lap: column/channel name, unit and how to read it from the series. */
type ExportChannel = { csv: string; motec: string; short: string; unit: string; decimals: number; read: (s: TelemetrySeries, i: number) => number | null };

const num = (v: number | null | undefined) => (v === null || v === undefined || !Number.isFinite(v) ? null : v);
const pct = (v: number | null | undefined) => (num(v) === null ? null : v! * 100);

const CHANNELS: ExportChannel[] = [
  { csv: "distance_m", motec: "Lap Distance", short: "LapDist", unit: "m", decimals: 1, read: (s, i) => num(s.channels.distance?.[i]) },
  { csv: "speed_kmh", motec: "Ground Speed", short: "Speed", unit: "km/h", decimals: 1, read: (s, i) => num(s.channels.speed?.[i]) },
  { csv: "throttle_pct", motec: "Throttle Pos", short: "Thr", unit: "%", decimals: 1, read: (s, i) => pct(s.channels.throttle?.[i]) },
  { csv: "brake_pct", motec: "Brake Pos", short: "Brk", unit: "%", decimals: 1, read: (s, i) => pct(s.channels.brake?.[i]) },
  { csv: "gear", motec: "Gear", short: "Gear", unit: "", decimals: 0, read: (s, i) => num(s.channels.gear?.[i]) },
  { csv: "rpm", motec: "Engine RPM", short: "RPM", unit: "rpm", decimals: 0, read: (s, i) => num(s.channels.rpm?.[i]) },
  {
    csv: "steering",
    motec: "Steering Angle",
    short: "Steer",
    unit: "",
    decimals: 1,
    read: (s, i) => num(s.channels.steering?.[i]) ?? pct(s.channels.steerInput?.[i]),
  },
  { csv: "tyre_temp_fl_c", motec: "Tyre Temp FL", short: "TTFL", unit: "C", decimals: 1, read: (s, i) => num(s.channels.tyreTempFL?.[i]) },
  { csv: "tyre_temp_fr_c", motec: "Tyre Temp FR", short: "TTFR", unit: "C", decimals: 1, read: (s, i) => num(s.channels.tyreTempFR?.[i]) },
  { csv: "tyre_temp_rl_c", motec: "Tyre Temp RL", short: "TTRL", unit: "C", decimals: 1, read: (s, i) => num(s.channels.tyreTempRL?.[i]) },
  { csv: "tyre_temp_rr_c", motec: "Tyre Temp RR", short: "TTRR", unit: "C", decimals: 1, read: (s, i) => num(s.channels.tyreTempRR?.[i]) },
  { csv: "pos_x_m", motec: "Car Pos X", short: "PosX", unit: "m", decimals: 2, read: (s, i) => num(s.channels.posX?.[i]) },
  { csv: "pos_y_m", motec: "Car Pos Y", short: "PosY", unit: "m", decimals: 2, read: (s, i) => num(s.channels.posY?.[i]) },
  { csv: "pos_z_m", motec: "Car Pos Z", short: "PosZ", unit: "m", decimals: 2, read: (s, i) => num(s.channels.posZ?.[i]) },
  // As the game reports them (the sign of the accelerations differs between games).
  { csv: "g_lat", motec: "G Force Lat", short: "GLat", unit: "G", decimals: 2, read: (s, i) => num(s.channels.gLat?.[i]) },
  { csv: "g_long", motec: "G Force Long", short: "GLong", unit: "G", decimals: 2, read: (s, i) => num(s.channels.gLong?.[i]) },
  { csv: "yaw_rate_rad_s", motec: "Yaw Rate", short: "Yaw", unit: "rad/s", decimals: 3, read: (s, i) => num(s.channels.yaw?.[i]) },
  { csv: "abs_pct", motec: "ABS Active", short: "ABS", unit: "%", decimals: 0, read: (s, i) => pct(s.channels.abs?.[i]) },
  { csv: "tc_pct", motec: "TC Active", short: "TC", unit: "%", decimals: 0, read: (s, i) => pct(s.channels.tc?.[i]) },
  { csv: "fuel_l", motec: "Fuel Level", short: "Fuel", unit: "l", decimals: 2, read: (s, i) => num(s.channels.fuel?.[i]) },
  { csv: "fuel_kg", motec: "Fuel Mass", short: "FuelKg", unit: "kg", decimals: 2, read: (s, i) => num(s.channels.fuelKg?.[i]) },
  ...perWheel("wheel", "wheel_speed", "Wheel Speed", "WSpd", "", 1),
  ...perWheel("brakeTemp", "brake_temp_c", "Brake Temp", "BT", "C", 0),
  ...perWheel("tyrePress", "tyre_press_psi", "Tyre Pres", "TP", "psi", 1),
  ...perWheel("tyreWear", "tyre_wear_pct", "Tyre Wear", "TW", "%", 1),
];

function perWheel(channel: string, csv: string, motec: string, short: string, unit: string, decimals: number): ExportChannel[] {
  return ["FL", "FR", "RL", "RR"].map((w) => ({
    csv: `${csv}_${w.toLowerCase()}`,
    motec: `${motec} ${w}`,
    short: `${short}${w}`,
    unit,
    decimals,
    read: (s, i) => num(s.channels[`${channel}${w}`]?.[i]),
  }));
}


export type LapExportFormat = "csv" | "csvy" | "motec";

/** Downloads the full-resolution telemetry of one lap in the chosen format. */
export async function exportLap(session: SessionSummary, lap: Lap, format: LapExportFormat) {
  // Every sample of the lap (packed binary, decoded in the browser).
  const series = holdSlow(await loadPackedLap(`sessions/${session.id}/laps/${lap.lapNumber}/telemetry/packed`));
  if (series.time.length === 0) throw new Error("Esta volta não tem amostras de telemetria.");
  // Only channels the game actually sent.
  const channels = CHANNELS.filter((c) => series.time.some((_, i) => c.read(series, i) !== null));
  const base = `simtracehub-${session.track.code}-${session.car.code}-volta-${lap.lapNumber}`;

  if (format === "motec") {
    download(new Blob([toMotecLd(session, lap, series, channels)], { type: "application/octet-stream" }), `${base}.ld`);
    return;
  }
  const csv = toCsv(series, channels);
  if (format === "csv") download(new Blob([csv], { type: "text/csv;charset=utf-8" }), `${base}.csv`);
  else download(new Blob([`${csvyHeader(session, lap, series, channels)}${csv}`], { type: "text/csv;charset=utf-8" }), `${base}.csvy`);
}

/** Channels sent a few times per second keep their last value until the next one. */
function holdSlow(s: TelemetrySeries): TelemetrySeries {
  const slow = /^(brakeTemp|tyrePress|tyreWear|fuel)/;
  const channels = Object.fromEntries(
    Object.entries(s.channels).map(([name, values]) => {
      if (!slow.test(name)) return [name, values];
      let last: number | null = null;
      return [name, values.map((v) => (num(v) === null ? last : (last = v)))];
    }),
  );
  return { ...s, channels };
}

function toCsv(s: TelemetrySeries, channels: ExportChannel[]) {
  const t0 = Date.parse(s.time[0]);
  const lines = [["time_s", ...channels.map((c) => c.csv)].join(",")];
  s.time.forEach((t, i) => {
    const values = channels.map((c) => {
      const v = c.read(s, i);
      return v === null ? "" : v.toFixed(c.decimals);
    });
    lines.push([((Date.parse(t) - t0) / 1000).toFixed(3), ...values].join(","));
  });
  return `${lines.join("\n")}\n`;
}

/** CSVY: the CSV preceded by a YAML block describing the lap and the columns. */
function csvyHeader(session: SessionSummary, lap: Lap, s: TelemetrySeries, channels: ExportChannel[]) {
  const q = (v: string) => JSON.stringify(v);
  const y = [
    "---",
    "name: SimTraceHub lap telemetry",
    `simulator: ${q(session.simulator.code)}`,
    `track: ${q(session.track.name || session.track.code)}`,
    `car: ${q(session.car.name || session.car.code)}`,
    `session_type: ${q(session.sessionType ?? "")}`,
    `session_started_at: ${q(session.startedAt)}`,
    `lap_number: ${lap.lapNumber}`,
    `lap_time_ms: ${lap.lapTimeMs ?? "null"}`,
    `valid: ${lap.isValid}`,
    `sector_times_ms: [${lap.sectorTimesMs.join(", ")}]`,
    `track_condition: ${lap.trackCondition ? q(lap.trackCondition) : "null"}`,
    `tyre_compound: ${lap.tyreCompound ? q(lap.tyreCompound) : "null"}`,
    `air_temp_c: ${lap.airTempC ?? "null"}`,
    `track_temp_c: ${lap.trackTempC ?? "null"}`,
    `samples: ${s.time.length}`,
    "schema:",
    "  fields:",
    "    - name: time_s",
    "      type: number",
    "      unit: s",
    ...channels.flatMap((c) => [`    - name: ${c.csv}`, "      type: number", ...(c.unit ? [`      unit: ${q(c.unit)}`] : [])]),
    "---",
  ];
  return `${y.join("\n")}\n`;
}

function download(blob: Blob, filename: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

// ---------------------------------------------------------------------------------------------
// MoTeC i2 log (.ld). Layout as documented by the open-source "ldparser" project: a fixed header,
// event / venue / vehicle blocks, a linked list of channel descriptors and the channel data.
// All channels are written as float32 at a common rate (samples resampled on time).
// ---------------------------------------------------------------------------------------------

const HEAD_SIZE = 1762;
const EVENT_SIZE = 1154;
const VENUE_SIZE = 1100;
const VEHICLE_SIZE = 260;
const CHAN_SIZE = 124;
const RATE_HZ = 60;

class Writer {
  readonly view: DataView;
  readonly bytes: Uint8Array<ArrayBuffer>;
  constructor(size: number) {
    this.bytes = new Uint8Array(size);
    this.view = new DataView(this.bytes.buffer);
  }
  u16(at: number, v: number) {
    this.view.setUint16(at, v, true);
  }
  i16(at: number, v: number) {
    this.view.setInt16(at, v, true);
  }
  u32(at: number, v: number) {
    this.view.setUint32(at, v, true);
  }
  f32(at: number, v: number) {
    this.view.setFloat32(at, v, true);
  }
  /** Fixed-size ASCII field (truncated, zero padded). */
  str(at: number, value: string, size: number) {
    const ascii = value.normalize("NFD").replace(/[^\x20-\x7e]/g, "");
    for (let i = 0; i < Math.min(ascii.length, size - 1); i++) this.bytes[at + i] = ascii.charCodeAt(i);
  }
}

function toMotecLd(session: SessionSummary, lap: Lap, s: TelemetrySeries, channels: ExportChannel[]): Uint8Array<ArrayBuffer> {
  // Resample every channel at RATE_HZ over the lap (nearest earlier sample).
  const times = s.time.map((t) => Date.parse(t));
  const t0 = times[0];
  const duration = (times[times.length - 1] - t0) / 1000;
  const n = Math.max(1, Math.floor(duration * RATE_HZ) + 1);
  const index: number[] = new Array(n);
  let j = 0;
  for (let k = 0; k < n; k++) {
    const target = t0 + (k * 1000) / RATE_HZ;
    while (j + 1 < times.length && times[j + 1] <= target) j++;
    index[k] = j;
  }

  const eventPtr = HEAD_SIZE;
  const venuePtr = eventPtr + EVENT_SIZE;
  const vehiclePtr = venuePtr + VENUE_SIZE;
  const metaPtr = vehiclePtr + VEHICLE_SIZE;
  const dataPtr = metaPtr + CHAN_SIZE * channels.length;
  const w = new Writer(dataPtr + channels.length * n * 4);

  const started = new Date(session.startedAt);
  const pad = (v: number) => String(v).padStart(2, "0");
  const date = `${pad(started.getDate())}/${pad(started.getMonth() + 1)}/${started.getFullYear()}`;
  const time = `${pad(started.getHours())}:${pad(started.getMinutes())}:${pad(started.getSeconds())}`;

  // Header
  w.u32(0, 0x40);
  w.u32(8, metaPtr);
  w.u32(12, dataPtr);
  w.u32(36, eventPtr);
  w.u16(64, 1);
  w.u16(66, 0x4240);
  w.u16(68, 0xf);
  w.u32(70, 0x1f44);
  w.str(74, "ADL", 8);
  w.u16(82, 420);
  w.u16(84, 0xadb0);
  w.u32(86, channels.length);
  w.str(94, date, 16);
  w.str(126, time, 16);
  w.str(158, "SimTraceHub", 64); // driver
  w.str(222, session.car.name || session.car.code, 64); // vehicle id
  w.str(350, session.track.name || session.track.code, 64); // venue
  w.u32(1502, 0xc81a4);
  w.str(1572, `Volta ${lap.lapNumber}`, 64); // short comment

  // Event, venue, vehicle
  w.str(eventPtr, session.simulator.name || session.simulator.code, 64);
  w.str(eventPtr + 64, session.sessionType ?? "", 64);
  w.str(eventPtr + 128, `SimTraceHub - volta ${lap.lapNumber}`, 1024);
  w.u16(eventPtr + 1152, venuePtr);
  w.str(venuePtr, session.track.name || session.track.code, 64);
  w.u16(venuePtr + 1098, vehiclePtr);
  w.str(vehiclePtr, session.car.name || session.car.code, 64);

  // Channel descriptors (doubly linked list) and data
  channels.forEach((c, ci) => {
    const at = metaPtr + ci * CHAN_SIZE;
    const data = dataPtr + ci * n * 4;
    w.u32(at, ci === 0 ? 0 : at - CHAN_SIZE);
    w.u32(at + 4, ci === channels.length - 1 ? 0 : at + CHAN_SIZE);
    w.u32(at + 8, data);
    w.u32(at + 12, n);
    w.u16(at + 16, 0x2ee1 + ci);
    w.u16(at + 18, 0x07); // float
    w.u16(at + 20, 4); // 4 bytes
    w.u16(at + 22, RATE_HZ);
    w.i16(at + 24, 0); // shift
    w.i16(at + 26, 1); // mul
    w.i16(at + 28, 1); // scale
    w.i16(at + 30, 0); // decimal places: values are scaled by 10^-dec when read, so stored as-is
    w.str(at + 32, c.motec, 32);
    w.str(at + 64, c.short, 8);
    w.str(at + 72, c.unit, 12);

    let last = 0;
    for (let k = 0; k < n; k++) {
      const v = c.read(s, index[k]);
      if (v !== null) last = v;
      w.f32(data + k * 4, last);
    }
  });

  return w.bytes;
}

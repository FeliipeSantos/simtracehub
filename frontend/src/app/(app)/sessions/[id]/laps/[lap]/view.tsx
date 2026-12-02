"use client";

import Link from "next/link";
import { useParams, useSearchParams } from "next/navigation";
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { ChartStack, LegendKey, SeriesChip, TraceChart, type ChartSeries, type Domain, type ShownLap } from "@/components/trace-charts";
import { AddLapModal } from "@/components/add-lap-modal";
import { CursorPanel, InsightList, Panel, ReplayBar, SegmentTable, SummaryTable, type SyncMode } from "@/components/lap-analysis";
import { LapConditions } from "@/components/lap-conditions";
import { TrackMap } from "@/components/track-map";
import { cx, ErrorState, Loading, Skeleton } from "@/components/ui";
import { useUnits, useUser } from "@/components/user-context";
import { api, useApi } from "@/lib/api";
import { displayName, lapTimePadded, sectorNote, sectorTime, sessionTypeLabel, simulatorName } from "@/lib/format";
import { alignTo, deltaAgainst, interpolate, segmentAt, segmentsOf, segmentStats, summarize, type Segment } from "@/lib/lap-analysis";
import { lapInsights } from "@/lib/lap-insights";
import { lapKey, tracesToCsv, useLapTraces, type LapRef } from "@/lib/lap-trace";
import type { LoadProgress } from "@/lib/packed-telemetry";
import type { Lap, LapCandidate, SessionDetail, SessionSummary, TrackLimits } from "@/types/api";
import { scrollMotion } from "@/lib/motion";

const LAP_COLORS = ["#f5a524", "#38bdf8", "#f472b6", "#a3e635"];
const MAX_LAPS = 4;

const TYRES = [
  { channel: "tyreFL", name: "DE", short: "FL", color: "#ededed", title: "Dianteiro esquerdo" },
  { channel: "tyreFR", name: "DD", short: "FR", color: "#4cc38a", title: "Dianteiro direito" },
  { channel: "tyreRL", name: "TE", short: "RL", color: "#f5a524", title: "Traseiro esquerdo" },
  { channel: "tyreRR", name: "TD", short: "RR", color: "#e5484d", title: "Traseiro direito" },
] as const;

const WHEELS = TYRES.map((t) => t.short);

type ChartId = "delta" | "speed" | "pedals" | "engine" | "steer" | "tyres" | "g" | "aids" | "brakes" | "pressure" | "wear" | "fuel";
/** Off until the driver turns them on: they change slowly and would push the main charts down. */
const START_HIDDEN: ChartId[] = ["brakes", "pressure", "wear", "fuel"];
const CHART_NAMES: Record<ChartId, string> = {
  delta: "Delta de tempo",
  speed: "Velocidade",
  pedals: "Acelerador e freio",
  engine: "Marcha e RPM",
  steer: "Volante",
  tyres: "Temperatura dos pneus",
  g: "Forças G",
  aids: "ABS e controle de tração",
  brakes: "Temperatura dos freios",
  pressure: "Pressão dos pneus",
  wear: "Desgaste dos pneus",
  fuel: "Combustível",
};

/** Remounts per lap so state (added laps, zoom) never leaks between laps. */
export function LapDetailView() {
  const { id, lap } = useParams<{ id: string; lap: string }>();
  // ?add=<lapId> opens the lap already compared with another lap (e.g. from the classifications).
  const add = useSearchParams().get("add");
  return <LapDetail key={`${id}:${lap}`} sessionId={id} lapNumber={Number(lap)} addLapId={add} />;
}

/** A lap in the view, with its session and driver (other drivers' laps come from the comparison list). */
type LapInfo = { lap: Lap; session: SessionSummary; driver?: string; isMine?: boolean };

function LapDetail({ sessionId, lapNumber, addLapId }: { sessionId: string; lapNumber: number; addLapId: string | null }) {
  const { units } = useUnits();
  const user = useUser();
  const detail = useApi<SessionDetail>(`sessions/${sessionId}`);

  const mainRef: LapRef = { sessionId, lapNumber };
  const [refs, setRefs] = useState<LapRef[]>([mainRef]);
  const [refKey, setRefKey] = useState(lapKey(mainRef));
  const [zoom, setZoom] = useState<Domain | null>(null);
  const [hover, setHover] = useState<number | null>(null);
  const [hidden, setHidden] = useState<ChartId[]>(START_HIDDEN);
  const [notice, setNotice] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);
  // Laps added from other sessions (lap + session), keyed like the refs.
  const [extra, setExtra] = useState<Record<string, LapInfo>>({});
  const [sync, setSync] = useState<SyncMode>("place");
  const [playing, setPlaying] = useState(false);
  const { traces, progress } = useLapTraces(refs);

  // A lap requested through ?add= joins the comparison once its details arrive.
  useEffect(() => {
    if (!addLapId) return;
    let cancelled = false;
    api<LapCandidate>(`comparison/laps/${addLapId}`)
      .then((c) => {
        if (cancelled) return;
        const ref: LapRef = c.isMine
          ? { sessionId: c.lap.sessionId, lapNumber: c.lap.lapNumber }
          : { sessionId: c.lap.sessionId, lapNumber: c.lap.lapNumber, lapId: c.lap.id };
        if (c.lap.sessionId !== sessionId) setExtra((cur) => ({ ...cur, [lapKey(ref)]: c }));
        setRefs((cur) => (cur.some((x) => lapKey(x) === lapKey(ref)) || cur.length >= MAX_LAPS ? cur : [...cur, ref]));
      })
      .catch(() => {
        /* lap not visible any more (driver stopped sharing): open without it */
      });
    return () => {
      cancelled = true;
    };
  }, [addLapId, sessionId]);

  // Track limits: drawn on the map when registered; otherwise the driver can ask for them.
  const trackId = detail.data?.session.track.id ?? null;
  const limits = useApi<TrackLimits>(trackId ? `tracks/${trackId}/limits` : null);
  const [limitsAfterRequest, setLimitsAfterRequest] = useState<TrackLimits | null>(null);
  const [limitsBusy, setLimitsBusy] = useState(false);
  const [limitsError, setLimitsError] = useState<string | null>(null);
  const limitsState = limitsAfterRequest ?? limits.data ?? null;

  async function requestLimits() {
    if (!trackId) return;
    setLimitsBusy(true);
    setLimitsError(null);
    try {
      setLimitsAfterRequest(await api<TrackLimits>(`tracks/${trackId}/limit-requests`, { method: "POST" }));
    } catch (e) {
      setLimitsError((e as Error).message || "Não foi possível enviar a solicitação.");
    } finally {
      setLimitsBusy(false);
    }
  }

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") setZoom(null);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  function info(r: LapRef): LapInfo | undefined {
    if (r.sessionId === sessionId && detail.data) {
      const l = detail.data.laps.find((x) => x.lapNumber === r.lapNumber);
      return l ? { lap: l, session: detail.data.session } : undefined;
    }
    return extra[lapKey(r)];
  }

  const loaded: ShownLap[] = useMemo(() => {
    const out: ShownLap[] = [];
    refs.forEach((r, i) => {
      const t = traces[lapKey(r)];
      if (!t || t instanceof Error) return;
      const l =
        r.sessionId === sessionId ? detail.data?.laps.find((x) => x.lapNumber === r.lapNumber) : extra[lapKey(r)]?.lap;
      out.push({ key: lapKey(r), color: LAP_COLORS[i], trace: t, label: l?.lapTimeMs ? lapTimePadded(l.lapTimeMs) : `Volta ${r.lapNumber}` });
    });
    return out;
  }, [refs, traces, detail.data, extra, sessionId]);

  // Everything that compares laps: where each one is on the reference, the running delta and the figures per segment.
  const analysis = useMemo(() => {
    const ref = loaded.find((l) => l.key === refKey) ?? loaded[0];
    if (!ref || ref.trace.samples < 50) return null;
    const segments = segmentsOf(ref.trace);
    const aligned = Object.fromEntries(loaded.map((l) => [l.key, alignTo(l.trace, ref.trace)]));
    return {
      ref,
      segments,
      aligned,
      laps: loaded.map((l) =>
        loaded.length > 1
          ? { ...l, trace: { ...l.trace, channels: { ...l.trace.channels, delta: deltaAgainst(l.trace, ref.trace, aligned[l.key]) } } }
          : l,
      ),
      stats: Object.fromEntries(loaded.map((l) => [l.key, segmentStats(l.trace, aligned[l.key], segments)])),
      summaries: Object.fromEntries(loaded.map((l) => [l.key, summarize(l.trace)])),
    };
  }, [loaded, refKey]);
  const shown = analysis?.laps ?? loaded;
  const mainKey = lapKey({ sessionId, lapNumber });
  const insights = useMemo(() => {
    const l = loaded.find((x) => x.key === mainKey);
    return l ? lapInsights(l.trace) : [];
  }, [loaded, mainKey]);

  // In the charts every lap is drawn at the place of the track of the main lap, so the cursor reads the same place on all.
  // Memoised: it maps every sample of every compared lap, and the view renders again on every cursor move.
  const chartLaps = useMemo(() => {
    if (!analysis) return shown;
    const main = shown.find((l) => l.key === mainKey);
    const toMainX = (x: number) => (main ? interpolate(analysis.aligned[mainKey], main.trace.x, x) : x);
    return shown.map((l) => (l.key === mainKey ? l : { ...l, trace: { ...l.trace, x: Array.from(analysis.aligned[l.key], toMainX) } }));
  }, [shown, analysis, mainKey]);

  if (detail.loading && !detail.data) return <Loading />;
  if (detail.error) {
    return detail.error.status === 404 ? (
      <ErrorState error={new Error("Sessão não encontrada ou sem permissão de acesso.")} />
    ) : (
      <ErrorState error={detail.error} onRetry={detail.reload} />
    );
  }
  if (!detail.data) return null;

  const s = detail.data.session;
  const main = info(mainRef);
  if (!main) return <ErrorState error={new Error(`A volta ${lapNumber} não existe nesta sessão.`)} />;

  const mainError = traces[lapKey(mainRef)] instanceof Error ? (traces[lapKey(mainRef)] as Error) : null;
  if (!traces[lapKey(mainRef)]) {
    return (
      <>
        <div className="mb-4 flex flex-wrap items-center gap-2 text-sm leading-[1.6]">
          <Link href={`/sessions/${sessionId}`} className="inline-flex min-h-9 items-center text-[13px] text-muted transition-colors hover:text-text">
            ← Sessão
          </Link>
          <span className="mx-1 text-muted">/</span>
          <span className="font-semibold text-text">Volta {lapNumber}</span>
        </div>
        <TelemetryLoading progress={progress[lapKey(mainRef)]} />
      </>
    );
  }
  const rows = refs.map((r, i) => ({ ref: r, key: lapKey(r), color: LAP_COLORS[i], info: info(r) }));
  const refRow = rows.find((r) => r.key === refKey) ?? rows[0];
  const refTime = refRow.info?.lap.lapTimeMs ?? null;

  // Best clean sectors: the session's valid laps plus the shown ones.
  const cleanLaps = [...detail.data.laps, ...rows.map((r) => r.info?.lap).filter((l): l is Lap => !!l)].filter((l) => l.isValid && l.lapTimeMs);
  const sectorCount = Math.max(0, ...rows.map((r) => r.info?.lap.sectorTimesMs.length ?? 0));
  const bestSectors = Array.from({ length: sectorCount }, (_, i) => {
    const v = cleanLaps.map((l) => l.sectorTimesMs[i]).filter((x): x is number => x !== undefined && x > 0);
    return v.length ? Math.min(...v) : null;
  });

  const maxX = Math.max(0, ...shown.map((l) => l.trace.x[l.trace.x.length - 1] ?? 0));
  const domain: Domain = zoom ?? [0, maxX || 1];
  const axis = shown[0]?.trace.axis ?? "distance";
  const steerUnit = shown[0]?.trace.steerUnit ?? "%";
  const toSpeed = units === "imperial" ? (v: number) => v * 0.621371 : undefined;

  /** One line per wheel, on one scale, with the colours of the tyre chart. */
  const wheelChart = (id: ChartId, title: string, channel: "brakeTemp" | "press" | "wear", unit: string, decimals: number, minSpan: number) => ({
    id,
    title,
    legend: TYRES.map((t) => <SeriesChip key={t.name} label={t.name} color={t.color} title={t.title} />),
    legendLayout: "grouped" as const,
    height: 100,
    series: TYRES.map((t, i): ChartSeries => ({ channel: `${channel}${WHEELS[i]}` as ChartSeries["channel"], name: t.short, unit, decimals, color: t.color, scaleGroup: id, minSpan })),
  });

  const charts: { id: ChartId; title: string; legend?: ReactNode; legendLayout?: "inline" | "grouped"; height?: number; series: ChartSeries[] }[] = [
    {
      id: "delta",
      title: "Delta de tempo contra a referência (s)",
      legend: <span>acima de zero: perdendo tempo</span>,
      height: 90,
      series: [{ channel: "delta", name: "", unit: " s", decimals: 3, minSpan: 0.2 }],
    },
    {
      id: "speed",
      title: units === "imperial" ? "Velocidade (mph)" : "Velocidade (km/h)",
      series: [{ channel: "speed", name: "", unit: units === "imperial" ? " mph" : " km/h", map: toSpeed }],
    },
    {
      id: "pedals",
      title: "Acelerador e Freio (%)",
      legend: (
        <>
          <LegendKey label="Acelerador (contínua)" /> • <LegendKey label="Freio (tracejada)" dashed />
        </>
      ),
      series: [
        { channel: "throttle", name: "Acel", unit: "%", domain: [-3, 103] },
        { channel: "brake", name: "Freio", unit: "%", domain: [-3, 103], dashed: true },
      ],
    },
    {
      id: "engine",
      title: "Marcha e RPM do motor",
      legend: (
        <>
          <LegendKey label="RPM (contínua)" /> • <LegendKey label="Marcha (tracejada)" dashed />
        </>
      ),
      series: [
        { channel: "gear", name: "Marcha", unit: "", dashed: true },
        { channel: "rpm", name: "RPM", unit: "" },
      ],
    },
    { id: "steer", title: "Volante", height: 90, series: [{ channel: "steer", name: "Volante", unit: steerUnit, decimals: 1 }] },
    {
      id: "tyres",
      title: "Temp. média dos pneus (°C)",
      legend: TYRES.map((t) => <SeriesChip key={t.name} label={t.name} color={t.color} title={t.title} />),
      legendLayout: "grouped",
      height: 100,
      // One scale for the four tyres (fitted to the data, at least 4 °C tall so noise is not blown up), extra laps dashed.
      series: TYRES.map((t) => ({ channel: t.channel, name: t.short, unit: "°C", decimals: 1, color: t.color, scaleGroup: "tyres", minSpan: 4 })),
    },
    {
      id: "g",
      title: "Forças G",
      legend: (
        <>
          <LegendKey label="Lateral, + à direita (contínua)" /> • <LegendKey label="Longitudinal, + acelerando (tracejada)" dashed />
        </>
      ),
      series: [
        { channel: "gLat", name: "Lat", unit: " g", decimals: 2, scaleGroup: "g" },
        { channel: "gLong", name: "Long", unit: " g", decimals: 2, dashed: true, scaleGroup: "g" },
      ],
    },
    {
      id: "aids",
      title: "Intervenção do ABS e do controle de tração (%)",
      legend: (
        <>
          <LegendKey label="ABS (contínua)" /> • <LegendKey label="TC (tracejada)" dashed />
        </>
      ),
      height: 80,
      series: [
        { channel: "abs", name: "ABS", unit: "%", domain: [-3, 103] },
        { channel: "tc", name: "TC", unit: "%", domain: [-3, 103], dashed: true },
      ],
    },
    wheelChart("brakes", "Temperatura dos freios (°C)", "brakeTemp", "°C", 0, 40),
    wheelChart("pressure", "Pressão dos pneus (psi)", "press", "", 1, 1),
    wheelChart("wear", "Desgaste dos pneus (%)", "wear", "%", 1, 2),
    { id: "fuel", title: `Combustível (${shown[0]?.trace.fuelUnit ?? "L"})`, height: 80, series: [{ channel: "fuel", name: "", unit: ` ${shown[0]?.trace.fuelUnit ?? "L"}`, decimals: 2, minSpan: 1 }] },
  ];
  const hasData = (c: (typeof charts)[number]) =>
    shown.some((l) => c.series.some((x) => l.trace.channels[x.channel]?.some((v) => v !== null && Number.isFinite(v))));
  const available = charts.filter(hasData);

  // Cursor: a place on the main lap. The other laps are at the same place of the track, or at the same instant.
  const mainShown = shown.find((l) => l.key === mainKey);
  const positions: Record<string, number> | null =
    hover === null || !analysis || !mainShown
      ? null
      : Object.fromEntries(
          shown.map((l) => {
            if (l.key === mainKey) return [l.key, hover];
            if (sync === "time") return [l.key, interpolate(l.trace.time, l.trace.x, interpolate(mainShown.trace.x, mainShown.trace.time, hover))];
            return [l.key, interpolate(analysis.aligned[l.key], l.trace.x, interpolate(mainShown.trace.x, analysis.aligned[mainKey], hover))];
          }),
        );
  // Segments are measured on the reference lap; the charts and the cursor, on the main one.
  const toMain = (x: number) => (analysis && mainShown ? interpolate(analysis.aligned[mainKey], mainShown.trace.x, x) : x);
  const toRef = (x: number) => (analysis && mainShown ? interpolate(mainShown.trace.x, analysis.aligned[mainKey], x) : x);
  const mainSegments: Segment[] = (analysis?.segments ?? []).map((g) => ({ ...g, from: toMain(g.from), to: toMain(g.to) }));
  const activeSegment = hover === null ? undefined : segmentAt(analysis?.segments ?? [], toRef(hover))?.label;
  const speedOf = toSpeed ?? ((v: number) => v);
  const speedUnit = units === "imperial" ? "mph" : "km/h";

  /** Zooms the charts to a stretch, with some room around it. */
  function focus(from: number, to: number) {
    const room = Math.max(40, (to - from) * 0.25);
    setZoom([Math.max(0, from - room), Math.min(maxX, to + room)]);
    setHover(from);
    document.getElementById("lap-charts")?.scrollIntoView({ behavior: scrollMotion(), block: "start" });
  }

  const best = detail.data.laps
    .filter((l) => l.isValid && (l.lapTimeMs ?? 0) > 0 && l.lapNumber !== lapNumber)
    .sort((a, b) => a.lapTimeMs! - b.lapTimeMs!)[0];
  const canCompare = best && refs.length < MAX_LAPS && !refs.some((r) => !r.lapId && r.sessionId === sessionId && r.lapNumber === best.lapNumber);
  const visible = available.filter((c) => !hidden.includes(c.id));

  function flash(text: string) {
    setNotice(text);
    window.setTimeout(() => setNotice(null), 3500);
  }

  function download() {
    const csv = tracesToCsv(shown.map((l) => ({ label: l.label, trace: l.trace })));
    const blob = new Blob([`﻿${csv}`], { type: "text/csv;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = `simtracehub-${s.track.code}-volta-${lapNumber}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }

  async function share() {
    try {
      await navigator.clipboard.writeText(window.location.href);
      flash("Link copiado. Ele abre esta volta para quem estiver conectado na sua conta.");
    } catch {
      flash("Não foi possível copiar o link.");
    }
  }

  const leaderboardHref = `/leaderboards/car?tab=personal&game=${encodeURIComponent(s.simulator.code)}&track=${s.track.id}&car=${s.car.id}`;
  const driver = user.data?.displayName ?? "Você";

  return (
    <>
      <div className="mb-4 flex flex-wrap items-center gap-2 text-sm leading-[1.6]">
        <Link href={`/sessions/${sessionId}`} className="inline-flex min-h-9 items-center text-[13px] text-muted transition-colors hover:text-text">
          ← Sessão
        </Link>
        <span className="mx-1 text-muted">/</span>
        <span className="font-semibold text-text">{displayName(s.track)}</span>
        <Tag>{simulatorName(s.simulator)}</Tag>
        <Tag muted>{s.sessionType ? (sessionTypeLabel[s.sessionType] ?? s.sessionType) : "sessão"}</Tag>
        <Link href={leaderboardHref} className="inline-flex min-h-11 items-center rounded-[10px] border border-border-strong bg-[rgba(237,237,237,0.03)] px-[11.2px] py-[3.2px] text-[0.8rem] font-medium text-text transition-colors hover:bg-[rgba(237,237,237,0.07)]">
          Classificações
        </Link>
      </div>

      <section className="fx-card p-4">
        <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
          <h1 className="flex items-center gap-2 text-base leading-[1.2] font-bold text-text">
            <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
              <circle cx="12" cy="12" r="9" />
              <path d="M12 7v5l3 2" />
            </svg>
            Detalhes da volta e tempos de setor
          </h1>
          <p className="text-sm leading-[1.6] text-muted">Melhores setores limpos destacados em roxo</p>
        </div>
        <div className="overflow-x-auto">
          <table className="fx-table fx-table-compact w-full whitespace-nowrap text-left">
            <thead>
              <tr>
                <th className="w-8" aria-label="Cor da volta" />
                <th>Piloto</th>
                <th>Carro</th>
                <th>Tempo de volta</th>
                <th>Delta</th>
                {Array.from({ length: sectorCount }, (_, i) => (
                  <th key={i} className="text-center" title={sectorNote(s.simulator.code) ?? undefined}>
                    S{i + 1}
                  </th>
                ))}
                <th>Ambiente</th>
                <th className="text-right">Ações</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r, i) => {
                const l = r.info?.lap;
                const isRef = r.key === refRow.key;
                const d = !isRef && l?.lapTimeMs && refTime ? l.lapTimeMs - refTime : null;
                return (
                  <tr key={r.key} className="bg-[rgba(237,237,237,0.03)]">
                    <td>
                      <span className="mx-auto block h-2.5 w-2.5 rounded-full" style={{ background: r.color }} aria-hidden />
                    </td>
                    <td>
                      <span className="inline-flex items-center gap-1">
                        <span className="font-semibold text-text">{r.info?.isMine === false ? r.info.driver : driver}</span>
                        {r.info?.isMine !== false && (
                          <span className="rounded-md border border-brand/50 bg-brand/10 px-[6.76px] py-[3.64px] text-[0.65rem] leading-none font-bold text-brand">
                            VOCÊ
                          </span>
                        )}
                      </span>
                    </td>
                    <td className="max-w-[260px] truncate text-text" title={r.info ? displayName(r.info.session.car) : undefined}>
                      {r.info ? displayName(r.info.session.car) : "—"}
                    </td>
                    <td title={`Volta #${r.ref.lapNumber}${r.ref.sessionId !== sessionId ? " · outra sessão" : ""}${l && !l.isValid ? " · inválida" : ""}`}>
                      <span className={cx("tabular font-mono font-semibold", l && !l.isValid ? "text-danger" : "text-text")}>{lapTimePadded(l?.lapTimeMs)}</span>
                    </td>
                    <td className={cx("tabular font-mono", d === null ? "text-muted" : d > 0 ? "text-danger" : "text-success")}>
                      {d === null ? "—" : `${d > 0 ? "+" : "−"}${(Math.abs(d) / 1000).toFixed(3)}`}
                    </td>
                    {Array.from({ length: sectorCount }, (_, si) => {
                      const v = l?.sectorTimesMs[si];
                      const best = l?.isValid && v !== undefined && v === bestSectors[si];
                      return (
                        <td key={si} className="text-center">
                          <span className={cx("tabular font-mono font-medium", !l?.isValid ? "text-danger" : best ? "text-[#a970ff]" : "text-text")}>
                            {v !== undefined ? sectorTime(v) : "—"}
                          </span>
                        </td>
                      );
                    })}
                    <td>{l ? <LapConditions lap={l} /> : <span className="text-muted">—</span>}</td>
                    <td>
                      <div className="flex items-center justify-end gap-2">
                        <button
                          onClick={() => setRefKey(r.key)}
                          title="Volta de referência para o delta"
                          className={cx(
                            "inline-flex min-h-6 items-center gap-1.5 rounded-lg border px-[7.2px] py-[3.2px] text-xs leading-3 font-semibold",
                            isRef ? "border-text bg-text text-bg" : "border-border-strong text-muted hover:text-text",
                          )}
                        >
                          {isRef && (
                            <svg viewBox="0 0 24 24" className="h-[11px] w-[11px]" fill="none" stroke="currentColor" strokeWidth="3" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
                              <path d="m5 12 5 5L20 7" />
                            </svg>
                          )}
                          Ref
                        </button>
                        {i > 0 && (
                          <button
                            onClick={() => {
                              setRefs((cur) => cur.filter((x) => lapKey(x) !== r.key));
                              if (isRef) setRefKey(lapKey(mainRef));
                            }}
                            aria-label="Remover volta"
                            className="inline-flex min-h-6 min-w-6 items-center justify-center rounded-md text-muted hover:text-danger"
                          >
                            ✕
                          </button>
                        )}
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </section>

      <SplitPanels>
        <section className="@container min-w-0 fx-card px-5 pt-[17px] pb-5">
          <div className="sticky top-0 z-20 mb-4 flex flex-wrap items-center gap-2 bg-surface py-2">
            <ToolButton iconSize={15} icon={<path d="M12 5v14M5 12h14" />} onClick={() => setAdding(true)}>
              Adicionar volta
            </ToolButton>
            <ToolButton
              icon={<><polyline points="1 4 1 10 7 10" /><polyline points="23 20 23 14 17 14" /><path d="M20.49 9A9 9 0 0 0 5.64 5.64L1 10m22 4-4.64 4.36A9 9 0 0 1 3.51 15" /></>}
              onClick={() => {
                setRefs([mainRef]);
                setRefKey(lapKey(mainRef));
                setZoom(null);
              }}
            >
              Redefinir
            </ToolButton>
            <Menu label="Configurar" icon={<><circle cx="12" cy="12" r="3" /><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 0 1 0 2.83 2 2 0 0 1-2.83 0l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 0 1-2 2 2 2 0 0 1-2-2v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 0 1-2.83 0 2 2 0 0 1 0-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 0 1-2-2 2 2 0 0 1 2-2h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 0 1 0-2.83 2 2 0 0 1 2.83 0l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 0 1 2-2 2 2 0 0 1 2 2v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 0 1 2.83 0 2 2 0 0 1 0 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 0 1 2 2 2 2 0 0 1-2 2h-.09a1.65 1.65 0 0 0-1.51 1z" /></>}>
              {() =>
                available.map((c) => (
                  <label key={c.id} className="flex cursor-pointer items-center gap-2 px-4 py-2 text-sm hover:bg-surface-2">
                    <input
                      type="checkbox"
                      className="h-4 w-4 accent-[var(--accent)]"
                      checked={!hidden.includes(c.id)}
                      onChange={() => setHidden((h) => (h.includes(c.id) ? h.filter((x) => x !== c.id) : [...h, c.id]))}
                    />
                    {CHART_NAMES[c.id]}
                  </label>
                ))
              }
            </Menu>
            <ToolButton icon={<><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" /><polyline points="7 10 12 15 17 10" /><line x1="12" y1="15" x2="12" y2="3" /></>} onClick={download} disabled={shown.length === 0}>
              Baixar
            </ToolButton>
            <ToolButton
              iconSize={15}
              icon={<><circle cx="18" cy="5" r="3" /><circle cx="6" cy="12" r="3" /><circle cx="18" cy="19" r="3" /><line x1="8.59" y1="13.51" x2="15.42" y2="17.49" /><line x1="15.41" y1="6.51" x2="8.59" y2="10.49" /></>}
              onClick={share}
            >
              Compartilhar
            </ToolButton>
            {canCompare && (
              <ToolButton
                iconSize={15}
                icon={<path d="M16 3h5v5M8 21H3v-5M21 3l-7 7M3 21l7-7" />}
                onClick={() => {
                  const r: LapRef = { sessionId, lapNumber: best.lapNumber };
                  setRefs((cur) => [...cur, r]);
                  setRefKey(lapKey(r));
                }}
              >
                {`Comparar com a melhor (#${best.lapNumber})`}
              </ToolButton>
            )}
            {notice && <span className="text-xs text-muted" role="status">{notice}</span>}
          </div>

          {mainError && <ErrorState error={mainError} />}
          {!mainError && shown.length === 0 && (
            <div className="space-y-3">
              {[0, 1, 2].map((i) => (
                <Skeleton key={i} className="h-40 rounded-xl" />
              ))}
            </div>
          )}
          {shown.length > 0 && shown[0].trace.samples === 0 && <p className="text-sm text-muted">Sem amostras de telemetria para esta volta.</p>}
          {shown.length > 0 && shown[0].trace.samples > 0 && (
            <div id="lap-charts">
              {mainShown && (
                <ReplayBar
                  lap={mainShown}
                  hover={hover}
                  onHover={setHover}
                  segments={mainSegments}
                  sync={sync}
                  onSync={setSync}
                  comparing={shown.length > 1}
                  onPlaying={setPlaying}
                />
              )}
              <ChartStack domain={domain} hover={hover} onHover={(x) => (playing ? undefined : setHover(x))}>
              {visible.map((c) => (
                <TraceChart
                  key={c.id}
                  title={c.title}
                  legend={c.legend}
                  legendLayout={c.legendLayout}
                  height={c.height}
                  laps={chartLaps}
                  series={c.series}
                  domain={domain}
                  hover={hover}
                  onZoom={setZoom}
                />
              ))}
              </ChartStack>
              <div className="flex flex-wrap justify-between gap-2 pt-5 text-[0.72rem] text-muted">
                <span className="tabular font-mono">
                  {axis === "distance"
                    ? `Distância: ${Math.round(domain[0])} m – ${Math.round(domain[1])} m${zoom ? ` (trecho de ${Math.round(domain[1] - domain[0])} m)` : ""}`
                    : `Tempo: ${domain[0].toFixed(1)} s – ${domain[1].toFixed(1)} s${zoom ? ` (trecho de ${(domain[1] - domain[0]).toFixed(1)} s)` : ""}`}
                </span>
                <span>Clique e arraste para dar zoom • Duplo clique ou Esc para redefinir</span>
              </div>
            </div>
          )}
        </section>

        <section className="flex h-full min-h-[420px] flex-col fx-card p-5">
          <div className="mb-3 flex items-center justify-between gap-3">
            <div className="min-w-0">
              <h2 className="truncate text-base leading-[1.2] font-bold text-text">Traçado da pista</h2>
              <p className="truncate text-sm leading-[1.6rem] text-muted">Trajeto gravado pelo jogo</p>
            </div>
            {limitsState && !limitsState.available && (
              limitsState.requestedByMe ? (
                <span
                  className="inline-flex shrink-0 items-center gap-1 rounded-md border border-[rgba(237,237,237,0.14)] bg-[rgba(237,237,237,0.06)] px-[7.5px] py-1 text-[0.72rem] leading-3 font-bold text-muted"
                  title="Os limites desta pista aparecem no mapa assim que forem cadastrados."
                >
                  <svg viewBox="0 0 24 24" className="h-2.5 w-2.5" fill="none" stroke="currentColor" strokeWidth="3" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
                    <path d="m5 12 5 5L20 7" />
                  </svg>
                  Limites solicitados
                </span>
              ) : (
                <button
                  onClick={requestLimits}
                  disabled={limitsBusy}
                  title={limitsError ?? "Pede o cadastro das bordas desta pista para aparecerem no mapa"}
                  className={cx(
                    "min-h-6 shrink-0 rounded-md border border-[rgba(237,237,237,0.14)] bg-[rgba(237,237,237,0.06)] px-[7.5px] py-1 text-[0.72rem] leading-3 font-bold text-text transition-colors hover:bg-[rgba(237,237,237,0.12)] disabled:opacity-60",
                    limitsError && "border-danger/50 text-danger",
                  )}
                >
                  {limitsBusy ? "Enviando…" : limitsError ? "Tentar novamente" : "Solicitar limites de pista"}
                </button>
              )
            )}
          </div>
          {shown.length > 0 && <CursorPanel laps={shown} positions={positions} speedUnit={speedUnit} toSpeed={speedOf} segment={activeSegment} />}
          <div className="min-h-0 flex-1">{shown.length > 0 ? <TrackMap laps={shown} hover={hover} positions={positions} onHover={(x) => (playing ? undefined : setHover(x))} limits={limitsState?.limits} /> : <Skeleton className="h-full min-h-[320px] rounded-xl" />}</div>
          <p className="mt-2 text-center text-[0.72rem] leading-[1.6] text-faint">
            <svg viewBox="0 0 24 24" className="mr-1 inline-block h-3 w-3 align-[-1px]" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
              <circle cx="12" cy="12" r="10" />
              <path d="M12 16v-4M12 8h.01" />
            </svg>
            Roda do mouse: Zoom no cursor • Botão esquerdo e arraste: Mover • Passar o mouse: Sincronizar posição
          </p>
        </section>
      </SplitPanels>

      {analysis && analysis.segments.length > 0 && (
        <Panel
          title="Tempo por trecho"
          hint="Curvas detectadas pelo traçado e numeradas por nós: podem não coincidir com a numeração oficial. Clique em um trecho para vê-lo nos gráficos."
        >
          <SegmentTable
            laps={shown}
            refKey={analysis.ref.key}
            segments={analysis.segments}
            stats={analysis.stats}
            toSpeed={speedOf}
            speedUnit={speedUnit}
            active={activeSegment}
            onSelect={(g) => focus(toMain(g.from), toMain(g.to))}
          />
        </Panel>
      )}

      {analysis && (
        <div className="grid gap-x-4 xl:grid-cols-[2fr_1fr]">
          <Panel title="Observações da volta" hint="O que a telemetria mostra, sem julgar se está certo ou errado. Clique em um lugar para vê-lo nos gráficos.">
            <InsightList
              insights={insights}
              where={(e) => `${segmentAt(analysis.segments, toRef(e.from))?.label ?? ""} ${axis === "distance" ? `${Math.round(e.from)} m` : `${e.from.toFixed(1)} s`}`.trim()}
              onSelect={(e) => focus(e.from, e.to)}
            />
          </Panel>
          <Panel title="Resumo da volta" hint="Parte do tempo de volta em cada situação.">
            <SummaryTable laps={shown} summaries={analysis.summaries} toSpeed={speedOf} speedUnit={speedUnit} />
          </Panel>
        </div>
      )}

      {adding && (
        <AddLapModal
          simulator={s.simulator}
          track={s.track}
          car={s.car}
          referenceMs={refTime}
          shownKeys={refs.map(lapKey)}
          canAdd={refs.length < MAX_LAPS}
          onAdd={(item, ref) => {
            if (item.lap.sessionId !== sessionId) setExtra((cur) => ({ ...cur, [lapKey(ref)]: item }));
            setRefs((cur) => (cur.some((x) => lapKey(x) === lapKey(ref)) || cur.length >= MAX_LAPS ? cur : [...cur, ref]));
            setAdding(false);
          }}
          onClose={() => setAdding(false)}
        />
      )}
    </>
  );
}

const MIN_MAP = 280;
const MAP_WIDTH_KEY = "sth.lap.mapWidth";
const MIN_CHARTS = 420;

/**
 * Charts on the left, track map on the right, with a handle between them to drag the split (wide screens).
 * On narrow screens the two panels stack.
 */
const STAGE_TEXT: Record<LoadProgress["stage"], string> = {
  download: "Baixando a telemetria compactada da volta…",
  decompress: "Descomprimindo e decodificando canais de telemetria…",
  decode: "Descomprimindo e decodificando canais de telemetria…",
};

/** Full-width loading card shown while a lap's telemetry is downloaded and decoded (as on the reference). */
function TelemetryLoading({ progress }: { progress?: LoadProgress }) {
  const ratio = progress?.ratio ?? 0;
  return (
    <section className="fx-card px-6 py-12" role="status" aria-live="polite">
      <div className="mx-auto flex max-w-[360px] flex-col items-center text-center">
        <div className="relative mb-6 h-[92px] w-[92px]">
          <svg viewBox="0 0 92 92" className="absolute inset-0 h-full w-full animate-spin [animation-duration:2.4s]" aria-hidden>
            <circle cx="46" cy="46" r="44" fill="none" stroke="rgba(237,237,237,0.55)" strokeWidth="2" strokeDasharray="4 6" strokeLinecap="round" />
          </svg>
          <div className="absolute inset-[11px] flex items-center justify-center rounded-full border-2 border-[rgba(237,237,237,0.7)] bg-[#232325]">
            <svg viewBox="0 0 24 24" className="h-7 w-7 text-text" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
              <polyline points="22 12 18 12 15 21 9 3 6 12 2 12" />
            </svg>
          </div>
        </div>
        <h2 className="mb-2 text-[1.25rem] leading-[1.2] font-semibold text-text">Carregando dados de telemetria</h2>
        <p className="mb-6 text-[0.95rem] text-muted">{STAGE_TEXT[progress?.stage ?? "download"]}</p>
        <div className="h-[3px] w-full overflow-hidden rounded-full bg-[rgba(237,237,237,0.12)]" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(ratio * 100)}>
          <div className="h-full rounded-full bg-white transition-[width] duration-200" style={{ width: `${Math.max(4, ratio * 100)}%` }} />
        </div>
      </div>
    </section>
  );
}

function SplitPanels({ children }: { children: [ReactNode, ReactNode] }) {
  const ref = useRef<HTMLDivElement>(null);
  // The chosen width is kept in this browser, so the map keeps its size after a reload.
  const [mapWidth, setMapWidthState] = useState(() => {
    const saved = typeof window === "undefined" ? NaN : Number(window.localStorage.getItem(MAP_WIDTH_KEY));
    return Number.isFinite(saved) && saved >= MIN_MAP ? saved : 420;
  });
  const setMapWidth = (v: number | ((w: number) => number)) =>
    setMapWidthState((cur) => {
      const next = typeof v === "function" ? v(cur) : v;
      try {
        window.localStorage.setItem(MAP_WIDTH_KEY, String(next));
      } catch {
        /* storage unavailable: keep the width for this visit only */
      }
      return next;
    });
  const [dragging, setDragging] = useState(false);

  function clamp(w: number) {
    const total = ref.current?.getBoundingClientRect().width ?? 1600;
    return Math.round(Math.min(Math.max(MIN_MAP, w), Math.max(MIN_MAP, total - MIN_CHARTS)));
  }

  return (
    <div
      ref={ref}
      className="mt-4 flex flex-col gap-4 xl:flex-row xl:items-stretch xl:gap-0"
      style={{ ["--map-w" as string]: `${mapWidth}px` }}
    >
      <div className="min-w-0 flex-1">{children[0]}</div>
      <div
        role="separator"
        aria-orientation="vertical"
        aria-label="Arraste para ajustar a largura do mapa"
        aria-valuenow={mapWidth}
        aria-valuemin={MIN_MAP}
        tabIndex={0}
        title="Arraste para aumentar ou diminuir"
        className="group relative hidden w-5 shrink-0 cursor-col-resize touch-none select-none xl:block"
        onPointerDown={(e) => {
          e.currentTarget.setPointerCapture(e.pointerId);
          setDragging(true);
        }}
        onPointerMove={(e) => {
          if (!dragging || !ref.current) return;
          const right = ref.current.getBoundingClientRect().right;
          setMapWidth(clamp(right - e.clientX - 10));
        }}
        onPointerUp={(e) => {
          e.currentTarget.releasePointerCapture(e.pointerId);
          setDragging(false);
        }}
        onDoubleClick={() => setMapWidth(420)}
        onKeyDown={(e) => {
          if (e.key === "ArrowLeft") setMapWidth((w) => clamp(w + 32));
          if (e.key === "ArrowRight") setMapWidth((w) => clamp(w - 32));
        }}
      >
        <span
          className={cx(
            "absolute left-1/2 top-1/2 h-9 w-1.5 -translate-x-1/2 -translate-y-1/2 rounded-[3px] transition-colors",
            dragging ? "bg-white/60" : "bg-white/20 group-hover:bg-white/45",
          )}
        />
      </div>
      <div className="min-w-0 xl:sticky xl:top-0 xl:h-screen xl:w-[var(--map-w)] xl:shrink-0">{children[1]}</div>
    </div>
  );
}

function Tag({ children, muted }: { children: ReactNode; muted?: boolean }) {
  return (
    <span
      className={cx(
        "inline-flex items-center rounded-md border border-[rgba(237,237,237,0.14)] bg-[rgba(237,237,237,0.06)] px-[7.8px] py-[4.2px] text-xs leading-3 font-bold",
        muted ? "text-muted" : "text-text",
      )}
    >
      {children}
    </span>
  );
}

function Icon({ children, size = 16 }: { children: ReactNode; size?: number }) {
  return (
    <svg viewBox="0 0 24 24" width={size} height={size} className="shrink-0" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      {children}
    </svg>
  );
}

function ToolButton({
  icon,
  iconSize = 14,
  children,
  onClick,
  disabled,
}: {
  icon: ReactNode;
  iconSize?: number;
  children: ReactNode;
  onClick: () => void;
  disabled?: boolean;
}) {
  return (
    <button
      onClick={onClick}
      disabled={disabled}
      aria-label={typeof children === "string" ? children : undefined}
      title={typeof children === "string" ? children : undefined}
      className="inline-flex min-h-11 items-center gap-2 @2xl:gap-[14px] rounded-lg border border-border-strong bg-[rgba(237,237,237,0.03)] px-[9.6px] py-[6.4px] text-[0.85rem] font-medium text-text transition-colors hover:bg-[rgba(237,237,237,0.07)] disabled:cursor-not-allowed disabled:opacity-50"
    >
      <Icon size={iconSize}>{icon}</Icon>
      {/* Narrow panel: icons only (the label stays as tooltip and accessible name). */}
      <span className="hidden @2xl:inline">{children}</span>
    </button>
  );
}

function Menu({
  label: text,
  icon,
  disabled,
  title,
  children,
}: {
  label: string;
  icon: ReactNode;
  disabled?: boolean;
  title?: string;
  children: (close: () => void) => ReactNode;
}) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const close = (e: MouseEvent) => {
      if (!ref.current?.contains(e.target as Node)) setOpen(false);
    };
    document.addEventListener("mousedown", close);
    return () => document.removeEventListener("mousedown", close);
  }, [open]);

  return (
    <div ref={ref} className="relative" title={title}>
      <ToolButton icon={icon} onClick={() => setOpen((v) => !v)} disabled={disabled}>
        {text}
      </ToolButton>
      {open && (
        <div className="absolute left-0 z-30 mt-2 min-w-64 overflow-hidden rounded-xl border border-border bg-bg-elevated py-1 shadow-xl">
          {children(() => setOpen(false))}
        </div>
      )}
    </div>
  );
}



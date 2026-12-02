"use client";

import { useParams } from "next/navigation";
import { useMemo, useState } from "react";
import { CornerCharts, CornerLapTable, CornerLines, CornerMap, CornerTable, type CornerLap } from "@/components/corner-analysis";
import { Panel } from "@/components/lap-analysis";
import { Breadcrumb, cx, ErrorState, Loading, PageHeader, Spinner } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { cornerReport, MIN_SPREAD, type CornerReport } from "@/lib/corner-analysis";
import { displayName, lapKindLabel, lapTimePadded, simulatorName } from "@/lib/format";
import { lapKey, useLapTraces, type LapTrace } from "@/lib/lap-trace";
import type { Lap, SessionDetail } from "@/types/api";
import { scrollMotion } from "@/lib/motion";

const MAX_LAPS = 12;

export function CornersView() {
  const { id } = useParams<{ id: string }>();
  const detail = useApi<SessionDetail>(`sessions/${id}`);
  if (detail.loading && !detail.data) return <Loading />;
  if (detail.error) {
    return detail.error.status === 404 ? (
      <ErrorState error={new Error("Sessão não encontrada ou sem permissão de acesso.")} />
    ) : (
      <ErrorState error={detail.error} onRetry={detail.reload} />
    );
  }
  if (!detail.data) return null;
  return <Corners key={id} id={id} detail={detail.data} />;
}

const toMph = (v: number) => v * 0.621371;
const same = (v: number) => v;

const measuresPace = (l: Lap) => l.isValid && (l.kind === null || l.kind === "pace");

function Corners({ id, detail }: { id: string; detail: SessionDetail }) {
  const { units } = useUnits();
  const s = detail.session;
  const timed = useMemo(() => detail.laps.filter((l) => (l.lapTimeMs ?? 0) > 0).sort((a, b) => a.lapNumber - b.lapNumber), [detail.laps]);
  // The best lap and the most recent ones that measure pace.
  const [chosen, setChosen] = useState<number[]>(() => {
    const pace = timed.filter(measuresPace);
    const best = [...pace].sort((a, b) => a.lapTimeMs! - b.lapTimeMs!)[0];
    const latest = pace.filter((l) => l !== best).slice(-(MAX_LAPS - 1));
    return (best ? [best, ...latest] : []).map((l) => l.lapNumber);
  });
  const [pick, setPick] = useState<number | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const [hover, setHover] = useState<number | null>(null);

  const refs = useMemo(() => [...chosen].sort((a, b) => a - b).map((n) => ({ sessionId: id, lapNumber: n })), [chosen, id]);
  const { traces } = useLapTraces(refs);
  const pending = refs.filter((r) => !traces[lapKey(r)]).length;
  const failed = refs.filter((r) => traces[lapKey(r)] instanceof Error).length;

  const laps: CornerLap[] = useMemo(() => {
    const ready = refs.flatMap((r) => {
      const t = traces[lapKey(r)];
      const l = timed.find((x) => x.lapNumber === r.lapNumber);
      if (!l || !t || t instanceof Error) return [];
      return [{ key: lapKey(r), number: r.lapNumber, label: lapTimePadded(l.lapTimeMs), trace: t as LapTrace, ms: l.lapTimeMs! }];
    });
    return ready.sort((a, b) => a.ms - b.ms);
  }, [refs, traces, timed]);
  // The fastest lap is the reference. Waits for every lap: the figures would change at each arrival.
  const report = useMemo(() => (pending > 0 || laps.length < 2 ? null : cornerReport(laps.map((l) => l.trace))), [laps, pending]);

  const toSpeed = units === "imperial" ? toMph : same;
  const speedUnit = units === "imperial" ? "mph" : "km/h";
  const worst = report ? topBy(report, (i) => report.summary[i].loss) : [];
  const zone = report ? Math.min(pick ?? worst[0] ?? 0, report.zones.length - 1) : 0;

  function toggle(n: number) {
    setChosen((c) => (c.includes(n) ? c.filter((x) => x !== n) : c.length >= MAX_LAPS ? c : [...c, n]));
  }

  function open(i: number) {
    setPick(i);
    document.getElementById("corner")?.scrollIntoView({ behavior: scrollMotion(), block: "start" });
  }

  return (
    <>
      <Breadcrumb href={`/sessions/${id}`} label={displayName(s.track)} crumb="Análise por curva" />
      <PageHeader tag="Onde o tempo fica" title="Análise por curva" description={`${displayName(s.track)} · ${displayName(s.car)} · ${simulatorName(s.simulator)}`} />

      <Panel
        title="Voltas analisadas"
        hint={`A mais rápida é a referência. Vêm marcadas a melhor e as mais recentes que medem ritmo, até ${MAX_LAPS}. Com menos de ${MIN_SPREAD} voltas não há variação.`}
        actions={
          pending > 0 ? (
            <span className="inline-flex items-center gap-2 text-sm text-muted" role="status">
              <Spinner className="h-4 w-4" /> Carregando {pending} {pending === 1 ? "volta" : "voltas"}…
            </span>
          ) : undefined
        }
      >
        <div className="flex flex-wrap gap-2">
          {timed.map((l) => {
            const on = chosen.includes(l.lapNumber);
            const note = !l.isValid ? "inválida" : l.kind && lapKindLabel[l.kind]?.label.toLowerCase();
            return (
              <button
                key={l.id}
                type="button"
                aria-pressed={on}
                disabled={!on && chosen.length >= MAX_LAPS}
                onClick={() => toggle(l.lapNumber)}
                className={cx(
                  "inline-flex min-h-9 items-center gap-2 rounded-[10px] border px-3 text-sm transition-colors disabled:opacity-40",
                  on ? "border-brand/40 bg-brand/10 text-text" : "border-border-strong text-muted hover:text-text",
                )}
              >
                <span className="font-mono font-semibold">#{l.lapNumber}</span>
                <span className="tabular font-mono">{lapTimePadded(l.lapTimeMs)}</span>
                {note && <span className={cx("text-xs", l.isValid ? "text-faint" : "text-danger")}>{note}</span>}
              </button>
            );
          })}
        </div>
        {failed > 0 && (
          <p className="mt-3 text-sm text-danger" role="alert">
            Não foi possível carregar {failed} {failed === 1 ? "volta" : "voltas"}. {failed === 1 ? "Ela ficou" : "Elas ficaram"} fora da análise.
          </p>
        )}
      </Panel>

      {!report && pending === 0 && (
        <p className="mt-4 rounded-2xl border border-dashed border-border-strong px-6 py-14 text-center text-sm text-muted">
          {laps.length < 2
            ? "Marque pelo menos duas voltas para comparar."
            : "Não foi possível identificar as curvas: a volta de referência não tem distância, velocidade ou curvas suficientes."}
        </p>
      )}

      {report && (
        <>
          <Highlights report={report} laps={laps} worst={worst} onOpen={open} toSpeed={toSpeed} speedUnit={speedUnit} />
          <div className="grid gap-x-4 *:min-w-0 xl:grid-cols-[1.5fr_1fr]">
            <Panel
              title="Todas as curvas"
              hint="Cada curva vai do ponto mais rápido antes dela ao ponto mais rápido depois: inclui a frenagem e a saída, e a soma é a volta inteira. Numeração nossa, pode diferir da oficial."
            >
              <CornerTable report={report} active={zone} onSelect={open} toSpeed={toSpeed} speedUnit={speedUnit} />
            </Panel>
            <Panel title="Onde está a diferença" hint="Clique em uma curva para abri-la.">
              <CornerMap report={report} reference={laps[0].trace} active={zone} onSelect={open} />
            </Panel>
          </div>
          <div id="corner" className="scroll-mt-4">
            <Panel
              title={`Curva ${report.zones[zone].label}`}
              hint={`Clique em uma volta para destacá-la em azul. Em laranja, a referência.${laps[0].trace.path ? " Pontos: vermelho, onde começa a frear; verde, onde volta ao acelerador." : ""}`}
              actions={
                <div className="flex gap-2">
                  {[-1, 1].map((d) => (
                    <button
                      key={d}
                      type="button"
                      onClick={() => setPick((zone + d + report.zones.length) % report.zones.length)}
                      className="min-h-9 rounded-[10px] border border-border-strong px-3 text-sm text-text hover:bg-surface-2"
                    >
                      {d < 0 ? "← Anterior" : "Próxima →"}
                    </button>
                  ))}
                </div>
              }
            >
              <div className={cx("grid gap-4 *:min-w-0", laps[0].trace.path && "2xl:grid-cols-[3fr_2fr] xl:grid-cols-[1.6fr_1fr]")}>
                <div className="min-w-0">
                  <CornerLapTable report={report} laps={laps} refIndex={0} zone={zone} selected={selected} onSelect={setSelected} toSpeed={toSpeed} speedUnit={speedUnit} />
                </div>
                <div className="min-w-0">
                  <CornerLines report={report} laps={laps} refIndex={0} zone={zone} selected={selected} hover={hover} />
                </div>
                <div className="col-span-full min-w-0">
                  <CornerCharts report={report} laps={laps} refIndex={0} zone={zone} selected={selected} hover={hover} onHover={setHover} toSpeed={toSpeed} speedUnit={speedUnit} />
                </div>
              </div>
            </Panel>
          </div>
        </>
      )}
    </>
  );
}

/** Zones with the three largest values. */
function topBy(report: CornerReport, value: (i: number) => number | null): number[] {
  return report.zones
    .map((_, i) => i)
    .filter((i) => (value(i) ?? 0) > 0.001)
    .sort((a, b) => value(b)! - value(a)!)
    .slice(0, 3);
}

const fmt = (v: number, d: number) => v.toFixed(d).replace(".", ",");

function Highlights({
  report,
  laps,
  worst,
  onOpen,
  toSpeed,
  speedUnit,
}: {
  report: CornerReport;
  laps: CornerLap[];
  worst: number[];
  onOpen: (i: number) => void;
  toSpeed: (v: number) => number;
  speedUnit: string;
}) {
  const lossSum = report.summary.reduce((a, s) => a + (s.loss ?? 0), 0);
  const best = laps[0];
  return (
    <div className="mt-4 grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <div className="fx-card p-[18px]">
        <p className="text-xs font-medium text-faint">Melhores passagens somadas</p>
        <p className="tabular mt-2 font-mono text-2xl leading-[1.2] font-bold text-text">{report.bestSum === null ? "—" : lapTimePadded(Math.round(report.bestSum * 1000))}</p>
        <p className="mt-1 text-sm text-muted">
          Soma da sua melhor passagem em cada curva. Sua melhor volta: {best.label}.
        </p>
      </div>
      {worst.map((i) => {
        const s = report.summary[i];
        const facts = [
          s.brakeAt?.sd != null && `frenagem ±${fmt(s.brakeAt.sd, 1)} m`,
          s.minSpeed?.sd != null && `vel. mínima ±${fmt(toSpeed(s.minSpeed.sd), 1)} ${speedUnit}`,
          s.throttleAt?.sd != null && `retomada ±${fmt(s.throttleAt.sd, 1)} m`,
          s.line && `linha ±${fmt(s.line.mean, 2)} m`,
        ].filter(Boolean);
        return (
          <button key={i} type="button" onClick={() => onOpen(i)} className="fx-card p-[18px] text-left transition-colors hover:border-border-strong">
            <p className="text-xs font-medium text-faint">Perda média na {report.zones[i].label}</p>
            <p className="tabular mt-2 font-mono text-2xl leading-[1.2] font-bold text-text">
              +{fmt(s.loss!, 3)} s
              <span className="ml-2 font-sans text-sm font-normal text-muted">{lossSum > 0 ? `${Math.round((s.loss! / lossSum) * 100)}% do total` : ""}</span>
            </p>
            <p className="mt-1 text-sm text-muted">{facts.length ? `Entre as voltas: ${facts.join(", ")}.` : "Por volta, contra a sua melhor passagem."}</p>
          </button>
        );
      })}
    </div>
  );
}

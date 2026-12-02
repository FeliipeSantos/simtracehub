"use client";

import { useMemo, useState } from "react";
import { CornerMap } from "@/components/corner-analysis";
import { Panel } from "@/components/lap-analysis";
import { cx, Spinner } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { cornerReport, type CornerFigures } from "@/lib/corner-analysis";
import { isoDateTime } from "@/lib/format";
import { lapKey, useLapTraces, type LapTrace } from "@/lib/lap-trace";
import type { ProgressSession } from "@/types/api";
import { SessionChart } from "./session-chart";
import { scrollMotion } from "@/lib/motion";

/** Laps loaded at most: the first session and the most recent ones. */
const MAX_SESSIONS = 12;

const num = (v: number, d: number) => v.toFixed(d).replace(".", ",");
const signed = (v: number, d: number) => (Number(num(Math.abs(v), d).replace(",", ".")) === 0 ? num(0, d) : `${v < 0 ? "−" : "+"}${num(Math.abs(v), d)}`);
const ok = (v: number | null | undefined): v is number => v !== null && v !== undefined && Number.isFinite(v);

type Row = {
  zone: number;
  label: string;
  first: number | null;
  last: number | null;
  best: number | null;
  /** Last minus first (s): negative is faster. */
  gain: number | null;
  speed: { first: number; last: number } | null;
  /** Metres: positive brakes later, negative earlier. */
  brake: number | null;
  /** Metres: negative opens the throttle earlier. */
  throttle: number | null;
};

/** First and last session with the figure. */
function ends(values: (number | null)[]) {
  const v = values.filter(ok);
  return v.length >= 2 ? { first: v[0], last: v[v.length - 1] } : null;
}

/**
 * Corner by corner, session after session: the best clean lap of each session, aligned to the fastest of them.
 * One lap per session is what is compared, so a single mistake or a great lap weighs on its session.
 */
export function CornerEvolution({ sessions }: { sessions: ProgressSession[]; simulator: string }) {
  const { units, timeZone } = useUnits();
  const toSpeed = units === "imperial" ? (v: number) => v * 0.621371 : (v: number) => v;
  const speedUnit = units === "imperial" ? "mph" : "km/h";

  const chosen = useMemo(() => {
    const withLap = sessions.filter((s) => s.bestLapNumber !== null);
    return withLap.length <= MAX_SESSIONS ? withLap : [withLap[0], ...withLap.slice(-(MAX_SESSIONS - 1))];
  }, [sessions]);
  const refs = useMemo(() => chosen.map((s) => ({ sessionId: s.sessionId, lapNumber: s.bestLapNumber! })), [chosen]);
  const { traces } = useLapTraces(refs);
  const pending = refs.filter((r) => !traces[lapKey(r)]).length;

  const loaded = useMemo(
    () =>
      chosen.flatMap((s, i) => {
        const t = traces[lapKey(refs[i])];
        return t && !(t instanceof Error) ? [{ session: s, trace: t as LapTrace }] : [];
      }),
    [chosen, refs, traces],
  );
  const failed = refs.length - pending - loaded.length;
  // The fastest lap gives the corners and the metres. Waits for every lap: the figures would change at each arrival.
  const ref = loaded.reduce((b, l, i) => (l.session.bestLapMs! < loaded[b].session.bestLapMs! ? i : b), 0);
  const report = useMemo(() => (pending > 0 || loaded.length < 2 ? null : cornerReport(loaded.map((l) => l.trace), ref)), [loaded, pending, ref]);

  const rows: Row[] = useMemo(() => {
    if (!report) return [];
    return report.zones.map((z, zi) => {
      const col = (f: keyof CornerFigures) => report.figures.map((lap) => lap[zi][f]);
      const time = ends(col("time"));
      const speed = ends(col("minSpeed"));
      const brake = ends(col("brakeAt"));
      const throttle = ends(col("throttleAt"));
      const times = col("time").filter(ok);
      return {
        zone: zi,
        label: z.label,
        first: time?.first ?? null,
        last: time?.last ?? null,
        best: times.length ? Math.min(...times) : null,
        gain: time ? time.last - time.first : null,
        speed,
        brake: brake ? brake.last - brake.first : null,
        throttle: throttle ? throttle.last - throttle.first : null,
      };
    });
  }, [report]);

  const gains = rows.filter((r) => ok(r.gain) && r.gain < -0.005).sort((a, b) => a.gain! - b.gain!);
  const losses = rows.filter((r) => ok(r.gain) && r.gain > 0.02).sort((a, b) => b.gain! - a.gain!);
  const [pick, setPick] = useState<number | null>(null);
  const zone = report ? Math.min(pick ?? gains[0]?.zone ?? 0, report.zones.length - 1) : 0;

  const loadedSessions = loaded.map((l) => l.session);
  const figure = (f: keyof CornerFigures) => {
    const byId = new Map(loaded.map((l, i) => [l.session.sessionId, report?.figures[i][zone][f] ?? null]));
    return (s: ProgressSession) => byId.get(s.sessionId) ?? null;
  };
  const firstOf = (f: keyof CornerFigures) => report?.figures.map((lap) => lap[zone][f]).find(ok) ?? null;
  const relative = (f: keyof CornerFigures) => {
    const base = firstOf(f);
    const value = figure(f);
    return (s: ProgressSession) => {
      const v = value(s);
      return base === null || v === null ? null : v - base;
    };
  };

  function open(i: number) {
    setPick(i);
    document.getElementById("corner-evolution-detail")?.scrollIntoView({ behavior: scrollMotion(), block: "start" });
  }

  return (
    <section className="mt-3" aria-labelledby="corner-evolution-title">
      <h2 id="corner-evolution-title" className="mb-1 text-lg font-bold text-text">
        Evolução por curva
      </h2>
      <p className="mb-3 text-xs text-faint">
        A melhor volta limpa de cada sessão, curva a curva, medida pela volta mais rápida delas.
        {chosen.length < sessions.length && ` Entram a primeira sessão e as ${MAX_SESSIONS - 1} mais recentes.`} Uma volta por sessão: um erro ou uma volta excepcional pesa na sessão dela.
      </p>

      {pending > 0 && (
        <p className="fx-card inline-flex items-center gap-2 px-5 py-4 text-sm text-muted" role="status">
          <Spinner className="h-4 w-4" /> Carregando a telemetria de {pending} {pending === 1 ? "volta" : "voltas"}…
        </p>
      )}
      {failed > 0 && pending === 0 && (
        <p className="mb-3 text-sm text-danger" role="alert">
          Não foi possível carregar {failed} {failed === 1 ? "volta" : "voltas"}. {failed === 1 ? "Ela ficou" : "Elas ficaram"} fora da comparação.
        </p>
      )}
      {pending === 0 && !report && (
        <p className="fx-card px-5 py-4 text-sm text-muted">
          {loaded.length < 2
            ? "São precisas pelo menos duas sessões com telemetria da melhor volta."
            : "Não foi possível identificar as curvas: a volta mais rápida não tem distância, velocidade ou curvas suficientes."}
        </p>
      )}

      {report && (
        <>
          <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
            {gains.slice(0, 3).map((r) => (
              <button key={r.label} type="button" onClick={() => open(r.zone)} className="fx-card p-[18px] text-left transition-colors hover:border-border-strong">
                <p className="text-xs font-medium text-faint">Ganho na {r.label}</p>
                <p className="tabular mt-2 font-mono text-2xl leading-[1.2] font-bold text-success">{signed(r.gain!, 3)} s</p>
                <p className="mt-1 text-sm text-muted">{describe(r, toSpeed, speedUnit) || "Da primeira para a última sessão."}</p>
              </button>
            ))}
            {losses[0] && (
              <button type="button" onClick={() => open(losses[0].zone)} className="fx-card p-[18px] text-left transition-colors hover:border-border-strong">
                <p className="text-xs font-medium text-faint">Onde piorou: {losses[0].label}</p>
                <p className="tabular mt-2 font-mono text-2xl leading-[1.2] font-bold text-danger">{signed(losses[0].gain!, 3)} s</p>
                <p className="mt-1 text-sm text-muted">{describe(losses[0], toSpeed, speedUnit) || "Da primeira para a última sessão."}</p>
              </button>
            )}
            {gains.length === 0 && !losses[0] && <p className="fx-card p-[18px] text-sm text-muted sm:col-span-2">Nenhuma curva mudou mais que 5 milésimos entre a primeira e a última sessão.</p>}
          </div>

          <div className="mt-3 grid gap-x-4 *:min-w-0 xl:grid-cols-[1.5fr_1fr]">
            <Panel title="Todas as curvas" hint="Tempo de cada curva na melhor volta da primeira e da última sessão. Clique em uma curva para ver a evolução dela.">
              <div className="overflow-x-auto rounded-xl border border-border">
                <table className="fx-table fx-table-compact w-full text-left whitespace-nowrap">
                  <thead>
                    <tr>
                      <th>Curva</th>
                      <th className="text-right">Primeira</th>
                      <th className="text-right">Última</th>
                      <th className="text-right">Diferença</th>
                      <th className="text-right">Melhor</th>
                      <th className="text-right" title={`Velocidade mínima na primeira e na última sessão (${speedUnit})`}>
                        Vel. mín.
                      </th>
                      <th className="text-right" title="Onde começa a frear, na última sessão contra a primeira (m). Positivo: mais tarde.">
                        Frenagem
                      </th>
                      <th className="text-right" title="Onde o acelerador passa de 20%, na última sessão contra a primeira (m). Negativo: mais cedo.">
                        Retomada
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {rows.map((r) => (
                      <tr key={r.label} className={cx("relative", zone === r.zone && "bg-[rgba(237,237,237,0.06)]")}>
                        <td>
                          <button type="button" onClick={() => open(r.zone)} className="fx-row-link cursor-pointer font-semibold text-text" aria-pressed={zone === r.zone}>
                            {r.label}
                          </button>
                        </td>
                        <td className="tabular text-right font-mono text-muted">{ok(r.first) ? num(r.first, 3) : "—"}</td>
                        <td className="tabular text-right font-mono text-text">{ok(r.last) ? num(r.last, 3) : "—"}</td>
                        <td className={cx("tabular text-right font-mono", !ok(r.gain) ? "text-muted" : r.gain < -0.0005 ? "text-success" : r.gain > 0.0005 ? "text-danger" : "text-muted")}>
                          {ok(r.gain) ? signed(r.gain, 3) : "—"}
                        </td>
                        <td className="tabular text-right font-mono text-[var(--best)]">{ok(r.best) ? num(r.best, 3) : "—"}</td>
                        <td className="tabular text-right font-mono text-muted">
                          {r.speed ? (
                            <>
                              {num(toSpeed(r.speed.first), 0)} → <span className="text-text">{num(toSpeed(r.speed.last), 0)}</span>
                            </>
                          ) : (
                            "—"
                          )}
                        </td>
                        <td className="tabular text-right font-mono text-muted">{ok(r.brake) ? `${signed(r.brake, 0)} m` : "—"}</td>
                        <td className="tabular text-right font-mono text-muted">{ok(r.throttle) ? `${signed(r.throttle, 0)} m` : "—"}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Panel>
            <Panel title="Mapa" hint="Cor: quanto as melhores voltas das sessões ficam, em média, da melhor passagem. Clique em uma curva.">
              <CornerMap report={report} reference={loaded[ref].trace} active={zone} onSelect={open} />
            </Panel>
          </div>

          <div id="corner-evolution-detail" className="scroll-mt-4">
            <Panel
              title={`Curva ${report.zones[zone].label}, sessão a sessão`}
              hint={`Melhor volta de cada sessão, de ${isoDateTime(loadedSessions[0].startedAt, timeZone).slice(0, 10)} até a última. Clique em um ponto para abrir a sessão.`}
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
              <div className="grid gap-4 *:min-w-0 xl:grid-cols-3">
                <ChartBox title="Tempo na curva" hint="Mais baixo é melhor.">
                  <SessionChart sessions={loadedSessions} format={(v) => `${num(v, 3)} s`} series={[{ name: "Tempo", color: "var(--brand)", value: figure("time") }]} />
                </ChartBox>
                <ChartBox title="Velocidade mínima" hint={`Mais alto costuma ser melhor (${speedUnit}).`}>
                  <SessionChart
                    sessions={loadedSessions}
                    format={(v) => `${num(toSpeed(v), 0)}`}
                    series={[{ name: "Vel. mínima", color: "var(--series-2)", value: figure("minSpeed") }]}
                  />
                </ChartBox>
                <ChartBox title="Frenagem e retomada" hint="Metros em relação à primeira sessão. Frear mais tarde e acelerar mais cedo: para cima e para baixo.">
                  <SessionChart
                    sessions={loadedSessions}
                    format={(v) => `${signed(v, 0)} m`}
                    series={[
                      { name: "Frenagem", color: "var(--danger)", value: relative("brakeAt") },
                      { name: "Retomada", color: "var(--success)", dashed: true, value: relative("throttleAt") },
                    ]}
                  />
                </ChartBox>
              </div>
            </Panel>
          </div>
        </>
      )}
    </section>
  );
}

/** What changed in the corner, in words, from the first to the last session. */
function describe(r: Row, toSpeed: (v: number) => number, unit: string): string {
  const parts = [
    r.speed && Math.abs(toSpeed(r.speed.last - r.speed.first)) >= 1 && `vel. mínima ${signed(toSpeed(r.speed.last - r.speed.first), 0)} ${unit}`,
    ok(r.brake) && Math.abs(r.brake) >= 3 && `freia ${num(Math.abs(r.brake), 0)} m mais ${r.brake > 0 ? "tarde" : "cedo"}`,
    ok(r.throttle) && Math.abs(r.throttle) >= 3 && `acelera ${num(Math.abs(r.throttle), 0)} m mais ${r.throttle < 0 ? "cedo" : "tarde"}`,
  ].filter(Boolean);
  return parts.length ? `${(parts as string[]).join(", ")}.`.replace(/^./, (c) => c.toUpperCase()) : "";
}

function ChartBox({ title, hint, children }: { title: string; hint: string; children: React.ReactNode }) {
  return (
    <div className="min-w-0 rounded-xl border border-border p-4">
      <h3 className="text-sm font-bold text-text">{title}</h3>
      <p className="mb-2 text-xs text-faint">{hint}</p>
      {children}
    </div>
  );
}

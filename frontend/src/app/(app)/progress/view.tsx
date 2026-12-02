"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { GameTag } from "@/components/session-table";
import { ButtonLink, cx, EmptyState, ErrorState, Loading, PageHeader } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { displayName, isoDateTime, lapTimePadded, sectorTime, sessionTypeLabel, shortDateTime, simulatorName } from "@/lib/format";
import type { Progress, ProgressCombo, ProgressSession } from "@/types/api";

const comboKey = (c: { track: { id: string }; car: { id: string } }) => `${c.track.id}|${c.car.id}`;

export function ProgressView() {
  const params = useSearchParams();
  const router = useRouter();
  const combos = useApi<ProgressCombo[]>("analytics/progress/combos");
  const list = combos.data ?? [];
  const wanted = params.get("track") && params.get("car") ? `${params.get("track")}|${params.get("car")}` : null;
  const current = list.find((c) => comboKey(c) === wanted) ?? list[0];
  const progress = useApi<Progress>(current ? `analytics/progress?track=${current.track.id}&car=${current.car.id}` : null);

  const header = (
    <PageHeader
      tag="Banco de telemetria"
      title="Evolução"
      description="Como você foi de uma sessão para a outra, numa pista com um carro."
      action={
        list.length > 0 && current ? (
          <label className="flex min-w-0 flex-col gap-1 text-xs text-faint max-sm:w-full">
            Pista e carro
            <select
              className="min-h-11 w-full rounded-[10px] border border-border-strong bg-surface-2 px-3 text-sm text-text outline-none focus:border-brand sm:w-[420px]"
              value={comboKey(current)}
              onChange={(e) => {
                const [track, car] = e.target.value.split("|");
                router.replace(`/progress?track=${track}&car=${car}`, { scroll: false });
              }}
            >
              {list.map((c) => (
                <option key={comboKey(c)} value={comboKey(c)}>
                  {displayName(c.track)} · {displayName(c.car)} · {simulatorName(c.simulator)} ({c.sessions} {c.sessions === 1 ? "sessão" : "sessões"})
                </option>
              ))}
            </select>
          </label>
        ) : undefined
      }
    />
  );

  if (combos.loading && !combos.data) return <Loading />;
  if (combos.error) return <ErrorState error={combos.error} onRetry={combos.reload} />;
  if (list.length === 0) {
    return (
      <>
        {header}
        <EmptyState
          title="Nenhuma volta cronometrada ainda"
          description="Depois das primeiras sessões gravadas pelo SimTraceHub Agent, a evolução de cada pista e carro aparece aqui."
          action={<ButtonLink href="/download-agent">Baixar o SimTraceHub Agent</ButtonLink>}
        />
      </>
    );
  }

  return (
    <>
      {header}
      {progress.error ? (
        <ErrorState error={progress.error} onRetry={progress.reload} />
      ) : !progress.data || comboKey(progress.data) !== comboKey(current!) ? (
        <Loading />
      ) : (
        <ProgressBody data={progress.data} />
      )}
    </>
  );
}

/* ───────────── Body ───────────── */

const ms3 = (ms: number) => (Math.abs(ms) / 1000).toFixed(3).replace(".", ",");
/** Signed change in seconds: "−1,834 s". Negative is faster. */
const change = (ms: number) => (ms === 0 ? "±0,000 s" : `${ms < 0 ? "−" : "+"}${ms3(ms)} s`);
const pct = (v: number) => `${(v * 100).toFixed(0)}%`;
const clean = (s: ProgressSession) => (s.timedLaps ? s.validLaps / s.timedLaps : null);

/** First and last session that have the value. */
function ends<T>(sessions: ProgressSession[], pick: (s: ProgressSession) => T | null) {
  const withValue = sessions.filter((s) => pick(s) !== null);
  return withValue.length ? { first: pick(withValue[0])!, last: pick(withValue[withValue.length - 1])!, count: withValue.length } : null;
}

const isWet = (s: ProgressSession) => s.trackCondition === "wet" || s.trackCondition === "mixed";

function ProgressBody({ data }: { data: Progress }) {
  // A wet session is seconds slower: it would hide the evolution in the dry. Off by default, still in the list.
  const wetCount = data.sessions.filter(isWet).length;
  const [withWet, setWithWet] = useState(false);
  const s = withWet ? data.sessions : data.sessions.filter((x) => !isWet(x));
  const few = s.length < 2;
  const record = s.filter((x) => x.isRecord).at(-1);
  const best = ends(s, (x) => x.bestLapMs);
  const pace = ends(s, (x) => x.paceAverageMs);
  const cons = ends(s, (x) => x.consistencyStdDevMs);
  const cleanEnds = ends(s, clean);

  return (
    <>
      <div className="mb-4 flex flex-wrap items-center gap-2 text-sm text-muted">
        <GameTag code={data.simulator.code} />
        <span className="font-semibold text-text">{displayName(data.track)}</span>·<span>{displayName(data.car)}</span>·
        <span>
          {s.length} {s.length === 1 ? "sessão" : "sessões"}
        </span>
      </div>

      {wetCount > 0 && (
        <label className="mb-3 inline-flex cursor-pointer items-center gap-2 text-sm text-muted">
          <input type="checkbox" className="h-4 w-4 accent-[var(--brand)]" checked={withWet} onChange={(e) => setWithWet(e.target.checked)} />
          Incluir {wetCount === 1 ? "a sessão" : `as ${wetCount} sessões`} com pista molhada nos gráficos e no resumo
        </label>
      )}

      {few && (
        <p className="fx-card mb-4 px-5 py-4 text-sm text-muted">
          {data.sessions.length > 1
            ? "Só há uma sessão com pista seca nesta pista com este carro. Inclua as sessões com pista molhada para ver a evolução."
            : "Só há uma sessão com voltas cronometradas nesta pista com este carro. A evolução aparece a partir da segunda."}
        </p>
      )}

      <section className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4" aria-label="Resumo">
        <Summary
          title="Melhor volta"
          value={lapTimePadded(record?.bestLapMs)}
          tone="best"
          note={best && best.count > 1 ? <Change ms={record!.bestLapMs! - best.first} text={`desde a primeira sessão (${lapTimePadded(best.first)})`} /> : "Recorde pessoal nesta combinação"}
        />
        <Summary
          title="Ritmo médio"
          value={lapTimePadded(pace?.last)}
          note={pace && pace.count > 1 ? <Change ms={pace.last - pace.first} text="da primeira para a última sessão" /> : "Média das voltas limpas de ritmo"}
        />
        <Summary
          title="Consistência"
          value={cons ? `±${ms3(cons.last)} s` : "—"}
          note={
            cons && cons.count > 1 ? (
              <Change ms={cons.last - cons.first} text={`antes ±${ms3(cons.first)} s`} />
            ) : (
              "Desvio das voltas de ritmo da última sessão"
            )
          }
        />
        <Summary
          title="Voltas limpas"
          value={cleanEnds ? pct(cleanEnds.last) : "—"}
          note={
            cleanEnds && cleanEnds.count > 1 ? (
              <span className={cx(cleanEnds.last > cleanEnds.first ? "text-success" : cleanEnds.last < cleanEnds.first ? "text-danger" : "text-muted")}>
                {cleanEnds.last === cleanEnds.first ? "igual" : `${cleanEnds.last > cleanEnds.first ? "+" : "−"}${Math.abs(Math.round((cleanEnds.last - cleanEnds.first) * 100))} pontos`}
                <span className="text-muted"> da primeira para a última sessão</span>
              </span>
            ) : (
              "Na última sessão"
            )
          }
        />
      </section>

      {!few && (
        <section className="mt-3 grid gap-3 xl:grid-cols-2" aria-label="Gráficos">
          <ChartCard title="Melhor volta e volta ideal" hint="Mais baixo é melhor. Ponto roxo: novo recorde pessoal.">
            <SessionChart
              sessions={s}
              format={lapTimePadded}
              series={[
                { name: "Melhor volta", color: "var(--brand)", value: (x) => x.bestLapMs },
                { name: "Volta ideal", color: "rgba(237,237,237,0.55)", dashed: true, value: (x) => x.optimalLapMs },
              ]}
              mark={(x) => x.isRecord}
            />
          </ChartCard>
          <ChartCard title="Ritmo médio" hint="Média das voltas limpas de ritmo. Mais baixo é melhor.">
            <SessionChart sessions={s} format={lapTimePadded} series={[{ name: "Ritmo médio", color: "var(--brand)", value: (x) => x.paceAverageMs }]} />
          </ChartCard>
          <ChartCard title="Consistência" hint="Desvio padrão das voltas de ritmo. Mais baixo é mais constante.">
            <SessionChart
              sessions={s}
              format={(v) => `±${ms3(v)} s`}
              series={[{ name: "Consistência", color: "var(--brand)", value: (x) => x.consistencyStdDevMs }]}
            />
          </ChartCard>
          <ChartCard title="Voltas limpas" hint="Parte das voltas cronometradas sem infração. Mais alto é melhor.">
            <SessionChart sessions={s} format={pct} domain={[0, 1]} series={[{ name: "Voltas limpas", color: "var(--brand)", value: clean }]} />
          </ChartCard>
        </section>
      )}

      {!few && <Sectors sessions={s} />}
      <SessionList sessions={data.sessions} />
    </>
  );
}

function Change({ ms, text }: { ms: number; text: string }) {
  return (
    <span>
      <span className={cx("tabular font-mono font-semibold", ms < 0 ? "text-success" : ms > 0 ? "text-danger" : "text-muted")}>{change(ms)}</span>{" "}
      <span className="text-muted">{text}</span>
    </span>
  );
}

function Summary({ title, value, note, tone }: { title: string; value: string; note: ReactNode; tone?: "best" }) {
  return (
    <div className="fx-card px-5 py-4">
      <p className="text-xs text-faint">{title}</p>
      <p className={cx("tabular mt-1 font-mono text-2xl leading-tight font-bold", tone === "best" ? "text-[var(--best)]" : "text-text")}>{value}</p>
      <p className="mt-1.5 text-[13px] leading-snug text-muted">{note}</p>
    </div>
  );
}

function ChartCard({ title, hint, children }: { title: string; hint: string; children: ReactNode }) {
  return (
    <div className="fx-card min-w-0 p-5">
      <h2 className="text-base font-bold text-text">{title}</h2>
      <p className="mb-3 text-xs text-faint">{hint}</p>
      {children}
    </div>
  );
}

/* ───────────── Chart: one point per session ───────────── */

type ChartSeries = { name: string; color: string; dashed?: boolean; value: (s: ProgressSession) => number | null };

function SessionChart({
  sessions,
  series,
  format,
  domain,
  mark,
}: {
  sessions: ProgressSession[];
  series: ChartSeries[];
  format: (v: number) => string;
  domain?: [number, number];
  mark?: (s: ProgressSession) => boolean;
}) {
  const router = useRouter();
  const { timeZone } = useUnits();
  const [hover, setHover] = useState<number | null>(null);
  // Drawn at the real width, so the labels keep their size on a phone.
  const box = useRef<HTMLDivElement>(null);
  const [W, setW] = useState(640);
  useEffect(() => {
    const el = box.current;
    if (!el) return;
    const ro = new ResizeObserver(([e]) => setW(Math.max(240, Math.round(e.contentRect.width))));
    ro.observe(el);
    return () => ro.disconnect();
  }, []);
  const H = 210;
  const pad = { l: 78, r: 16, t: 12, b: 26 };
  const values = series.map((se) => sessions.map(se.value));
  const all = values.flat().filter((v): v is number => v !== null);
  if (all.length === 0) return <p className="py-10 text-center text-sm text-faint">Sem dados suficientes nestas sessões.</p>;

  let [lo, hi] = domain ?? [Math.min(...all), Math.max(...all)];
  if (!domain) {
    const span = hi - lo || Math.abs(hi) * 0.02 || 1;
    lo -= span * 0.12;
    hi += span * 0.12;
  }
  const n = sessions.length;
  const x = (i: number) => (n === 1 ? (pad.l + W - pad.r) / 2 : pad.l + (i * (W - pad.l - pad.r)) / (n - 1));
  const y = (v: number) => pad.t + (1 - (v - lo) / (hi - lo || 1)) * (H - pad.t - pad.b);
  const ticks = [0, 1, 2, 3].map((k) => lo + ((hi - lo) * k) / 3);
  const labelEvery = Math.max(1, Math.ceil(n / Math.max(2, Math.floor((W - pad.l - pad.r) / 56))));

  return (
    <div ref={box} className="relative">
      <svg viewBox={`0 0 ${W} ${H}`} className="h-auto w-full select-none" role="img" aria-label={series.map((s) => s.name).join(" e ")} onMouseLeave={() => setHover(null)}>
        {ticks.map((v) => (
          <g key={v}>
            <line x1={pad.l} x2={W - pad.r} y1={y(v)} y2={y(v)} stroke="var(--border)" strokeDasharray="3 5" />
            <text x={pad.l - 8} y={y(v) + 4} textAnchor="end" fontSize="11" fill="var(--text-faint)" className="tabular font-mono">
              {format(v)}
            </text>
          </g>
        ))}
        {sessions.map((s, i) =>
          i % labelEvery === 0 || i === n - 1 ? (
            <text key={s.sessionId} x={x(i)} y={H - 6} textAnchor="middle" fontSize="11" fill="var(--text-faint)" className="tabular font-mono">
              {shortDateTime(s.startedAt, timeZone).slice(0, 5)}
            </text>
          ) : null,
        )}
        {hover !== null && <line x1={x(hover)} x2={x(hover)} y1={pad.t} y2={H - pad.b} stroke="var(--border-strong)" />}
        {series.map((se, k) => {
          let d = "";
          let pen = false;
          values[k].forEach((v, i) => {
            if (v === null) return void (pen = false);
            d += `${pen ? "L" : "M"}${x(i).toFixed(1)},${y(v).toFixed(1)}`;
            pen = true;
          });
          return <path key={se.name} d={d} fill="none" stroke={se.color} strokeWidth={2} strokeDasharray={se.dashed ? "5 5" : undefined} strokeLinejoin="round" />;
        })}
        {[...series.keys()].reverse().map((k) => {
          const se = series[k];
          return values[k].map((v, i) =>
            v === null ? null : (
              <circle
                key={`${se.name}-${i}`}
                cx={x(i)}
                cy={y(v)}
                r={hover === i ? 5 : 3.5}
                fill={k === 0 && mark?.(sessions[i]) ? "var(--best)" : sessions[i].trackCondition === "wet" || sessions[i].trackCondition === "mixed" ? "var(--surface)" : se.color}
                stroke={k === 0 && mark?.(sessions[i]) ? "var(--best)" : se.color}
                strokeWidth={1.5}
              />
            ),
          );
        })}
        {/* Wide invisible bands: hover shows the session, click opens it. */}
        {sessions.map((s, i) => (
          <rect
            key={s.sessionId}
            x={n === 1 ? pad.l : x(i) - (W - pad.l - pad.r) / (2 * (n - 1))}
            y={0}
            width={n === 1 ? W - pad.l - pad.r : (W - pad.l - pad.r) / (n - 1)}
            height={H}
            fill="transparent"
            className="cursor-pointer"
            onMouseEnter={() => setHover(i)}
            onClick={() => router.push(`/sessions/${s.sessionId}`)}
          />
        ))}
      </svg>
      {hover !== null && (
        <div
          className="pointer-events-none absolute top-1 z-10 rounded-lg border border-border-strong bg-bg-elevated px-3 py-2 text-xs shadow-xl"
          style={x(hover) > W / 2 ? { right: `${((W - x(hover)) / W) * 100 + 2}%` } : { left: `${(x(hover) / W) * 100 + 2}%` }}
        >
          <p className="tabular mb-1 font-mono text-faint">{isoDateTime(sessions[hover].startedAt, timeZone)}</p>
          {series.map((se, k) => (
            <p key={se.name} className="tabular font-mono" style={{ color: se.color }}>
              {se.name}: <span className="text-text">{values[k][hover] === null ? "—" : format(values[k][hover]!)}</span>
            </p>
          ))}
          {mark?.(sessions[hover]) && <p className="mt-1 text-[var(--best)]">Novo recorde pessoal</p>}
          {sessions[hover].trackCondition && sessions[hover].trackCondition !== "dry" && <p className="mt-1 text-muted">Pista molhada</p>}
        </div>
      )}
    </div>
  );
}

/* ───────────── Sectors ───────────── */

function Sectors({ sessions }: { sessions: ProgressSession[] }) {
  // Only sessions with every sector of the same split: comparing different splits would mislead.
  const count = Math.max(0, ...sessions.map((s) => s.sectorBestMs.length));
  const usable = sessions.filter((s) => s.sectorBestMs.length === count && s.sectorBestMs.every((v) => v !== null));
  if (count < 2 || usable.length < 2) return null;
  const first = usable[0];
  const last = usable[usable.length - 1];
  const rows = Array.from({ length: count }, (_, i) => {
    const best = Math.min(...usable.map((s) => s.sectorBestMs[i]!));
    return { i, first: first.sectorBestMs[i]!, last: last.sectorBestMs[i]!, best };
  });
  const gains = rows.map((r) => r.last - r.first);
  const most = gains.indexOf(Math.min(...gains));

  return (
    <section className="fx-card mt-3 p-5" aria-labelledby="sectors-title">
      <h2 id="sectors-title" className="text-base font-bold text-text">
        Setores
      </h2>
      <p className="mb-3 text-xs text-faint">Melhor tempo limpo de cada setor na primeira e na última sessão com todos os setores.</p>
      <div className="overflow-x-auto rounded-xl border border-border">
        <table className="fx-table w-full text-left whitespace-nowrap">
          <thead>
            <tr>
              <th>Setor</th>
              <th className="text-right">Primeira sessão</th>
              <th className="text-right">Última sessão</th>
              <th className="text-right">Diferença</th>
              <th className="text-right">Melhor de todas</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.i}>
                <td className="font-semibold text-text">
                  S{r.i + 1}
                  {gains[r.i] < 0 && r.i === most && <span className="fx-pill ml-2 bg-brand/10 text-brand">maior ganho</span>}
                </td>
                <td className="tabular text-right font-mono text-muted">{sectorTime(r.first)}</td>
                <td className="tabular text-right font-mono text-text">{sectorTime(r.last)}</td>
                <td className={cx("tabular text-right font-mono", gains[r.i] < 0 ? "text-success" : gains[r.i] > 0 ? "text-danger" : "text-muted")}>
                  {change(gains[r.i]).replace(" s", "")}
                </td>
                <td className="tabular text-right font-mono text-[var(--best)]">{sectorTime(r.best)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}

/* ───────────── Sessions ───────────── */

function SessionList({ sessions }: { sessions: ProgressSession[] }) {
  const { timeZone } = useUnits();
  return (
    <section className="mt-3" aria-labelledby="sessions-title">
      <h2 id="sessions-title" className="mb-2.5 text-lg font-bold text-text">
        Sessões
      </h2>
      <div className="fx-card overflow-x-auto">
        <table className="fx-table w-full text-left whitespace-nowrap">
          <thead>
            <tr>
              <th>Data</th>
              <th>Tipo</th>
              <th className="text-right">Voltas limpas</th>
              <th className="text-right">Melhor volta</th>
              <th className="text-right">Ritmo médio</th>
              <th className="text-right">Consistência</th>
              <th className="text-right">Volta ideal</th>
            </tr>
          </thead>
          <tbody>
            {[...sessions].reverse().map((s) => (
              <tr key={s.sessionId} className="relative">
                <td>
                  <Link href={`/sessions/${s.sessionId}`} className="tabular font-mono text-[13px] text-text after:absolute after:inset-0 hover:underline">
                    {isoDateTime(s.startedAt, timeZone)}
                  </Link>
                  {s.trackCondition === "wet" && <span className="fx-pill ml-2 bg-[rgba(56,189,248,0.1)] text-[#38bdf8]">molhada</span>}
                  {s.trackCondition === "mixed" && <span className="fx-pill ml-2 bg-[rgba(56,189,248,0.1)] text-[#38bdf8]">seca e molhada</span>}
                </td>
                <td className="text-muted">{s.sessionType ? (sessionTypeLabel[s.sessionType] ?? s.sessionType) : "—"}</td>
                <td className="tabular text-right font-mono text-muted">
                  {s.validLaps}/{s.timedLaps}
                </td>
                <td className="text-right">
                  <span className={cx("tabular font-mono", s.isRecord ? "fx-best" : "text-text")} title={s.isRecord ? "Novo recorde pessoal nesta sessão" : undefined}>
                    {lapTimePadded(s.bestLapMs)}
                  </span>
                </td>
                <td className="tabular text-right font-mono text-text">{lapTimePadded(s.paceAverageMs)}</td>
                <td className="tabular text-right font-mono text-muted">{s.consistencyStdDevMs === null ? "—" : `±${ms3(s.consistencyStdDevMs)} s`}</td>
                <td className="tabular text-right font-mono text-muted">{lapTimePadded(s.optimalLapMs)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}

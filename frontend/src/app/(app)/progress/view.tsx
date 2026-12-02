"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useMemo, useState, type ReactNode } from "react";
import { GameTag } from "@/components/session-table";
import { Breadcrumb, ButtonLink, cx, ErrorState, Loading, OpenMark, PageHeader } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { displayName, isoDateTime, lapTimePadded, sectorTime, sessionTypeLabel } from "@/lib/format";
import type { Progress, ProgressCombo, ProgressSession } from "@/types/api";
import { EmptyCard, GAMES, qs } from "../leaderboards/shared";
import { CornerEvolution } from "./corner-evolution";
import { SessionChart } from "./session-chart";

const comboKey = (c: { track: { id: string }; car: { id: string } }) => `${c.track.id}|${c.car.id}`;

type Group = { id: string; ref: ProgressCombo["track"]; sessions: number; best: number | null; last: string; count: number };

/** Combos grouped by track or car: sessions added up, best lap and last session of the group. */
function groupBy(list: ProgressCombo[], key: "track" | "car"): Group[] {
  const map = new Map<string, Group>();
  for (const c of list) {
    const ref = c[key];
    const g = map.get(ref.id) ?? { id: ref.id, ref, sessions: 0, best: null, last: c.lastSessionAt, count: 0 };
    g.sessions += c.sessions;
    g.count += 1;
    if (c.bestLapMs !== null && (g.best === null || c.bestLapMs < g.best)) g.best = c.bestLapMs;
    if (c.lastSessionAt > g.last) g.last = c.lastSessionAt;
    map.set(ref.id, g);
  }
  return [...map.values()].sort((x, y) => y.sessions - x.sessions || y.last.localeCompare(x.last));
}

/** Same steps as the classifications: game, then track, then car, then the evolution. */
export function ProgressView() {
  const params = useSearchParams();
  const combos = useApi<ProgressCombo[]>("analytics/progress/combos");
  const list = useMemo(() => combos.data ?? [], [combos.data]);

  const trackId = params.get("track");
  const carId = params.get("car");
  // Without a game in the URL: the game of the chosen track, else of the most recent session.
  const latest = list.reduce<ProgressCombo | undefined>((m, c) => (!m || c.lastSessionAt > m.lastSessionAt ? c : m), undefined);
  const game = params.get("game") ?? list.find((c) => c.track.id === trackId)?.simulator.code ?? latest?.simulator.code ?? GAMES[0].code;
  const inGame = list.filter((c) => c.simulator.code === game);
  const track = inGame.find((c) => c.track.id === trackId)?.track ?? null;
  const combo = track ? inGame.find((c) => c.track.id === track.id && c.car.id === carId) : undefined;
  const progress = useApi<Progress>(combo ? `analytics/progress?track=${combo.track.id}&car=${combo.car.id}` : null);
  const href = (v: { game?: string; track?: string; car?: string }) => `/progress?${qs({ game: v.game ?? game, track: v.track, car: v.car })}`;

  const header = (
    <>
      <PageHeader tag="Banco de telemetria" title="Evolução" description="Como você foi de uma sessão para a outra, por jogo, pista e carro." />
      <div className="mb-[22px] flex flex-wrap items-center gap-3">
        <div className="fx-seg" role="tablist" aria-label="Jogo">
          {GAMES.map((g) => (
            <Link key={g.code} href={href({ game: g.code })} role="tab" aria-selected={g.code === game} data-on={g.code === game} className="fx-tab">
              {g.label}
            </Link>
          ))}
        </div>
      </div>
    </>
  );

  if (combos.loading && !combos.data) return <Loading />;
  if (combos.error) return <ErrorState error={combos.error} onRetry={combos.reload} />;

  if (!track) {
    const tracks = groupBy(inGame, "track");
    return (
      <>
        {header}
        {tracks.length === 0 ? (
          <EmptyCard
            title="Nenhuma volta cronometrada neste jogo"
            text="Depois das primeiras sessões gravadas pelo SimTraceHub Agent neste jogo, a evolução de cada pista e carro aparece aqui."
            action={<ButtonLink href="/download-agent" variant="secondary">Baixar o SimTraceHub Agent</ButtonLink>}
          />
        ) : (
          <GroupTable kind="Pista" rows={tracks} hrefOf={(g) => href({ track: g.id })} />
        )}
      </>
    );
  }

  if (!combo) {
    const cars = groupBy(inGame.filter((c) => c.track.id === track.id), "car");
    return (
      <>
        {header}
        <Breadcrumb href={href({})} label="Pistas" crumb={displayName(track)} />
        <GroupTable kind="Carro" rows={cars} hrefOf={(g) => href({ track: track.id, car: g.id })} />
      </>
    );
  }

  return (
    <>
      {header}
      <Breadcrumb href={href({})} label="Pistas" crumb={<Link href={href({ track: track.id })} className="hover:underline">{displayName(track)}</Link>}>
        <span className="text-faint" aria-hidden>
          /
        </span>
        <span className="text-text">{displayName(combo.car)}</span>
      </Breadcrumb>
      {progress.error ? (
        <ErrorState error={progress.error} onRetry={progress.reload} />
      ) : !progress.data || comboKey(progress.data) !== comboKey(combo) ? (
        <Loading />
      ) : (
        <ProgressBody data={progress.data} />
      )}
    </>
  );
}

/** Tracks of a game or cars of a track, the most driven first. */
function GroupTable({ kind, rows, hrefOf }: { kind: "Pista" | "Carro"; rows: Group[]; hrefOf: (g: Group) => string }) {
  const { timeZone } = useUnits();
  return (
    <div className="fx-card overflow-x-auto">
      <table className="fx-table w-full text-left whitespace-nowrap">
        <thead>
          <tr>
            <th>{kind}</th>
            <th className="text-right">Sessões</th>
            {kind === "Pista" && <th className="text-right">Carros</th>}
            <th className="text-right">Recorde pessoal</th>
            <th className="text-right">Última sessão</th>
            <th aria-label="Abrir" />
          </tr>
        </thead>
        <tbody>
          {rows.map((g) => (
            <tr key={g.id} className="relative">
              <td>
                <Link href={hrefOf(g)} className="font-semibold text-text after:absolute after:inset-0">
                  {displayName(g.ref)}
                </Link>
              </td>
              <td className="tabular text-right font-mono text-muted">{g.sessions}</td>
              {kind === "Pista" && <td className="tabular text-right font-mono text-muted">{g.count}</td>}
              <td className="text-right">{g.best === null ? <span className="text-muted">—</span> : <span className="fx-best tabular font-mono">{lapTimePadded(g.best)}</span>}</td>
              <td className="tabular text-right font-mono text-[13px] text-muted">{isoDateTime(g.last, timeZone)}</td>
              <td className="w-10 text-right">
                <OpenMark />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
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
      {!few && <CornerEvolution sessions={s} simulator={data.simulator.code} />}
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

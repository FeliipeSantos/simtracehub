"use client";

import Link from "next/link";
import { useMemo, useState } from "react";
import { DownloadAgentButton } from "@/components/agent-setup";
import { SessionTable } from "@/components/session-table";
import { TrackOutline } from "@/components/track-outline";
import { cx, ErrorState, Skeleton } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { date, duration, lapTime, prettyName } from "@/lib/format";
import type { Dashboard } from "@/types/api";

type Day = Dashboard["activity"][number];

const EMPTY: Dashboard = {
  totals: { sessions: 0, laps: 0, validLaps: 0, driveTimeMs: 0, tracks: 0, cars: 0 },
  today: { sessions: 0, laps: 0, validLaps: 0, driveTimeMs: 0, tracks: 0, cars: 0 },
  activity: [],
  recentSessions: [],
  personalBests: [],
  streak: { currentDays: 0, longestDays: 0, drivenToday: false },
  localDate: "",
};

const ratio = (valid: number, total: number) => (total > 0 ? valid / total : 0);
const pct = (r: number) => `${(r * 100).toFixed(1)}%`;

const CARD = "rounded-2xl border border-border bg-surface shadow-[inset_0_1px_0_rgba(255,255,255,0.04)]";
const LABEL = "text-xs font-medium text-faint";
const TITLE = "text-xl leading-tight font-bold tracking-[-0.3px] text-text";
const FIGURE = "tabular font-mono text-[32px] leading-[1.15] font-bold";

/** Dashboard: indicators are always shown — zeroed when there is no data yet, filled as sessions arrive. */
export function DashboardView() {
  const { data, error, loading, reload } = useApi<Dashboard>("analytics/dashboard");
  const d = data ?? EMPTY;
  const pending = loading && !data;

  return (
    <div className="dashboard-bg -mx-4 -mt-6 -mb-16 min-h-screen px-4 pt-8 pb-16 sm:-mx-6 sm:px-6">
      <div className="flex flex-col gap-6">
        <header>
          <h1 className="text-[34px] leading-[1.4] font-bold tracking-[-0.6px] text-text">Painel</h1>
          <p className="text-[15px] text-muted">Visão geral da sua atividade e dos seus melhores tempos.</p>
        </header>
        {error && <ErrorState error={error} onRetry={reload} />}

        <TodayCards data={d} pending={pending} />
        <ActivityCard activity={d.activity} pending={pending} />
        <RecentSessions data={d} pending={pending} />
        {d.personalBests.length > 0 && <PersonalBests data={d} />}
      </div>
    </div>
  );
}

/* ---------------------------------------------------------------- today */

function TodayCards({ data, pending }: { data: Dashboard; pending: boolean }) {
  const t = data.today;
  const clean = ratio(t.validLaps, t.laps);
  const s = data.streak;
  const streakMessage = s.drivenToday
    ? { text: "Sequência garantida hoje", tone: "text-brand" }
    : s.currentDays > 0
      ? { text: "Pilote hoje para estender ›", tone: "text-warning" }
      : { text: "Pilote hoje para começar ›", tone: "text-muted" };
  // The API lists the records from the newest to the oldest.
  const best = data.personalBests[0];
  const card = cx(CARD, "flex min-w-0 flex-col gap-2 p-[18px]");

  return (
    <section aria-label="Hoje" className="grid grid-cols-[repeat(auto-fit,minmax(min(240px,100%),1fr))] gap-3">
      <div className={card}>
        <span className={LABEL}>Tempo pilotado hoje</span>
        {pending ? <Skeleton className="h-10 w-28" /> : <span className={FIGURE}>{duration(t.driveTimeMs)}</span>}
        <span className="text-[13px] text-muted">Tempo de sessão acumulado hoje</span>
      </div>

      <div className={card}>
        <span className={LABEL}>Voltas limpas hoje</span>
        {pending ? (
          <Skeleton className="h-10 w-32" />
        ) : (
          <span className="flex flex-wrap items-baseline gap-x-2">
            <span className={FIGURE}>{pct(clean)}</span>
            <span className="text-[13px] text-muted">
              {t.validLaps} / {t.laps} limpas
            </span>
          </span>
        )}
        <div className="mt-auto h-1.5 overflow-hidden rounded-[3px] bg-surface-2" aria-hidden>
          <div className="h-full bg-brand transition-all" style={{ width: `${clean * 100}%` }} />
        </div>
      </div>

      <div className={card}>
        <div className="flex justify-between gap-2">
          <span className={LABEL}>Sequência diária</span>
          <span className={LABEL}>
            Recorde <span className="tabular font-mono text-text">{s.longestDays}d</span>
          </span>
        </div>
        {pending ? (
          <Skeleton className="h-10 w-20" />
        ) : (
          <span className="flex items-baseline gap-1.5">
            <span className={cx(FIGURE, s.currentDays > 0 ? "text-warning" : "text-text")}>{s.currentDays}</span>
            <span className="font-mono text-[15px] text-muted">{s.currentDays === 1 ? "dia" : "dias"}</span>
          </span>
        )}
        <span className={cx("text-[13px] font-medium", streakMessage.tone)}>{streakMessage.text}</span>
      </div>

      <BestCard best={best} several={data.personalBests.length > 1} pending={pending} />
    </section>
  );
}

function BestCard({ best, several, pending }: { best: Dashboard["personalBests"][number] | undefined; several: boolean; pending: boolean }) {
  const body = (
    <>
      <span className="flex justify-between gap-2">
        <span className={LABEL}>Melhor volta</span>
        {several && <span className={LABEL}>recorde mais recente</span>}
      </span>
      {pending ? <Skeleton className="h-10 w-36" /> : <span className={cx(FIGURE, best ? "text-[var(--best)]" : "text-faint")}>{best ? lapTime(best.lapTimeMs) : "—"}</span>}
      <span className="truncate text-[13px] text-muted">{best ? `${prettyName(best.trackName)} · ${prettyName(best.carName)}` : "Nenhuma volta limpa ainda"}</span>
    </>
  );
  const style =
    "flex min-w-0 flex-col gap-2 rounded-2xl border border-[rgba(196,107,255,0.35)] bg-[linear-gradient(180deg,rgba(196,107,255,0.08),var(--surface)_70%)] p-[18px] shadow-[inset_0_1px_0_rgba(255,255,255,0.04)]";
  return best ? (
    <Link href={`/sessions/${best.sessionId}`} className={cx(style, "transition-colors hover:border-[rgba(196,107,255,0.6)]")}>
      {body}
    </Link>
  ) : (
    <div className={style}>{body}</div>
  );
}

/* ---------------------------------------------------------------- activity (last 100 days) */

function ActivityCard({ activity, pending }: { activity: Day[]; pending: boolean }) {
  const [hover, setHover] = useState<number | null>(null);
  const totals = useMemo(() => {
    const laps = activity.reduce((a, x) => a + x.laps, 0);
    const valid = activity.reduce((a, x) => a + x.validLaps, 0);
    const drive = activity.reduce((a, x) => a + x.driveTimeMs, 0);
    const maxDrive = Math.max(0, ...activity.map((x) => x.driveTimeMs));
    return { clean: ratio(valid, laps), drive, maxDrive };
  }, [activity]);

  const months = useMemo(() => {
    const all = activity
      .map((x, i) => ({ i, d: new Date(`${x.date}T00:00:00Z`) }))
      .filter(({ i, d }) => i === 0 || d.getUTCDate() === 1)
      .map(({ i, d }) => ({ i, label: d.toLocaleDateString("pt-BR", { month: "short", timeZone: "UTC" }) }));
    // The first month can have only a few days left: its name would run into the next one.
    return all.filter((m, k) => k === all.length - 1 || all[k + 1].i - m.i >= 9);
  }, [activity]);

  const day = hover !== null ? activity[hover] : null;

  return (
    <section className={cx(CARD, "flex flex-col gap-[18px] px-4 py-[22px] sm:px-6")} aria-label="Atividade dos últimos 100 dias">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex flex-col gap-1">
          <span className={LABEL}>Atividade dos últimos 100 dias</span>
          <h2 className={TITLE}>Voltas limpas e tempo pilotado</h2>
        </div>
        <div className="flex gap-2">
          <span className="tabular rounded-lg border border-brand/30 bg-brand/10 px-2.5 py-1.5 font-mono text-xs text-brand">{pct(totals.clean)} limpas</span>
          <span className="tabular rounded-lg border border-border-strong bg-surface-2 px-2.5 py-1.5 font-mono text-xs text-text">{duration(totals.drive)} total</span>
        </div>
      </div>

      {pending ? (
        <Skeleton className="h-72" />
      ) : (
        <>
          <Bars
            title="Voltas limpas (%)"
            color="var(--brand)"
            glow
            scale="100%"
            days={activity}
            value={(x) => (x.laps > 0 ? ratio(x.validLaps, x.laps) : null)}
            hover={hover}
            onHover={setHover}
          />
          <div>
            <Bars
              title="Tempo pilotado"
              color="var(--text)"
              scale={totals.maxDrive > 0 ? duration(totals.maxDrive) : "1m"}
              days={activity}
              value={(x) => (totals.maxDrive > 0 && x.driveTimeMs > 0 ? x.driveTimeMs / totals.maxDrive : null)}
              hover={hover}
              onHover={setHover}
            />
            <div className="relative mt-1.5 h-4 font-mono text-[11px] text-faint" aria-hidden>
              {months.map((m) => (
                <span key={m.i} className="absolute" style={{ left: `${(m.i / Math.max(1, activity.length)) * 100}%` }}>
                  {m.label}
                </span>
              ))}
            </div>
          </div>
        </>
      )}

      <p className="tabular text-right text-xs text-faint">
        {day ? (
          <>
            <span className="text-text">{new Date(`${day.date}T00:00:00Z`).toLocaleDateString("pt-BR", { timeZone: "UTC" })}</span>
            {" · "}
            {day.laps > 0 ? `${pct(ratio(day.validLaps, day.laps))} limpas (${day.validLaps}/${day.laps})` : "sem voltas"}
            {" · "}
            {duration(day.driveTimeMs)}
          </>
        ) : (
          "Passe o mouse sobre uma barra para ver o dia"
        )}
      </p>
    </section>
  );
}

function Bars({
  title,
  color,
  glow,
  scale,
  days,
  value,
  hover,
  onHover,
}: {
  title: string;
  color: string;
  glow?: boolean;
  scale: string;
  days: Day[];
  /** 0..1, null when there is nothing to show that day. */
  value: (d: Day) => number | null;
  hover: number | null;
  onHover: (i: number | null) => void;
}) {
  return (
    <div className="flex flex-col gap-1.5">
      <div className="flex justify-between text-xs">
        <span className="flex items-center gap-1.5 font-semibold text-text">
          <span className="h-2 w-2 rounded-[2px]" style={{ background: color }} aria-hidden /> {title}
        </span>
        <span className="tabular font-mono text-faint">escala {scale}</span>
      </div>
      <div className="dashboard-bars flex h-[110px] items-stretch border-b border-dashed border-border-strong" onMouseLeave={() => onHover(null)} role="img" aria-label={`${title}, por dia, nos últimos 100 dias`}>
        {days.map((d, i) => {
          const v = value(d);
          return (
            <div key={d.date} onMouseEnter={() => onHover(i)} className={cx("flex min-w-0 flex-1 items-end px-px", hover === i && "bg-white/[0.04]")}>
              <div
                className="w-full rounded-t-[2px] transition-opacity"
                style={
                  v === null
                    ? { height: 2, background: "rgba(237,237,237,0.06)" }
                    : {
                        height: `max(2px, ${v * 100}%)`,
                        background: color,
                        boxShadow: glow && v > 0 ? "0 0 10px rgba(45,212,191,0.5)" : undefined,
                        opacity: hover === null || hover === i ? 1 : 0.55,
                      }
                }
              />
            </div>
          );
        })}
      </div>
    </div>
  );
}

/* ---------------------------------------------------------------- sessions / bests */

function RecentSessions({ data, pending }: { data: Dashboard; pending: boolean }) {
  return (
    <section className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className={TITLE}>Últimas 10 sessões</h2>
        <Link href="/sessions" className="inline-flex min-h-9 items-center rounded-[10px] border border-border-strong px-3.5 text-[13px] font-semibold text-text transition-colors hover:bg-surface-2">
          Ver todas as sessões →
        </Link>
      </div>

      {pending ? (
        <Skeleton className="h-40 rounded-2xl" />
      ) : data.recentSessions.length > 0 ? (
        <SessionTable sessions={data.recentSessions} tags />
      ) : (
        <div className={cx(CARD, "px-6 py-12")}>
          <div className="flex flex-col items-center text-center">
            <span className="grid h-14 w-14 place-items-center rounded-xl border border-border bg-surface-2">
              <svg viewBox="0 0 24 24" className="h-6 w-6" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
                <path d="M6 20V14M12 20V6M18 20v-9" />
              </svg>
            </span>
            <p className="mt-5 text-lg font-semibold">Nenhuma sessão gravada ainda</p>
            <p className="mt-2 max-w-lg text-muted">
              Abra o seu simulador com o SimTraceHub Agent rodando em segundo plano. As sessões e voltas aparecem aqui automaticamente
              conforme você pilota.
            </p>
            <DownloadAgentButton className="mt-6" variant="secondary" />
          </div>
        </div>
      )}
    </section>
  );
}

function PersonalBests({ data }: { data: Dashboard }) {
  const { timeZone } = useUnits();
  return (
    <section className="flex flex-col gap-3">
      <h2 className={TITLE}>Recordes pessoais</h2>
      <ul className="flex flex-col gap-3">
        {data.personalBests.map((pb) => (
          <li key={pb.lapId}>
            <Link href={`/sessions/${pb.sessionId}`} className={cx(CARD, "flex flex-wrap items-center gap-x-4 gap-y-2 px-[22px] py-[18px] transition-colors hover:border-border-strong")}>
              <TrackOutline lapId={pb.lapId} track={prettyName(pb.trackName)} />
              <div className="min-w-[160px] flex-1">
                <div className="text-[15px] font-semibold text-text">{prettyName(pb.trackName)}</div>
                <div className="text-xs text-faint">
                  {prettyName(pb.carName)} · {date(pb.setAt, timeZone)}
                </div>
              </div>
              <span className="tabular font-mono text-[22px] font-bold text-[var(--best)]">{lapTime(pb.lapTimeMs)}</span>
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}

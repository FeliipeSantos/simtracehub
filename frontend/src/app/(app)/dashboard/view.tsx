"use client";

import Link from "next/link";
import { useMemo, useState } from "react";
import { DownloadAgentButton } from "@/components/agent-setup";
import { SessionTable } from "@/components/session-table";
import { Card, cx, ErrorState, PageHeader, Skeleton } from "@/components/ui";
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

/** Dashboard: indicators are always shown — zeroed when there is no data yet, filled as sessions arrive. */
export function DashboardView() {
  const { data, error, loading, reload } = useApi<Dashboard>("analytics/dashboard");
  const d = data ?? EMPTY;
  const pending = loading && !data;

  return (
    <>
      <PageHeader title="Painel" description="Visão geral da sua atividade e dos seus melhores tempos." />
      {error && (
        <div className="mb-6">
          <ErrorState error={error} onRetry={reload} />
        </div>
      )}

      <div className="grid gap-6 xl:grid-cols-[1.75fr_1fr]">
        <ActivityCard activity={d.activity} pending={pending} />
        <TodayCard data={d} pending={pending} />
      </div>

      <RecentSessions data={d} pending={pending} />

      {d.personalBests.length > 0 && <PersonalBests data={d} />}
    </>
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

  const months = useMemo(
    () =>
      activity
        .map((x, i) => ({ i, d: new Date(`${x.date}T00:00:00Z`) }))
        .filter(({ i, d }) => i === 0 || d.getUTCDate() === 1)
        .map(({ i, d }) => ({ i, label: d.toLocaleDateString("pt-BR", { month: "short", timeZone: "UTC" }) })),
    [activity],
  );

  const day = hover !== null ? activity[hover] : null;

  return (
    <Card className="p-6">
      <div className="mb-5 flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="text-sm text-muted">Atividade dos últimos 100 dias</p>
          <h2 className="mt-1 text-xl leading-tight font-medium text-white">Voltas limpas (%) e tempo pilotado</h2>
        </div>
        <div className="flex gap-2 text-xs">
          <span className="rounded-md border border-success/40 px-2 py-0.5">
            <span className="tabular font-mono font-semibold text-success">{pct(totals.clean)}</span> <span className="text-success">limpas</span>
          </span>
          <span className="rounded-md border border-border-strong px-2 py-0.5">
            <span className="tabular font-mono font-semibold">{duration(totals.drive)}</span> <span className="text-muted">total</span>
          </span>
        </div>
      </div>

      {pending ? (
        <Skeleton className="h-72" />
      ) : (
        <>
          <ChartPanel
            title="Voltas limpas (%)"
            dot="bg-success"
            scale="100%"
            ticks={["100%", "50%"]}
            days={activity}
            value={(x) => (x.laps > 0 ? ratio(x.validLaps, x.laps) : null)}
            color="var(--success)"
            hover={hover}
            onHover={setHover}
          />
          <ChartPanel
            title="Tempo pilotado"
            dot="bg-text"
            scale={totals.maxDrive > 0 ? duration(totals.maxDrive) : "1m"}
            ticks={[]}
            days={activity}
            value={(x) => (totals.maxDrive > 0 && x.driveTimeMs > 0 ? x.driveTimeMs / totals.maxDrive : null)}
            color="var(--text-muted)"
            hover={hover}
            onHover={setHover}
          />
          <div className="relative mt-1 h-4 text-[11px] text-faint">
            {months.map((m) => (
              <span key={m.i} className="absolute" style={{ left: `${(m.i / Math.max(1, activity.length)) * 100}%` }}>
                {m.label}
              </span>
            ))}
          </div>
        </>
      )}

      <div className="mt-5 flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4 text-sm">
        <div className="flex gap-4 text-muted">
          <span className="flex items-center gap-1.5">
            <span className="h-2 w-2 rounded-sm bg-success" /> Voltas limpas (%)
          </span>
          <span className="flex items-center gap-1.5">
            <span className="h-2 w-2 rounded-sm bg-text" /> Tempo pilotado
          </span>
        </div>
        <p className="tabular text-muted">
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
      </div>
    </Card>
  );
}

function ChartPanel({
  title,
  dot,
  scale,
  ticks,
  days,
  value,
  color,
  hover,
  onHover,
}: {
  title: string;
  dot: string;
  scale: string;
  ticks: string[];
  days: Day[];
  value: (d: Day) => number | null;
  color: string;
  hover: number | null;
  onHover: (i: number | null) => void;
}) {
  const width = 1000;
  const height = 120;
  const barW = width / Math.max(1, days.length);

  return (
    <div className="mb-3">
      <div className="mb-2 flex items-center justify-between font-mono text-xs">
        <span className="flex items-center gap-2 font-semibold text-text">
          <span className={cx("h-2 w-2 rounded-sm", dot)} /> {title}
        </span>
        <span className="text-faint">Escala: {scale}</span>
      </div>
      <div className="relative">
        {ticks.map((t, i) => (
          <span key={t} className="pointer-events-none absolute left-1 text-[10px] text-faint" style={{ top: `${(i / 2) * 100}%` }}>
            {t}
          </span>
        ))}
        <svg viewBox={`0 0 ${width} ${height}`} preserveAspectRatio="none" className="h-28 w-full" onMouseLeave={() => onHover(null)}>
          {[0, 0.5].map((g) => (
            <line key={g} x1="0" x2={width} y1={g * height + 1} y2={g * height + 1} stroke="var(--border)" strokeDasharray="4 6" />
          ))}
          <line x1="0" x2={width} y1={height - 1} y2={height - 1} stroke="var(--border-strong)" strokeDasharray="4 3" />
          {days.map((d, i) => {
            const v = value(d);
            const h = v === null ? 0 : Math.max(2, v * (height - 4));
            return (
              <g key={d.date} onMouseEnter={() => onHover(i)}>
                <rect x={i * barW} y={0} width={barW} height={height} fill={hover === i ? "rgba(255,255,255,0.04)" : "transparent"} />
                {h > 0 && (
                  <rect
                    x={i * barW + barW * 0.15}
                    y={height - 1 - h}
                    width={barW * 0.7}
                    height={h}
                    rx="1.5"
                    fill={color}
                    opacity={hover === null || hover === i ? 1 : 0.55}
                  />
                )}
              </g>
            );
          })}
        </svg>
      </div>
    </div>
  );
}

/* ---------------------------------------------------------------- today */

function TodayCard({ data, pending }: { data: Dashboard; pending: boolean }) {
  const t = data.today;
  const clean = ratio(t.validLaps, t.laps);
  const s = data.streak;
  const streakMessage = s.drivenToday
    ? { text: "Sequência garantida hoje", tone: "text-success" }
    : s.currentDays > 0
      ? { text: "Pilote hoje para estender", tone: "text-danger" }
      : { text: "Pilote hoje para começar", tone: "text-muted" };

  return (
    <Card className="p-6">
      <p className="text-sm text-muted">Desempenho diário</p>
      <h2 className="mt-1 text-xl leading-tight font-medium text-white">Hoje</h2>

      <div className="mt-5 space-y-4">
        <Tile label="Tempo pilotado" pending={pending}>
          <p className="tabular font-mono text-[28px] leading-[1.1] font-semibold">{duration(t.driveTimeMs)}</p>
          <p className="mt-2 text-sm text-muted">Tempo de sessão acumulado hoje</p>
        </Tile>

        <Tile label="Proporção de voltas limpas" pending={pending}>
          <p className="flex items-baseline gap-2">
            <span className="tabular font-mono text-[28px] leading-[1.1] font-semibold">{pct(clean)}</span>
            <span className="text-sm text-muted">
              ({t.validLaps} / {t.laps} limpas)
            </span>
          </p>
          <div className="mt-3 h-2 overflow-hidden rounded-full bg-surface-2">
            <div className="h-full rounded-full bg-success transition-all" style={{ width: `${clean * 100}%` }} />
          </div>
        </Tile>

        <Tile label="Sequência diária" pending={pending}>
          <p className="flex items-baseline gap-2">
            <span className="tabular font-mono text-[28px] leading-[1.1] font-semibold">{s.currentDays}</span>
            <span className="font-mono text-muted">{s.currentDays === 1 ? "dia" : "dias"}</span>
          </p>
          <div className="mt-2 flex items-center justify-between text-sm">
            <span className={streakMessage.tone}>{streakMessage.text}</span>
            <span className="text-muted">
              Recorde: <span className="tabular text-text">{s.longestDays}d</span>
            </span>
          </div>
        </Tile>
      </div>
    </Card>
  );
}

function Tile({ label, pending, children }: { label: string; pending: boolean; children: React.ReactNode }) {
  return (
    <div className="rounded-xl border border-border bg-bg-elevated p-5">
      <p className="mb-1.5 text-[0.78rem] font-semibold text-faint">{label}</p>
      {pending ? <Skeleton className="h-10 w-32" /> : children}
    </div>
  );
}

/* ---------------------------------------------------------------- sessions / bests */

function RecentSessions({ data, pending }: { data: Dashboard; pending: boolean }) {
  return (
    <section className="mt-8">
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <h2 className="flex items-center gap-2 text-[1.47rem] leading-tight font-medium text-white">
          <svg viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
            <circle cx="12" cy="12" r="9" />
            <path d="M12 7v5l3 2" />
          </svg>
          Últimas 10 sessões
        </h2>
        <Link
          href="/sessions"
          className="rounded-lg border border-border px-4 py-2 text-sm font-medium transition-colors hover:border-border-strong hover:bg-surface"
        >
          Ver todas as sessões →
        </Link>
      </div>

      {pending ? (
        <Skeleton className="h-40 rounded-2xl" />
      ) : data.recentSessions.length > 0 ? (
        <SessionTable sessions={data.recentSessions} />
      ) : (
        <Card className="py-12">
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
        </Card>
      )}
    </section>
  );
}

function PersonalBests({ data }: { data: Dashboard }) {
  const { timeZone } = useUnits();
  return (
    <section className="mt-8">
      <h2 className="mb-4 text-xl leading-tight font-medium text-white">Recordes pessoais</h2>
      <Card>
        <ul className="divide-y divide-border">
          {data.personalBests.map((pb) => (
            <li key={pb.lapId} className="flex items-center justify-between gap-3 py-2.5">
              <div className="min-w-0">
                <Link href={`/sessions/${pb.sessionId}`} className="block truncate text-sm capitalize hover:text-accent">
                  {prettyName(pb.trackName)}
                </Link>
                <p className="truncate text-xs capitalize text-faint">
                  {prettyName(pb.carName)} · {date(pb.setAt, timeZone)}
                </p>
              </div>
              <span className="tabular font-mono text-sm text-accent">{lapTime(pb.lapTimeMs)}</span>
            </li>
          ))}
        </ul>
      </Card>
    </section>
  );
}

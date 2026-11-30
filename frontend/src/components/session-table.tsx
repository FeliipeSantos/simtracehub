"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { clock, displayName, isoDateTime, lapTimePadded, sessionTypeLabel, simulatorName, simulatorShortNames } from "@/lib/format";
import type { SessionSummary } from "@/types/api";
import { Badge, cx } from "./ui";
import { useUnits } from "./user-context";

const GAME_COLORS: Record<string, string> = {
  gt7: "#38bdf8",
  acc: "#f5a524",
  ac: "#f472b6",
  ams2: "#4cc38a",
  iracing: "#7aa2ff",
  r3e: "#e5c84d",
  "f1-25": "#ff6b6f",
};

function GameTag({ code }: { code: string }) {
  const color = GAME_COLORS[code] ?? "#a1a1a6";
  // The full name is right next to it.
  return (
    <span className="w-10 shrink-0 rounded-md py-1 text-center font-mono text-[11px] leading-[1.3] font-bold whitespace-nowrap" style={{ color, background: `${color}1f` }} aria-hidden>
      {(simulatorShortNames[code] ?? code.slice(0, 4).toUpperCase()).replace("F1 25 / 26", "F1").replace("iRacing", "iR")}
    </span>
  );
}

/** Session list: game, track, car, local date/time, duration with lap counts and best lap. Rows open the session. */
export function SessionTable({ sessions, bare, tags }: { sessions: SessionSummary[]; bare?: boolean; /** Dashboard look: game tag and highlighted best lap. */ tags?: boolean }) {
  const router = useRouter();
  const { timeZone } = useUnits();

  if (sessions.length === 0) return <p className="px-6 py-10 text-center text-sm text-muted">Nenhuma sessão encontrada.</p>;

  return (
    <div className={cx("overflow-x-auto", !tags && "lg:overflow-x-hidden", !bare && (tags ? "fx-panel rounded-2xl border border-border bg-surface shadow-[inset_0_1px_0_rgba(255,255,255,0.04)]" : "rounded-[20px] border border-border bg-surface"))}>
      <table className={cx("fx-table w-full text-left", tags ? "min-w-[900px]" : "min-w-[860px] lg:min-w-0")}>
        <thead>
          <tr>
            <th>Jogo</th>
            <th>Pista</th>
            <th>Carro</th>
            <th>Data e hora</th>
            <th>Duração</th>
            <th className="text-right">Melhor volta</th>
            {!tags && <th className="w-10" aria-label="Abrir" />}
          </tr>
        </thead>
        <tbody>
          {sessions.map((s) => (
            <tr
              key={s.id}
              onClick={() => router.push(`/sessions/${s.id}`)}
              className="group cursor-pointer transition-colors"
            >
              <td>
                <div className={cx(tags && "flex items-center gap-2.5")}>
                  {tags && <GameTag code={s.simulator.code} />}
                  <div>
                    <Link href={`/sessions/${s.id}`} onClick={(e) => e.stopPropagation()} className="font-semibold text-white">
                      {simulatorName(s.simulator)}
                    </Link>
                    <div className="mt-0.5 flex items-center gap-2 text-[0.805rem] text-muted">
                      {s.sessionType ? (sessionTypeLabel[s.sessionType] ?? s.sessionType) : tags ? "Sessão" : "sessão"}
                      {s.status === "active" && <Badge tone="accent">ao vivo</Badge>}
                    </div>
                  </div>
                </div>
              </td>
              <td className="font-medium text-white">{displayName(s.track)}</td>
              <td className={cx("text-white", !tags && "font-medium")}>{displayName(s.car)}</td>
              <td className="tabular font-mono text-[0.805rem] text-muted">{isoDateTime(s.startedAt, timeZone)}</td>
              <td>
                <p className="tabular font-mono text-[0.805rem] text-white">{clock(s.activeTimeMs)}</p>
                <p className="mt-0.5 text-[0.805rem] text-muted">
                  {s.lapCount} {s.lapCount === 1 ? "volta" : "voltas"} ({s.validLapCount} {s.validLapCount === 1 ? "limpa" : "limpas"})
                </p>
              </td>
              <td className="tabular text-right font-mono font-semibold text-[var(--best)]">
                {!tags ? (
                  lapTimePadded(s.bestLapMs)
                ) : s.bestLapMs === null ? (
                  <span className="text-faint">—</span>
                ) : (
                  <span className="inline-block rounded-md bg-[rgba(196,107,255,0.12)] px-2 py-1 leading-[1.3] font-bold">{lapTimePadded(s.bestLapMs)}</span>
                )}
              </td>
              {!tags && (
                <td className="!pr-2 text-muted transition-colors group-hover:text-text">
                  <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
                    <path d="m9 6 6 6-6 6" />
                  </svg>
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

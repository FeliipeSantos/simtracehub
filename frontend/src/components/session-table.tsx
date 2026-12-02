"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { clock, displayName, isoDateTime, lapTimePadded, sessionTypeLabel, simulatorName, simulatorShortNames } from "@/lib/format";
import type { SessionSummary } from "@/types/api";
import { Badge, cx, OpenMark } from "./ui";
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

/** A bar per lap, clean ones first; only the proportion when there are more than a few. */
function LapBars({ total, clean }: { total: number; clean: number }) {
  if (total <= 0) return null;
  if (total > 6) {
    return (
      <span className="inline-flex h-1.5 w-[70px] overflow-hidden rounded-[2px] bg-danger" aria-hidden>
        <span className="bg-brand" style={{ width: `${(clean / total) * 100}%` }} />
      </span>
    );
  }
  return (
    <span className="inline-flex gap-[3px]" aria-hidden>
      {Array.from({ length: total }, (_, i) => (
        <span key={i} className={cx("h-1.5 w-2.5 rounded-[2px]", i < clean ? "bg-brand" : "bg-[var(--lap-bad)]")} />
      ))}
    </span>
  );
}

export function GameTag({ code }: { code: string }) {
  const color = GAME_COLORS[code] ?? "#a1a1a6";
  // The full name is right next to it.
  return (
    <span className="w-10 shrink-0 rounded-md py-1 text-center font-mono text-[11px] leading-[1.3] font-bold whitespace-nowrap" style={{ color, background: `${color}1f` }} aria-hidden>
      {(simulatorShortNames[code] ?? code.slice(0, 4).toUpperCase()).replace("F1 25 / 26", "F1").replace("iRacing", "iR")}
    </span>
  );
}

/**
 * Session list: game, track, car, local date/time, duration with lap counts and best lap. Rows open the session.
 * `detailed` adds the clean and other laps as bars and the open button (sessions page).
 */
export function SessionTable({ sessions, detailed }: { sessions: SessionSummary[]; detailed?: boolean }) {
  const router = useRouter();
  const { timeZone } = useUnits();

  if (sessions.length === 0) return <p className="px-6 py-10 text-center text-sm text-muted">Nenhuma sessão encontrada.</p>;

  return (
    <div className="fx-card overflow-x-auto">
      <table className="fx-table w-full min-w-[900px] text-left whitespace-nowrap">
        <thead>
          <tr>
            <th>Jogo</th>
            <th>Pista</th>
            <th>Carro</th>
            <th>Data e hora</th>
            <th>Duração</th>
            <th className="text-right">Melhor volta</th>
            {detailed && <th className="w-10" aria-label="Abrir" />}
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
                <div className="flex items-center gap-2.5">
                  <GameTag code={s.simulator.code} />
                  <div>
                    <Link href={`/sessions/${s.id}`} onClick={(e) => e.stopPropagation()} className="font-semibold text-white">
                      {simulatorName(s.simulator)}
                    </Link>
                    <div className="mt-0.5 flex items-center gap-2 text-[0.805rem] text-muted">
                      {s.sessionType ? (sessionTypeLabel[s.sessionType] ?? s.sessionType) : "Sessão"}
                      {s.status === "active" && <Badge tone="accent">ao vivo</Badge>}
                    </div>
                  </div>
                </div>
              </td>
              <td className="max-w-[260px] min-w-[130px] font-semibold whitespace-normal text-text">{displayName(s.track)}</td>
              <td className="max-w-[280px] min-w-[140px] whitespace-normal text-text">{displayName(s.car)}</td>
              <td className="tabular font-mono text-[0.805rem] text-muted">{isoDateTime(s.startedAt, timeZone)}</td>
              <td>
                <p className="tabular font-mono text-[0.805rem] text-white">{clock(s.activeTimeMs)}</p>
                <p className="mt-0.5 flex items-center gap-2 text-xs text-faint">
                  {detailed && <LapBars total={s.lapCount} clean={s.validLapCount} />}
                  {s.lapCount} {s.lapCount === 1 ? "volta" : "voltas"} ({s.validLapCount} {s.validLapCount === 1 ? "limpa" : "limpas"})
                </p>
              </td>
              <td className="tabular text-right font-mono font-semibold text-[var(--best)]">
                {s.bestLapMs === null ? (
                  <span className="text-faint">—</span>
                ) : (
                  <span className="fx-best">{lapTimePadded(s.bestLapMs)}</span>
                )}
              </td>
              {detailed && (
                <td className="text-right">
                  <OpenMark />
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

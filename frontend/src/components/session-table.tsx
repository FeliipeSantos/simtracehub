"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { clock, displayName, isoDateTime, lapTimePadded, sessionTypeLabel, simulatorName } from "@/lib/format";
import type { SessionSummary } from "@/types/api";
import { Badge, cx } from "./ui";
import { useUnits } from "./user-context";

/** Session list: game, track, car, local date/time, duration with lap counts and best lap. Rows open the session. */
export function SessionTable({ sessions, bare }: { sessions: SessionSummary[]; bare?: boolean }) {
  const router = useRouter();
  const { timeZone } = useUnits();

  if (sessions.length === 0) return <p className="px-6 py-10 text-center text-sm text-muted">Nenhuma sessão encontrada.</p>;

  return (
    <div className={cx("overflow-x-auto lg:overflow-x-hidden", !bare && "rounded-[20px] border border-border bg-surface")}>
      <table className="fx-table w-full min-w-[860px] text-left lg:min-w-0">
        <thead>
          <tr>
            <th>Jogo</th>
            <th>Pista</th>
            <th>Carro</th>
            <th>Data e hora</th>
            <th>Duração</th>
            <th className="text-right">Melhor volta</th>
            <th className="w-10" aria-label="Abrir" />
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
                <Link href={`/sessions/${s.id}`} onClick={(e) => e.stopPropagation()} className="font-semibold text-white">
                  {simulatorName(s.simulator)}
                </Link>
                <div className="mt-0.5 flex items-center gap-2 text-[0.805rem] text-muted">
                  {s.sessionType ? (sessionTypeLabel[s.sessionType] ?? s.sessionType) : "sessão"}
                  {s.status === "active" && <Badge tone="accent">ao vivo</Badge>}
                </div>
              </td>
              <td className="font-medium text-white">{displayName(s.track)}</td>
              <td className="font-medium text-white">{displayName(s.car)}</td>
              <td className="tabular font-mono text-[0.805rem] text-muted">{isoDateTime(s.startedAt, timeZone)}</td>
              <td>
                <p className="tabular font-mono text-[0.805rem] text-white">{clock(s.activeTimeMs)}</p>
                <p className="mt-0.5 text-[0.805rem] text-muted">
                  {s.lapCount} {s.lapCount === 1 ? "volta" : "voltas"} ({s.validLapCount} {s.validLapCount === 1 ? "limpa" : "limpas"})
                </p>
              </td>
              <td className="tabular text-right font-mono font-semibold text-[var(--best)]">{lapTimePadded(s.bestLapMs)}</td>
              <td className="!pr-2 text-muted transition-colors group-hover:text-text">
                <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
                  <path d="m9 6 6 6-6 6" />
                </svg>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

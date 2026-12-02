"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { LapConditions } from "@/components/lap-conditions";
import { Breadcrumb, cx, ErrorState, Skeleton } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { displayName, isoDateTime, sectorNote, sectorTime } from "@/lib/format";
import type { LeaderboardLapRow, LeaderboardLaps } from "@/types/api";
import { BestTime, Chevron, Diff, DriverName, EmptyCard, LeaderboardHeader, parseMode, qs } from "../shared";

/**
 * Third level: a car on a track. Overall: one line per driver (their best clean lap). Personal: every clean lap of the
 * driver. Opening the driver's own lap shows it; another driver's lap opens the driver's own best with that lap added.
 */
export function LeaderboardCarView() {
  const params = useSearchParams();
  const { timeZone } = useUnits();
  const mode = parseMode(params.get("tab"));
  const game = params.get("game");
  const trackId = params.get("track");
  const carId = params.get("car");
  const data = useApi<LeaderboardLaps>(trackId && carId ? `leaderboards/tracks/${trackId}/cars/${carId}/laps?${qs({ mode })}` : null);
  // The driver's own best with this car, to compare with someone else's lap.
  const mine = useApi<LeaderboardLaps>(mode === "overall" && trackId && carId ? `leaderboards/tracks/${trackId}/cars/${carId}/laps` : null);

  if (!trackId || !carId) return <ErrorState error={new Error("Pista ou carro não informado.")} />;
  if (data.error) {
    return data.error.status === 404 ? <ErrorState error={new Error("Pista ou carro não encontrado.")} /> : <ErrorState error={data.error} onRetry={data.reload} />;
  }
  if (!data.data) return <Skeleton className="h-64 rounded-2xl" />;

  const d = data.data;
  const trackName = displayName(d.track);
  const carName = displayName(d.car);
  const gameCode = game ?? d.simulator.code;
  const myBest = mode === "personal" ? d.items[0] : mine.data?.items[0];
  const sectorCount = Math.max(0, ...d.items.map((r) => r.sectorTimesMs.length));
  const bestSectors = Array.from({ length: sectorCount }, (_, i) => {
    const v = d.items.map((r) => r.sectorTimesMs[i]).filter((x): x is number => x !== undefined && x > 0);
    return v.length ? Math.min(...v) : null;
  });

  /** The driver's own lap opens; someone else's lap opens the driver's own best with it added. */
  function hrefOf(r: LeaderboardLapRow): string | null {
    if (r.isMine) return `/sessions/${r.sessionId}/laps/${r.lapNumber}`;
    return myBest ? `/sessions/${myBest.sessionId}/laps/${myBest.lapNumber}?${qs({ add: r.lapId })}` : null;
  }

  return (
    <>
      <Breadcrumb
        href={`/leaderboards/track?${qs({ tab: mode, game: gameCode, track: trackId })}`}
        label="Carros"
        crumb={`${trackName} — ${carName}`}
      />
      <LeaderboardHeader
        tag={mode === "personal" ? "Voltas limpas pessoais" : "Classificação geral"}
        title={carName}
        subtitle={trackName}
        mode={mode}
        hrefFor={(m) => `/leaderboards/car?${qs({ tab: m, game: gameCode, track: trackId, car: carId })}`}
      />

      {d.items.length === 0 ? (
        <EmptyCard
          title={mode === "personal" ? "Nenhuma volta limpa gravada" : "Nenhuma volta limpa compartilhada"}
          text={
            mode === "personal"
              ? "Faça voltas limpas com este carro nesta pista com o agent do SimTraceHub conectado para registrar seus tempos."
              : "Ainda não há voltas limpas compartilhadas com este carro nesta pista."
          }
        />
      ) : (
        <div className="overflow-x-auto fx-card">
          <table className="fx-table w-full whitespace-nowrap text-left">
            <thead>
              <tr>
                <th>#</th>
                {mode === "overall" ? <th>Piloto</th> : <th>Volta #</th>}
                <th>{mode === "overall" ? "Melhor volta" : "Tempo de volta"}</th>
                {mode === "personal" && <th>Diferença</th>}
                {Array.from({ length: sectorCount }, (_, i) => (
                  <th key={i} title={sectorNote(gameCode) ?? undefined}>S{i + 1}</th>
                ))}
                <th>Ambiente</th>
                <th>{mode === "overall" ? "Data e hora" : "Data da sessão"}</th>
                {mode === "personal" && <th>Status</th>}
                <th className="w-10" aria-label="Abrir" />
              </tr>
            </thead>
            <tbody>
              {d.items.map((r) => {
                const href = hrefOf(r);
                const hint = r.isMine
                  ? "Abrir a volta"
                  : href
                    ? "Comparar com a sua melhor volta com este carro"
                    : "Faça uma volta limpa com este carro nesta pista para comparar";
                return (
                  <tr key={r.lapId} className={cx("group", href && "relative")} title={hint}>
                    <td className="tabular font-mono font-bold text-muted">
                      {href ? (
                        <Link href={href} aria-label={`${hint}: ${r.rank}º`} className="fx-row-link">
                          {r.rank}
                        </Link>
                      ) : (
                        r.rank
                      )}
                    </td>
                    {mode === "overall" ? (
                      <td className="max-w-[260px]">
                        <DriverName name={r.driver} mine={r.isMine} />
                      </td>
                    ) : (
                      <td className="tabular font-mono font-semibold text-text">#{r.lapNumber}</td>
                    )}
                    <td>
                      <BestTime ms={r.lapTimeMs} plain={!r.isOverallBest && !(mode === "personal" && r.rank === 1)} />
                    </td>
                    {mode === "personal" && (
                      <td>
                        <Diff ms={r.diffMs} pct={r.diffPct} />
                      </td>
                    )}
                    {Array.from({ length: sectorCount }, (_, i) => {
                      const v = r.sectorTimesMs[i];
                      return (
                        <td key={i}>
                          <span
                            className={cx("tabular font-mono text-[0.82rem]", v !== undefined && v === bestSectors[i] ? "font-semibold text-[color:var(--best)]" : "text-text")}
                          >
                            {v !== undefined ? sectorTime(v) : "—"}
                          </span>
                        </td>
                      );
                    })}
                    <td>
                      <LapConditions lap={r} />
                    </td>
                    <td>
                      <span className="tabular font-mono text-[0.805rem] text-muted">{isoDateTime(r.sessionStartedAt, timeZone)}</span>
                    </td>
                    {mode === "personal" && (
                      <td>
                        {r.isOverallBest ? (
                          <span className="fx-pill border border-border-strong text-muted">
                            Melhor geral
                          </span>
                        ) : (
                          <span className="text-muted">—</span>
                        )}
                      </td>
                    )}
                    <td>{href && <Chevron />}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}

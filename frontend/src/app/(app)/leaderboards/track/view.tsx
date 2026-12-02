"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { Breadcrumb, ErrorState, Skeleton } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { displayName, isoDateTime } from "@/lib/format";
import type { LeaderboardCars } from "@/types/api";
import { BestTime, Chevron, Diff, DriverName, EmptyCard, LeaderboardHeader, parseMode, qs, trackTime } from "../shared";

/** Second level: best lap per car on a track. */
export function LeaderboardTrackView() {
  const params = useSearchParams();
  const { timeZone } = useUnits();
  const mode = parseMode(params.get("tab"));
  const game = params.get("game");
  const trackId = params.get("track");
  const data = useApi<LeaderboardCars>(trackId ? `leaderboards/tracks/${trackId}/cars?${qs({ mode })}` : null);

  if (!trackId) return <ErrorState error={new Error("Pista não informada.")} />;
  if (data.error) {
    return data.error.status === 404 ? <ErrorState error={new Error("Pista não encontrada.")} /> : <ErrorState error={data.error} onRetry={data.reload} />;
  }
  if (!data.data) return <Skeleton className="h-64 rounded-2xl" />;

  const d = data.data;
  const trackName = displayName(d.track);
  const gameCode = game ?? d.simulator.code;

  return (
    <>
      <Breadcrumb href={`/leaderboards?${qs({ tab: mode, game: gameCode })}`} label="Pistas" crumb={trackName} />
      <LeaderboardHeader
        tag="Classificações da pista"
        title={trackName}
        subtitle="Melhores tempos de volta por carro nesta pista."
        mode={mode}
        hrefFor={(m) => `/leaderboards/track?${qs({ tab: m, game: gameCode, track: trackId })}`}
      />

      {d.items.length === 0 ? (
        <EmptyCard
          title={mode === "personal" ? "Nenhum recorde pessoal nesta pista" : "Nenhum recorde nesta pista"}
          text={
            mode === "personal"
              ? "Faça voltas limpas nesta pista com o agent do SimTraceHub conectado para registrar seus tempos."
              : "Ainda não há voltas limpas compartilhadas nesta pista."
          }
        />
      ) : (
        <div className="overflow-x-auto fx-card">
          <table className="fx-table w-full whitespace-nowrap text-left">
            <thead>
              <tr>
                <th>Carro</th>
                <th>{mode === "personal" ? "Recorde pessoal" : "Volta mais rápida"}</th>
                {mode === "personal" ? (
                  <>
                    <th>Diferença</th>
                    <th>Tempo de pista</th>
                    <th>Total de voltas</th>
                  </>
                ) : (
                  <th>Piloto mais rápido</th>
                )}
                <th>Data e hora</th>
                <th className="w-10" aria-label="Abrir" />
              </tr>
            </thead>
            <tbody>
              {d.items.map((r) => (
                <tr key={r.car.id} className="group relative">
                  <td className="max-w-[360px] truncate">
                    <Link
                      href={`/leaderboards/car?${qs({ tab: mode, game: gameCode, track: trackId, car: r.car.id })}`}
                      className="font-semibold text-text fx-row-link"
                    >
                      {displayName(r.car)}
                    </Link>
                  </td>
                  <td>
                    <BestTime ms={r.bestLapMs} />
                  </td>
                  {mode === "personal" ? (
                    <>
                      <td>
                        <Diff ms={r.diffMs} pct={r.diffPct} />
                      </td>
                      <td className="tabular font-mono text-text">{trackTime(r.trackTimeMs)}</td>
                      <td className="tabular font-mono text-text">{r.totalLaps}</td>
                    </>
                  ) : (
                    <td className="max-w-[240px]">
                      <DriverName name={r.driver} mine={r.isMine} />
                    </td>
                  )}
                  <td>
                    <span className="tabular font-mono text-[0.805rem] text-muted">{isoDateTime(r.setAt, timeZone)}</span>
                  </td>
                  <td>
                    <Chevron />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}

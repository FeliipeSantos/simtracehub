"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { ButtonLink, ErrorState, Skeleton } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { displayName, isoDateTime } from "@/lib/format";
import type { LeaderboardMode, LeaderboardTracks, Paged, SessionSummary } from "@/types/api";
import { BestTime, Chevron, Diff, DriverName, EmptyCard, GAMES, LeaderboardHeader, parseMode, qs, trackTime } from "./shared";

/** First level: best lap per track of a game, personal or overall. */
export function LeaderboardsView() {
  const params = useSearchParams();
  const router = useRouter();
  const { timeZone } = useUnits();
  const mode = parseMode(params.get("tab"));
  // Without a game in the URL, open the game of the most recent session (else the first tab).
  const recent = useApi<Paged<SessionSummary>>(params.get("game") ? null : "sessions?page=1&pageSize=1");
  const game = params.get("game") ?? (recent.data ? (recent.data.items[0]?.simulator.code ?? GAMES[0].code) : null);
  const [search, setSearch] = useState("");
  const data = useApi<LeaderboardTracks>(game ? `leaderboards/tracks?${qs({ simulator: game, mode })}` : null);

  const href = (m: LeaderboardMode, g = game) => `/leaderboards?${qs({ tab: m, game: g })}`;
  const q = search.trim().toLowerCase();
  const items = (data.data?.items ?? []).filter((r) => !q || displayName(r.track).toLowerCase().includes(q));

  return (
    <>
      <LeaderboardHeader
        tag="Referências e classificações"
        title="Classificações"
        subtitle="Melhores tempos de volta por jogo, pista e carro."
        mode={mode}
        hrefFor={(m) => href(m)}
      />

      <div className="mb-[22px] flex flex-wrap items-center justify-between gap-3">
        <div className="fx-seg" role="tablist" aria-label="Jogo">
          {GAMES.map((g) => (
            <Link key={g.code} href={href(mode, g.code)} role="tab" aria-selected={g.code === game} data-on={g.code === game} className="fx-tab">
              {g.label}
            </Link>
          ))}
        </div>
        <div className="relative w-[280px] max-w-full">
          <svg width="16" height="16" viewBox="0 0 16 16" className="absolute top-3.5 left-3 text-faint" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" aria-hidden>
            <circle cx="7" cy="7" r="4.5" />
            <path d="M10.5 10.5 14 14" />
          </svg>
          <input
            type="search"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Buscar pistas"
            aria-label="Buscar pistas"
            className="h-11 w-full rounded-[10px] border border-border-strong bg-[rgba(237,237,237,0.03)] pr-3 pl-9 text-sm text-text outline-none placeholder:text-faint focus:border-brand"
          />
        </div>
      </div>

      {data.error && <ErrorState error={data.error} onRetry={data.reload} />}
      {(!game || (data.loading && !data.data)) && <Skeleton className="h-64 rounded-2xl" />}

      {data.data && data.data.items.length === 0 && (
        <EmptyCard
          title={mode === "personal" ? "Nenhum recorde pessoal encontrado" : "Nenhum recorde encontrado"}
          text={
            mode === "personal"
              ? "Faça voltas limpas no seu simulador com o agent do SimTraceHub conectado para registrar seus tempos de referência pessoais."
              : "Ainda não há voltas limpas compartilhadas neste jogo."
          }
          action={
            <ButtonLink href="/sessions" variant="secondary">
              Ver sessões
            </ButtonLink>
          }
        />
      )}

      {data.data && data.data.items.length > 0 && (
        <>
          <div className="overflow-x-auto fx-card">
            <table className="fx-table w-full whitespace-nowrap text-left">
              <thead>
                <tr>
                  <th>Pista</th>
                  <th>{mode === "personal" ? "Recorde pessoal" : "Volta mais rápida"}</th>
                  {mode === "personal" && <th>Diferença</th>}
                  <th>Carro mais rápido</th>
                  {mode === "overall" && <th>Piloto mais rápido</th>}
                  <th>Data</th>
                  <th className="w-10" aria-label="Abrir" />
                </tr>
              </thead>
              <tbody>
                {items.map((r) => (
                  <tr
                    key={r.track.id}
                    className="group cursor-pointer"
                    onClick={() => router.push(`/leaderboards/track?${qs({ tab: mode, game, track: r.track.id })}`)}
                  >
                    <td className="max-w-[340px]">
                      <div className="truncate text-[15px] font-semibold text-text">{displayName(r.track)}</div>
                      {mode === "personal" && r.trackTimeMs !== null && (
                        <div className="mt-0.5 text-xs text-faint">
                          Tempo de pista <span className="tabular font-mono text-text">{trackTime(r.trackTimeMs)}</span>
                        </div>
                      )}
                    </td>
                    <td>
                      <BestTime ms={r.bestLapMs} title={mode === "personal" ? "Recorde pessoal" : "Melhor recorde geral"} />
                    </td>
                    {mode === "personal" && (
                      <td>
                        <Diff ms={r.diffMs} pct={r.diffPct} />
                      </td>
                    )}
                    <td className="max-w-[300px] truncate font-medium text-white">{displayName(r.car)}</td>
                    {mode === "overall" && (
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
            {items.length === 0 && <p className="px-6 py-8 text-center text-sm text-muted">Nenhuma pista encontrada para “{search}”.</p>}
          </div>
        </>
      )}
    </>
  );
}

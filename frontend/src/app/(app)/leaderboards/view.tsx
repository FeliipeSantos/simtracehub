"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { ButtonLink, cx, ErrorState, Skeleton } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { displayName, isoDateTime, lapTimePadded } from "@/lib/format";
import type { LeaderboardMode, LeaderboardTracks, Paged, SessionSummary } from "@/types/api";
import { Chevron, Diff, DriverName, EmptyCard, GAMES, LeaderboardHeader, parseMode, PERSONAL_GREEN, qs, trackTime } from "./shared";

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

      <div className="mb-6 flex flex-wrap gap-1 rounded-xl border border-border bg-[rgba(33,33,34,0.7)] p-1.5" role="tablist" aria-label="Jogo">
        {GAMES.map((g) => (
          <Link
            key={g.code}
            href={href(mode, g.code)}
            role="tab"
            aria-selected={g.code === game}
            className={cx(
              "inline-flex h-[41px] items-center rounded-lg border px-[18px] text-[0.9rem] transition-colors",
              g.code === game
                ? "border-[rgba(237,237,237,0.16)] bg-[rgba(237,237,237,0.06)] font-semibold text-white"
                : "border-transparent font-medium text-[#8c85aa] hover:text-text",
            )}
          >
            {g.label}
          </Link>
        ))}
      </div>

      {data.error && <ErrorState error={data.error} onRetry={data.reload} />}
      {(!game || (data.loading && !data.data)) && <Skeleton className="h-64 rounded-[20px]" />}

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
          <input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Buscar pistas"
            aria-label="Buscar pistas"
            className="mb-4 h-[31px] w-full max-w-[320px] rounded border border-border bg-surface-2 px-2 py-1 text-sm text-white outline-none placeholder:text-faint focus:border-border-strong"
          />
          <div className="overflow-x-auto rounded-[20px] border border-border bg-surface">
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
                      <div className="truncate text-base font-semibold text-white">{displayName(r.track)}</div>
                      {mode === "personal" && r.trackTimeMs !== null && (
                        <div className="mt-1 flex items-center text-[0.805rem] text-muted">
                          <svg viewBox="0 0 24 24" className="mr-1 h-[13px] w-[13px]" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden>
                            <circle cx="12" cy="12" r="10" />
                            <polyline points="12 6 12 12 16 14" />
                          </svg>
                          Tempo de pista:&nbsp;<strong className="tabular font-mono font-semibold text-white">{trackTime(r.trackTimeMs)}</strong>
                        </div>
                      )}
                    </td>
                    <td>
                      <span
                        className="tabular font-mono font-semibold"
                        style={{ color: mode === "personal" ? PERSONAL_GREEN : "var(--best)" }}
                        title={mode === "personal" ? "Recorde pessoal" : "Melhor recorde geral"}
                      >
                        {lapTimePadded(r.bestLapMs)}
                      </span>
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

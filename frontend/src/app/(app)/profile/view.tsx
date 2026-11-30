"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import type { ReactNode } from "react";
import { cx, ErrorState, Loading, Skeleton } from "@/components/ui";
import { useUser } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { displayName, simulatorName, simulatorNames } from "@/lib/format";
import type { FavoriteItem, ProfileStats, UserDto } from "@/types/api";
import { trackTime } from "../leaderboards/shared";
import { SettingsTab } from "./settings-tab";

export type ProfileTabId = "perfil" | "configuracoes";

/** Each tab is its own page, as on the reference (/profile, /settings). */
const TABS: { id: ProfileTabId; href: string; label: string; title: string; icon: ReactNode; iconColor?: string }[] = [
  {
    id: "perfil",
    href: "/profile",
    label: "Perfil",
    title: "Perfil do piloto",
    icon: (
      <>
        <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2" />
        <circle cx="12" cy="7" r="4" />
      </>
    ),
  },
  {
    id: "configuracoes",
    href: "/settings",
    label: "Configurações",
    title: "Configurações da conta",
    icon: (
      <>
        <circle cx="12" cy="12" r="3" />
        <path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 0 1 0 2.83 2 2 0 0 1-2.83 0l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 0 1-2 2 2 2 0 0 1-2-2v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 0 1-2.83 0 2 2 0 0 1 0-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 0 1-2-2 2 2 0 0 1 2-2h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 0 1 0-2.83 2 2 0 0 1 2.83 0l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 0 1 2-2 2 2 0 0 1 2 2v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 0 1 2.83 0 2 2 0 0 1 0 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 0 1 2 2 2 2 0 0 1-2 2h-.09a1.65 1.65 0 0 0-1.51 1z" />
      </>
    ),
  },
];

export function Icon({ children, size = 16, color, className }: { children: ReactNode; size?: number; color?: string; className?: string }) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden
      className={cx("shrink-0", className)}
      style={color ? { color } : undefined}
    >
      {children}
    </svg>
  );
}

/** "Selected" pill used by the tabs and the period switch (as on the reference). */
const ACTIVE_PILL = "border-[rgba(237,237,237,0.16)] bg-[linear-gradient(135deg,rgba(237,237,237,0.1),rgba(237,237,237,0.12))] text-white";

export function ProfileView({ tab }: { tab: ProfileTabId }) {
  const user = useUser();
  const current = TABS.find((t) => t.id === tab)!;

  if (user.loading && !user.data) return <Loading />;
  if (user.error) return <ErrorState error={user.error} onRetry={user.reload} />;
  if (!user.data) return null;

  return (
    <>
      <div className="mb-6 flex flex-col items-start justify-between gap-4 lg:flex-row lg:items-center">
        <div>
          <p className="fx-section-tag">Conta de usuário e configurações</p>
          <h1 className="text-[2rem] leading-[1.2] font-medium text-white">{current.title}</h1>
        </div>
        <nav className="inline-flex flex-wrap gap-1 rounded-xl border border-border bg-[rgba(24,24,25,0.85)] p-1" role="tablist" aria-label="Abas do perfil">
          {TABS.map((t) => (
            <Link
              key={t.id}
              href={t.href}
              role="tab"
              aria-selected={tab === t.id}
              className={cx(
                "inline-flex min-h-[45px] items-center gap-[.55rem] rounded-lg border px-5 py-[.55rem] text-[.9rem] leading-[1.6] font-semibold transition-colors",
                tab === t.id ? ACTIVE_PILL : "border-transparent text-faint hover:bg-[#ffffff0d] hover:text-white",
              )}
            >
              <Icon color={t.iconColor}>{t.icon}</Icon>
              <span>{t.label}</span>
            </Link>
          ))}
        </nav>
      </div>

      {tab === "perfil" && <ProfileTab user={user.data} />}
      {tab === "configuracoes" && <SettingsTab user={user.data} reload={user.reload} />}
    </>
  );
}

/* ───────────────────────────── Perfil ───────────────────────────── */

function memberSince(iso: string, timeZone: string) {
  const s = new Intl.DateTimeFormat("pt-BR", { month: "long", year: "numeric", timeZone }).format(new Date(iso));
  return s.charAt(0).toUpperCase() + s.slice(1);
}

const CATEGORY_COLORS = { game: "#ededed", track: "#4cc38a", car: "#a970ff" } as const;

function ProfileTab({ user }: { user: UserDto }) {
  const params = useSearchParams();
  const period = params.get("period") === "3m" ? "3m" : "all";
  // Totals always cover the whole history; the favourites follow the period switch.
  const all = useApi<ProfileStats>("users/me/profile-stats?period=all");
  const recent = useApi<ProfileStats>(period === "3m" ? "users/me/profile-stats?period=3m" : null);
  const favorites = period === "3m" ? recent : all;
  const s = all.data;

  return (
    <>
      <section className="relative mb-6 overflow-hidden rounded-2xl border border-border bg-[rgba(33,33,34,0.75)] p-6 shadow-[0_8px_32px_#00000059] before:absolute before:inset-x-0 before:top-0 before:h-[3px] before:bg-[#ededed]">
        <div className="grid items-center gap-6 xl:grid-cols-[minmax(0,405fr)_minmax(0,835fr)]">
          <div className="flex min-w-0 items-center gap-4">
            <div className="flex h-[72px] w-[72px] shrink-0 items-center justify-center rounded-full border-2 border-[#ededed] bg-[linear-gradient(135deg,rgba(237,237,237,0.1),rgba(237,237,237,0.14))] text-[1.85rem] font-semibold text-white">
              {user.displayName.trim().charAt(0).toUpperCase() || "?"}
            </div>
            <div className="min-w-0 flex-1">
              <h2 className="mb-1 truncate text-[1.65rem] leading-[1.2] font-medium tracking-[-0.02em] text-white">{user.displayName}</h2>
              <div className="mb-1 truncate font-mono text-[.92rem] text-faint">{user.email}</div>
              <div className="text-sm text-muted">
                Membro desde <span className="font-semibold text-white">{memberSince(user.createdAt, user.timeZone)}</span>
              </div>
            </div>
          </div>

          <div className="grid grid-cols-2 gap-4 sm:grid-cols-4">
            <Metric label="Tempo pilotado" value={s ? trackTime(s.driveTimeMs) : null} hint="Tempo total de pista" color="#ededed" />
            <Metric label="Voltas pilotadas" value={s ? String(s.laps) : null} hint="Voltas com telemetria" color="#4cc38a" />
            <Metric label="Taxa de voltas limpas" value={s ? `${s.cleanRate.toFixed(1)}%` : null} hint="Porcentagem de voltas válidas" color="#a1a1a6" />
            <Metric label="Total de sessões" value={s ? String(s.sessions) : null} hint="Sessões gravadas" color="#f5a524" />
          </div>
        </div>
        {all.error && (
          <div className="mt-4">
            <ErrorState error={all.error} onRetry={all.reload} />
          </div>
        )}
      </section>

      <div className="mb-4 flex flex-col items-start justify-between gap-4 sm:flex-row sm:items-center">
        <div>
          <span className="fx-section-tag block" style={{ marginBottom: 4 }}>Rankings favoritos de sim racing</span>
          <h2 className="text-[1.5rem] leading-[1.2] font-medium text-white">Top 10 jogos, pistas e carros</h2>
        </div>
        <div className="inline-flex gap-1 rounded-xl border border-border bg-[rgba(24,24,25,0.85)] p-1">
          <PeriodLink
            active={period === "all"}
            href="/profile"
            icon={
              <>
                <circle cx="12" cy="12" r="10" />
                <polyline points="12 6 12 12 16 14" />
              </>
            }
          >
            Geral (Todo o período)
          </PeriodLink>
          <PeriodLink
            active={period === "3m"}
            href="/profile?period=3m"
            icon={
              <>
                <rect x="3" y="4" width="18" height="18" rx="2" ry="2" />
                <line x1="16" y1="2" x2="16" y2="6" />
                <line x1="8" y1="2" x2="8" y2="6" />
                <line x1="3" y1="10" x2="21" y2="10" />
              </>
            }
          >
            Últimos 3 meses
          </PeriodLink>
        </div>
      </div>

      {favorites.error && <ErrorState error={favorites.error} onRetry={favorites.reload} />}
      <div className="grid gap-6 lg:grid-cols-3">
        <Category
          title="Jogos favoritos"
          kind="game"
          icon={<polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2" />}
          items={favorites.data?.favorites.games}
          empty={period === "3m" ? "Nenhum jogo pilotado nos últimos 3 meses." : "Nenhuma telemetria de jogo registrada ainda."}
        />
        <Category
          title="Pistas favoritas"
          kind="track"
          top10
          icon={
            <>
              <circle cx="12" cy="12" r="10" />
              <polygon points="16.24 7.76 14.12 14.12 7.76 16.24 9.88 9.88 16.24 7.76" />
            </>
          }
          items={favorites.data?.favorites.tracks}
          empty={period === "3m" ? "Nenhuma pista pilotada nos últimos 3 meses." : "Nenhuma telemetria de pista registrada ainda."}
        />
        <Category
          title="Carros favoritos"
          kind="car"
          top10
          icon={
            <>
              <path d="M12 2L2 7l10 5 10-5-10-5z" />
              <path d="M2 17l10 5 10-5" />
              <path d="M2 12l10 5 10-5" />
            </>
          }
          items={favorites.data?.favorites.cars}
          empty={period === "3m" ? "Nenhum carro pilotado nos últimos 3 meses." : "Nenhuma telemetria de carro registrada ainda."}
        />
      </div>
    </>
  );
}

function Metric({ label: title, value, hint, color }: { label: string; value: string | null; hint: string; color: string }) {
  return (
    <div className="h-full rounded-[14px] border border-border bg-[rgba(255,255,255,0.024)] p-4">
      <span className="mb-[.4rem] block text-[.78rem] leading-[1.6] font-semibold text-faint">{title}</span>
      {value === null ? (
        <Skeleton className="h-[25px] w-16" />
      ) : (
        <div className="tabular font-mono text-[1.4rem] leading-[1.1] font-semibold" style={{ color }}>
          {value}
        </div>
      )}
      <div className="mt-1 text-sm leading-[1.6] text-muted">{hint}</div>
    </div>
  );
}

function PeriodLink({ active, href, icon, children }: { active: boolean; href: string; icon: ReactNode; children: ReactNode }) {
  return (
    <Link
      href={href}
      scroll={false}
      aria-current={active ? "true" : undefined}
      className={cx(
        "inline-flex items-center gap-2 rounded-lg border px-5 py-2 text-[.85rem] leading-[1.6] font-semibold transition-colors",
        active ? ACTIVE_PILL : "border-transparent text-faint hover:bg-[#ffffff0d] hover:text-white",
      )}
    >
      <Icon size={15}>{icon}</Icon>
      {children}
    </Link>
  );
}

const RANK_STYLES = [
  "bg-[rgb(229,200,77)] text-[rgb(26,15,0)]",
  "bg-[linear-gradient(135deg,rgb(224,224,224),rgb(160,160,160))] text-[rgb(26,26,26)]",
  "bg-[rgb(205,127,50)] text-white",
];

function Category({
  title,
  icon,
  top10,
  items,
  kind,
  empty,
}: {
  title: string;
  icon: ReactNode;
  top10?: boolean;
  items: FavoriteItem[] | undefined;
  kind: "game" | "track" | "car";
  empty: string;
}) {
  const color = CATEGORY_COLORS[kind];
  const max = Math.max(1, ...(items ?? []).map((i) => i.driveTimeMs));
  return (
    <section className="flex h-full flex-col rounded-[14px] border border-border bg-[rgba(33,33,34,0.7)] p-5 transition-[border-color,box-shadow] hover:border-[#ededed29] hover:shadow-[0_6px_24px_#0000004d]">
      <div className="mb-5 flex items-center justify-between border-b border-[#ffffff0f] pb-3">
        <h3 className="flex items-center gap-[.6rem] text-[1.05rem] leading-[1.2] font-medium text-white">
          <Icon size={20} color={color}>
            {icon}
          </Icon>
          <span>{title}</span>
        </h3>
        {top10 && (
          <span className="rounded border border-[#ffffff1f] bg-[#ffffff12] px-[.45rem] py-[.15rem] text-[.7rem] font-semibold text-muted">Top 10</span>
        )}
      </div>

      {!items && (
        <div className="flex flex-col gap-[.85rem]">
          {[0, 1, 2].map((i) => (
            <Skeleton key={i} className="h-12 rounded-lg" />
          ))}
        </div>
      )}
      {items && items.length === 0 && (
        <div className="flex flex-1 flex-col items-center justify-center gap-3 px-4 py-10 text-center text-faint">
          <p className="text-sm">{empty}</p>
        </div>
      )}
      {items && items.length > 0 && (
        <ol className="flex flex-1 flex-col gap-[.85rem]">
          {items.map((item, i) => {
            const name =
              kind === "game" ? simulatorName({ code: item.code, name: item.name }) : displayName({ code: item.code, name: item.name });
            const meta = kind === "game" || !item.simulator ? null : (simulatorNames[item.simulator] ?? item.simulator);
            const laps = `(${item.laps} ${item.laps === 1 ? "volta" : "voltas"})`;
            const pct = (item.driveTimeMs / max) * 100;
            return (
              <li
                key={`${item.simulator}-${item.code}`}
                title={`${name} (${trackTime(item.driveTimeMs)} • ${item.laps} ${item.laps === 1 ? "volta" : "voltas"})`}
                className="flex min-w-0 flex-col gap-[.35rem] overflow-hidden rounded-lg bg-[rgba(255,255,255,0.02)] px-[.55rem] py-[.45rem] transition-colors hover:bg-[#ffffff0d]"
              >
                <div className="flex w-full min-w-0 items-center justify-between gap-2">
                  <div className="flex min-w-0 flex-1 items-center gap-2 overflow-hidden">
                    <span
                      className={cx(
                        "inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-md text-[.75rem] font-semibold",
                        RANK_STYLES[i] ?? "border border-[#ffffff1f] bg-[#ffffff12] text-muted",
                      )}
                    >
                      {i + 1}
                    </span>
                    <div className="flex min-w-0 flex-1 flex-col overflow-hidden">
                      <span className="block max-w-full truncate text-[.88rem] leading-[1.6] font-semibold text-white">{name}</span>
                      {meta && <span className="truncate text-[.72rem] leading-[1.6] text-faint">{meta}</span>}
                    </div>
                  </div>
                  <div className="ml-auto flex shrink-0 items-baseline gap-[.35rem] text-right font-mono whitespace-nowrap">
                    <span className="tabular text-[.85rem] font-semibold" style={{ color }}>
                      {trackTime(item.driveTimeMs)}
                    </span>
                    <span className="text-[.72rem] text-faint">{laps}</span>
                  </div>
                </div>
                <div className="h-[7px] w-full overflow-hidden rounded bg-[rgba(255,255,255,0.07)]" title={`${name}: ${trackTime(item.driveTimeMs)} (${pct.toFixed(0)}% do favorito)`}>
                  <div className="h-full rounded" style={{ width: `${Math.max(2, pct)}%`, background: color }} />
                </div>
              </li>
            );
          })}
        </ol>
      )}
    </section>
  );
}

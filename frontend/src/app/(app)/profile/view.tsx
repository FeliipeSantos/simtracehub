"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import type { ReactNode } from "react";
import { cx, ErrorState, Loading, PageHeader, Skeleton } from "@/components/ui";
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

export function ProfileView({ tab }: { tab: ProfileTabId }) {
  const user = useUser();
  const current = TABS.find((t) => t.id === tab)!;

  if (user.loading && !user.data) return <Loading />;
  if (user.error) return <ErrorState error={user.error} onRetry={user.reload} />;
  if (!user.data) return null;

  return (
    <>
      <PageHeader
        tag="Conta e configurações"
        title={current.title}
        action={
          <nav className="fx-seg" aria-label="Seção">
            {TABS.map((t) => (
              <Link key={t.id} href={t.href} aria-current={tab === t.id ? "page" : undefined} data-on={tab === t.id} className="fx-tab">
                <Icon>{t.icon}</Icon>
                {t.label}
              </Link>
            ))}
          </nav>
        }
      />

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

const CATEGORY_COLORS = { game: "#ededed", track: "var(--brand)", car: "#c46bff" } as const;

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
      <section className="fx-card mb-8 p-[22px]">
        <div className="flex flex-wrap items-center gap-6">
          <div className="flex min-w-0 flex-[1_1_320px] items-center gap-4">
            <div className="flex h-[72px] w-[72px] shrink-0 items-center justify-center rounded-full border-2 border-brand/50 bg-surface-2 text-[28px] font-bold text-text shadow-[0_0_0_4px_color-mix(in_srgb,_var(--brand)_8%,_transparent)]">
              {user.displayName.trim().charAt(0).toUpperCase() || "?"}
            </div>
            <div className="flex min-w-0 flex-1 flex-col gap-1">
              <h2 className="truncate text-2xl leading-[1.3] font-bold tracking-[-0.4px] text-text">{user.displayName}</h2>
              <div className="truncate font-mono text-[13px] text-muted">{user.email}</div>
              <div className="text-[13px] text-faint">
                Membro desde <span className="font-semibold text-text">{memberSince(user.createdAt, user.timeZone)}</span>
              </div>
            </div>
          </div>
          <div className="grid flex-[999_1_640px] grid-cols-[repeat(auto-fit,minmax(150px,1fr))] gap-2.5">
            <Metric label="Tempo pilotado" value={s ? trackTime(s.driveTimeMs) : null} hint="Tempo total de pista" />
            <Metric label="Voltas pilotadas" value={s ? String(s.laps) : null} hint="Voltas com telemetria" />
            <Metric label="Voltas limpas" value={s ? `${s.cleanRate.toFixed(1)}%` : null} bar={s?.cleanRate ?? 0} />
            <Metric label="Total de sessões" value={s ? String(s.sessions) : null} hint="Sessões gravadas" />
          </div>
        </div>
        {all.error && (
          <div className="mt-4">
            <ErrorState error={all.error} onRetry={all.reload} />
          </div>
        )}
      </section>

      <div className="mb-6 flex flex-wrap items-end justify-between gap-4">
        <div className="flex flex-col gap-1">
          <span className="text-[13px] text-faint">Rankings favoritos de sim racing</span>
          <h2 className="fx-h2 !text-[22px]">Top 10 jogos, pistas e carros</h2>
        </div>
        <nav className="fx-seg" aria-label="Período">
          <PeriodLink active={period === "all"} href="/profile">
            Geral (todo o período)
          </PeriodLink>
          <PeriodLink active={period === "3m"} href="/profile?period=3m">
            Últimos 3 meses
          </PeriodLink>
        </nav>
      </div>

      {favorites.error && <ErrorState error={favorites.error} onRetry={favorites.reload} />}
      <div className="grid grid-cols-[repeat(auto-fit,minmax(min(300px,100%),1fr))] gap-3">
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

function Metric({ label: title, value, hint, bar }: { label: string; value: string | null; hint?: string; /** 0..100 */ bar?: number }) {
  return (
    <div className="fx-inset flex flex-col gap-1.5 px-4 py-3.5">
      <span className="text-xs text-faint">{title}</span>
      {value === null ? <Skeleton className="h-8 w-16" /> : <span className={cx("tabular font-mono text-2xl leading-[1.3] font-bold", bar !== undefined ? "text-brand" : "text-text")}>{value}</span>}
      {bar !== undefined ? (
        <span className="mt-auto mb-1 block h-1 overflow-hidden rounded-[2px] bg-surface-2" aria-hidden>
          <span className="block h-full bg-brand" style={{ width: `${bar}%` }} />
        </span>
      ) : (
        <span className="text-xs text-muted">{hint}</span>
      )}
    </div>
  );
}

function PeriodLink({ active, href, children }: { active: boolean; href: string; children: ReactNode }) {
  return (
    <Link href={href} scroll={false} aria-current={active ? "true" : undefined} data-on={active} className="fx-tab">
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
  items,
  kind,
  empty,
}: {
  title: string;
  icon: ReactNode;
  items: FavoriteItem[] | undefined;
  kind: "game" | "track" | "car";
  empty: string;
}) {
  const color = CATEGORY_COLORS[kind];
  const max = Math.max(1, ...(items ?? []).map((i) => i.driveTimeMs));
  return (
    <section className="fx-card flex h-full flex-col gap-3.5 p-[18px]">
      <div className="flex items-center justify-between">
        <h3 className="flex items-center gap-2 text-base leading-[1.2] font-bold text-text">
          <Icon size={20} color={color}>
            {icon}
          </Icon>
          <span>{title}</span>
        </h3>
        <span className="font-mono text-[11px] text-faint">TOP 10</span>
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
        <ol className="flex flex-1 flex-col gap-2">
          {items.map((item, i) => {
            const name =
              kind === "game" ? simulatorName({ code: item.code, name: item.name }) : displayName({ code: item.code, name: item.name });
            const meta = kind === "game" || !item.simulator ? null : (simulatorNames[item.simulator] ?? item.simulator);
            const laps = `· ${item.laps} ${item.laps === 1 ? "volta" : "voltas"}`;
            const pct = (item.driveTimeMs / max) * 100;
            return (
              <li
                key={`${item.simulator}-${item.code}`}
                title={`${name} (${trackTime(item.driveTimeMs)} • ${item.laps} ${item.laps === 1 ? "volta" : "voltas"})`}
                className="fx-inset flex min-w-0 flex-col gap-2 overflow-hidden p-3"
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
                      <span className="block max-w-full truncate text-sm leading-[1.5] font-semibold text-text">{name}</span>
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
                <div className="h-1.5 w-full overflow-hidden rounded-[3px] bg-surface-2" title={`${name}: ${trackTime(item.driveTimeMs)} (${pct.toFixed(0)}% do favorito)`}>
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

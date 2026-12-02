"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { Suspense, useEffect, useState, useSyncExternalStore, type ReactNode } from "react";
import { api, authAction } from "@/lib/api";
import type { Device } from "@/types/api";
import { cx, Logo, LogoMark } from "./ui";

type NavItem = { href: string; label: string; short?: string; icon: ReactNode; also?: string[] };

const stroke = { fill: "none", stroke: "currentColor", strokeWidth: 1.6, strokeLinecap: "round", strokeLinejoin: "round" } as const;

const TELEMETRY: NavItem[] = [
  {
    href: "/dashboard",
    label: "Painel",
    icon: [2, 10].flatMap((y) => [2, 10].map((x) => <rect key={`${x}-${y}`} x={x} y={y} width="6" height="6" rx="1.5" {...stroke} />)),
  },
  { href: "/sessions", label: "Sessões", icon: <path d="M2 13 L6 7 L9 10 L12 5 L16 9" {...stroke} /> },
  {
    href: "/leaderboards",
    label: "Classificações",
    short: "Ranking",
    icon: <path d="M5 2.5h8v4a4 4 0 0 1-8 0z M5 4H2.5v1.5A2.5 2.5 0 0 0 5 8 M13 4h2.5v1.5A2.5 2.5 0 0 1 13 8 M9 10.5V13 M6 15.5h6" {...stroke} />,
  },
  {
    href: "/progress",
    label: "Evolução",
    icon: <path d="M2.5 15.5h13M4 12l3.5-3.5 2.5 2 4.5-5.5M11.5 5h3v3" {...stroke} />,
  },
];

const PROFILE: NavItem = {
  href: "/profile",
  label: "Perfil",
  also: ["/settings"],
  icon: (
    <>
      <circle cx="9" cy="6" r="3.2" {...stroke} />
      <path d="M3 16c.8-3 3.2-4.5 6-4.5s5.2 1.5 6 4.5" {...stroke} />
    </>
  ),
};

const DOWNLOAD: NavItem = {
  href: "/download-agent",
  label: "Baixar Agent",
  short: "Baixar",
  icon: <path d="M9 2.5v8.5M5.5 7.5 9 11l3.5-3.5M3 15h12" {...stroke} />,
};

function Icon({ children }: { children: ReactNode }) {
  return (
    <svg width="18" height="18" viewBox="0 0 18 18" className="shrink-0" aria-hidden>
      {children}
    </svg>
  );
}

const ONLINE_DOT = "h-[7px] w-[7px] rounded-full bg-success shadow-[0_0_8px_var(--success)]";

type LinkProps = { item: NavItem; compact: boolean; onNavigate: () => void; extra?: ReactNode };

/** Reads the current path (runtime data): must render inside <Suspense>. */
function ActiveMenuLink(props: LinkProps) {
  return <MenuLink {...props} pathname={usePathname()} />;
}

function MenuLink({ item, compact, pathname, onNavigate, extra }: LinkProps & { pathname: string }) {
  const active = [item.href, ...(item.also ?? [])].some((h) => pathname === h || pathname.startsWith(`${h}/`));
  return (
    <Link href={item.href} onClick={onNavigate} aria-current={active ? "page" : undefined} title={compact ? item.label : undefined} className="fx-menu-item">
      <Icon>{item.icon}</Icon>
      <span className={cx(!compact && "flex-1")}>{compact ? (item.short ?? item.label) : item.label}</span>
      {extra}
    </Link>
  );
}

function Item(props: LinkProps) {
  return (
    <Suspense fallback={<MenuLink {...props} pathname="" />}>
      <ActiveMenuLink {...props} />
    </Suspense>
  );
}

/** The menu width is a preference of this browser. */
const COMPACT_KEY = "simtracehub.menu-compact";
const listeners = new Set<() => void>();
const readCompact = () => {
  try {
    return localStorage.getItem(COMPACT_KEY) === "1";
  } catch {
    return false;
  }
};
function writeCompact(on: boolean) {
  try {
    localStorage.setItem(COMPACT_KEY, on ? "1" : "0");
  } catch {
    /* private window: the choice lasts until the page is closed */
  }
  listeners.forEach((l) => l());
}
const subscribe = (l: () => void) => {
  listeners.add(l);
  return () => listeners.delete(l);
};

const ONLINE_MS = 3 * 60_000;
const CHECK_MS = 60_000;

/** Whether some agent of the account talked to the platform in the last minutes (it does so even when idle). */
function useAgentOnline(): boolean {
  const [online, setOnline] = useState(false);
  useEffect(() => {
    let alive = true;
    const check = () =>
      api<Device[]>("devices")
        .then((list) => alive && setOnline(list.some((d) => d.status === "active" && !!d.lastSeenAt && Date.now() - Date.parse(d.lastSeenAt) < ONLINE_MS)))
        .catch(() => alive && setOnline(false));
    void check();
    const timer = window.setInterval(() => document.visibilityState === "visible" && void check(), CHECK_MS);
    return () => {
      alive = false;
      window.clearInterval(timer);
    };
  }, []);
  return online;
}

export function AppShell({ children, footer, version }: { children: ReactNode; footer?: ReactNode; /** Version of the agent offered for download. */ version?: ReactNode }) {
  const router = useRouter();
  const [open, setOpen] = useState(false);
  const [leaving, setLeaving] = useState(false);
  const compact = useSyncExternalStore(subscribe, readCompact, () => false);
  const online = useAgentOnline();

  async function logout() {
    setLeaving(true);
    try {
      await authAction("logout");
    } finally {
      router.replace("/login");
      router.refresh();
    }
  }

  const close = () => setOpen(false);
  const exitIcon = (
    <Icon>
      <path d="M7 3H4a1 1 0 0 0-1 1v10a1 1 0 0 0 1 1h3M11.5 12.5 15 9l-3.5-3.5M15 9H7" {...stroke} />
    </Icon>
  );

  const grouped = (drawer: boolean) => (
    <nav className="flex h-full flex-col" aria-label="Navegação principal">
      <div className="flex h-16 shrink-0 items-center justify-between border-b border-border pr-2 pl-[18px]">
        <Link href="/dashboard" onClick={close}>
          <Logo color="var(--brand)" className="[&>span:last-child]:text-[17px] [&>span:last-child]:font-bold" />
        </Link>
        {!drawer && (
          <button type="button" onClick={() => writeCompact(true)} className="rounded-lg p-2 text-faint transition-colors hover:bg-surface hover:text-text" aria-label="Recolher menu" title="Recolher menu">
            <Icon>
              <path d="M10.5 5 6.5 9l4 4M14 5v8" {...stroke} />
            </Icon>
          </button>
        )}
      </div>
      <div className="flex flex-1 flex-col gap-1 overflow-y-auto px-3 py-[18px]">
        <p className="px-3 pb-1.5 font-mono text-[10px] tracking-[2px] text-faint">TELEMETRIA</p>
        {TELEMETRY.map((i) => (
          <Item key={i.href} item={i} compact={false} onNavigate={close} />
        ))}
        <Item item={PROFILE} compact={false} onNavigate={close} />
        <Item item={DOWNLOAD} compact={false} onNavigate={close} extra={version} />
      </div>
      {online && (
        <p className="flex items-center gap-2 px-6 pb-3 text-xs text-faint" title="Um agente da sua conta falou com a plataforma nos últimos 3 minutos">
          <span className={ONLINE_DOT} aria-hidden /> Agent online
        </p>
      )}
      <div className="shrink-0 border-t border-border px-3 py-3.5">
        <button
          type="button"
          onClick={logout}
          disabled={leaving}
          className="flex min-h-11 w-full items-center justify-center gap-2 rounded-[10px] border border-border-strong bg-surface text-sm font-semibold text-text transition-colors hover:bg-surface-2 disabled:opacity-50"
        >
          {exitIcon}
          {leaving ? "Saindo…" : "Sair"}
        </button>
        {footer}
      </div>
    </nav>
  );

  const narrow = (
    <nav className="fx-menu-compact flex h-full flex-col items-center" aria-label="Navegação principal">
      <div className="flex h-16 w-full shrink-0 items-center justify-center border-b border-border">
        <Link href="/dashboard" aria-label="SimTraceHub">
          <LogoMark className="h-8 w-8" color="var(--brand)" />
        </Link>
      </div>
      <div className="flex flex-1 flex-col items-center gap-1.5 overflow-y-auto px-2 py-3.5">
        {[...TELEMETRY, PROFILE].map((i) => (
          <Item key={i.href} item={i} compact onNavigate={close} />
        ))}
        <div className="mt-auto flex flex-col gap-1.5 pt-1.5">
          <Item item={DOWNLOAD} compact onNavigate={close} extra={online && <span className={cx(ONLINE_DOT, "absolute top-2 right-3.5")} role="img" aria-label="Agent online" />} />
          <button type="button" onClick={() => writeCompact(false)} className="fx-menu-item" title="Expandir menu">
            <Icon>
              <path d="M7.5 5l4 4-4 4M4 5v8" {...stroke} />
            </Icon>
            Expandir
          </button>
        </div>
      </div>
      <div className="shrink-0 border-t border-border px-2.5 py-3">
        <button type="button" onClick={logout} disabled={leaving} className="fx-menu-item !border-border-strong !bg-surface !text-text disabled:opacity-50">
          {exitIcon}
          {leaving ? "Saindo…" : "Sair"}
        </button>
      </div>
    </nav>
  );

  const side = "bg-[radial-gradient(ellipse_120%_180px_at_0_0,color-mix(in_srgb,_var(--brand)_10%,_transparent),transparent)] bg-[#161617]";

  return (
    <div className={cx("min-h-screen lg:grid", compact ? "lg:grid-cols-[80px_minmax(0,1fr)]" : "lg:grid-cols-[264px_minmax(0,1fr)]")}>
      <aside className={cx("hidden border-r border-border lg:block", side)}>
        <div className="sticky top-0 h-screen overflow-x-hidden overflow-y-auto">{compact ? narrow : grouped(false)}</div>
      </aside>

      {open && (
        <div className="fixed inset-0 z-40 lg:hidden" role="dialog" aria-modal>
          <button className="absolute inset-0 bg-black/60" aria-label="Fechar menu" onClick={close} />
          <aside className={cx("absolute inset-y-0 left-0 w-72 border-r border-border", side)}>{grouped(true)}</aside>
        </div>
      )}

      <div className="app-bg min-w-0">
        {/* Mobile only: the sidebar (with user and logout) is behind this menu button */}
        <header className="sticky top-0 z-30 flex h-14 items-center gap-3 border-b border-border bg-bg/80 px-4 backdrop-blur lg:hidden">
          <button className="rounded-lg p-2 text-muted hover:bg-surface" aria-label="Abrir menu" onClick={() => setOpen(true)}>
            <Icon>
              <path d="M2.5 4.5h13M2.5 9h13M2.5 13.5h13" {...stroke} />
            </Icon>
          </button>
          <Link href="/dashboard">
            <Logo color="var(--brand)" />
          </Link>
        </header>
        <main className="w-full px-4 pt-8 pb-16 sm:px-6">{children}</main>
      </div>
    </div>
  );
}

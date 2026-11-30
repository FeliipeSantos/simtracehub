"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { Suspense, useState, type ReactNode } from "react";
import { authAction } from "@/lib/api";
import { cx, Logo } from "./ui";

type NavItem = { href: string; label: string; icon: string; also?: string[] };

const NAV: NavItem[] = [
  { href: "/dashboard", label: "Painel", icon: "M3 3h7v9H3zM14 3h7v5h-7zM14 12h7v9h-7zM3 16h7v5H3z" },
  { href: "/sessions", label: "Sessões", icon: "M4 6h16M4 12h16M4 18h10" },
  { href: "/leaderboards", label: "Classificações", icon: "M8 21h8M12 17v4M7 4h10v5a5 5 0 0 1-10 0zM7 6H4v1a3 3 0 0 0 3 3M17 6h3v1a3 3 0 0 1-3 3" },
  { href: "/profile", label: "Perfil", also: ["/settings"], icon: "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4 21a8 8 0 0 1 16 0" },
  { href: "/download-agent", label: "Baixar", icon: "M12 3v12m0 0-4-4m4 4 4-4M4 17v3h16v-3" },
];

function NavIcon({ d }: { d: string }) {
  return (
    <svg viewBox="0 0 24 24" className="h-[18px] w-[18px] shrink-0" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <path d={d} />
    </svg>
  );
}

/** Reads the current path (runtime data) — must render inside <Suspense>; see ActiveNavLinks. */
function ActiveNavLinks(props: { items: typeof NAV; onNavigate: () => void }) {
  return <NavLinks {...props} pathname={usePathname()} />;
}

function SuspendedNavLinks(props: { items: typeof NAV; onNavigate: () => void }) {
  return (
    <Suspense fallback={<NavLinks {...props} pathname="" />}>
      <ActiveNavLinks {...props} />
    </Suspense>
  );
}

function NavLinks({ items, pathname, onNavigate }: { items: typeof NAV; pathname: string; onNavigate: () => void }) {
  return (
    <ul className="space-y-[5px]">
      {items.map((item) => {
        const active = [item.href, ...(item.also ?? [])].some((h) => pathname === h || pathname.startsWith(`${h}/`));
        return (
          <li key={item.href}>
            <Link
              href={item.href}
              onClick={onNavigate}
              aria-current={active ? "page" : undefined}
              className={cx(
                "flex min-h-12 items-center gap-3 rounded-[10px] border px-[13.6px] py-[11.2px] text-[0.92rem] transition-colors",
                active
                  ? "border-[rgba(237,237,237,0.14)] font-semibold text-white"
                  : "border-transparent font-medium text-faint hover:bg-[rgba(237,237,237,0.04)] hover:text-text",
              )}
            >
              <NavIcon d={item.icon} />
              {item.label}
            </Link>
          </li>
        );
      })}
    </ul>
  );
}

export function AppShell({ children, footer }: { children: ReactNode; footer?: ReactNode }) {
  const router = useRouter();
  const [open, setOpen] = useState(false);
  const [leaving, setLeaving] = useState(false);

  async function logout() {
    setLeaving(true);
    try {
      await authAction("logout");
    } finally {
      router.replace("/login");
      router.refresh();
    }
  }

  const sidebar = (
    <nav className="flex h-full flex-col" aria-label="Navegação principal">
      <div className="flex h-16 shrink-0 items-center border-b border-border px-5">
        <Link href="/dashboard" onClick={() => setOpen(false)}>
          <Logo />
        </Link>
      </div>
      <div className="flex-1 space-y-6 overflow-y-auto px-[13.6px] py-5">
        <div>
          <p className="px-2 pb-2 text-[0.7rem] font-semibold text-faint">Telemetria</p>
          <SuspendedNavLinks items={NAV} onNavigate={() => setOpen(false)} />
        </div>
      </div>

      {/* Logout, pinned to the bottom of the sidebar */}
      <div className="shrink-0 border-t border-border px-[13.6px] py-4">
        <button
          type="button"
          onClick={logout}
          disabled={leaving}
          className="flex min-h-11 w-full items-center justify-center gap-2 rounded-[10px] border border-border-strong bg-[rgba(237,237,237,0.03)] px-5 text-base font-medium text-text transition-colors hover:bg-[rgba(237,237,237,0.07)] disabled:opacity-50"
        >
          <NavIcon d="M15 4h3a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-3M10 17l5-5-5-5M15 12H4" />
          {leaving ? "Saindo…" : "Sair"}
        </button>
        {footer}
      </div>
    </nav>
  );

  return (
    <div className="min-h-screen lg:grid lg:grid-cols-[240px_1fr]">
      <aside className="hidden border-r border-border bg-[rgba(24,24,25,0.94)] lg:block">
        <div className="sticky top-0 h-screen overflow-y-auto">{sidebar}</div>
      </aside>

      {open && (
        <div className="fixed inset-0 z-40 lg:hidden" role="dialog" aria-modal>
          <button className="absolute inset-0 bg-black/60" aria-label="Fechar menu" onClick={() => setOpen(false)} />
          <aside className="absolute inset-y-0 left-0 w-72 border-r border-border bg-bg-elevated">{sidebar}</aside>
        </div>
      )}

      <div className="min-w-0">
        {/* Mobile only: the sidebar (with user and logout) is behind this menu button */}
        <header className="sticky top-0 z-30 flex h-14 items-center gap-3 border-b border-border bg-bg/80 px-4 backdrop-blur lg:hidden">
          <button className="rounded-lg p-2 text-muted hover:bg-surface" aria-label="Abrir menu" onClick={() => setOpen(true)}>
            <NavIcon d="M4 7h16M4 12h16M4 17h16" />
          </button>
          <Link href="/dashboard">
            <Logo />
          </Link>
        </header>
        <main className="w-full px-4 pt-6 pb-16 sm:px-6">{children}</main>
      </div>
    </div>
  );
}

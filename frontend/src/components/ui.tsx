"use client";

import Link from "next/link";
import type { ComponentProps, ReactNode } from "react";
import type { ApiError } from "@/lib/api";

export function cx(...parts: (string | false | null | undefined)[]) {
  return parts.filter(Boolean).join(" ");
}

type ButtonProps = ComponentProps<"button"> & { variant?: "primary" | "secondary" | "outline" | "ghost" | "danger"; loading?: boolean };

// Buttons: 44 px tall, 10 px radius, 500 weight (primary is white with dark text).
const buttonStyles = {
  primary: "bg-accent text-[#161617] hover:bg-accent-strong shadow-[inset_0_1px_0_rgba(255,255,255,0.4)]",
  secondary: "bg-[rgba(237,237,237,0.03)] text-text border border-border-strong hover:bg-[rgba(237,237,237,0.07)]",
  outline: "border border-border-strong text-text hover:bg-surface-2",
  ghost: "text-muted hover:text-text hover:bg-surface-2",
  danger: "bg-[rgba(237,237,237,0.04)] text-danger border border-border-strong hover:border-danger/60",
};

const buttonBase =
  "inline-flex min-h-11 items-center justify-center gap-2 rounded-[10px] px-[18px] text-sm font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-50";

export function Button({ variant = "primary", loading, className, children, disabled, ...rest }: ButtonProps) {
  return (
    <button
      {...rest}
      disabled={disabled || loading}
      className={cx(buttonBase, buttonStyles[variant], className)}
    >
      {loading && <Spinner className="h-4 w-4" />}
      {children}
    </button>
  );
}

export function ButtonLink({ href, variant = "primary", className, children }: { href: string; variant?: keyof typeof buttonStyles; className?: string; children: ReactNode }) {
  return (
    <Link
      href={href}
      className={cx(buttonBase, buttonStyles[variant], className)}
    >
      {children}
    </Link>
  );
}

export function Card({ className, children, ...rest }: ComponentProps<"section">) {
  return (
    <section {...rest} className={cx("fx-card p-5 sm:p-6", className)}>
      {children}
    </section>
  );
}

export function CardHeader({ title, subtitle, action }: { title: ReactNode; subtitle?: ReactNode; action?: ReactNode }) {
  return (
    <div className="mb-5 flex items-start justify-between gap-4">
      <div>
        {subtitle && <p className="mb-1 text-[13px] text-faint">{subtitle}</p>}
        <h2 className="fx-h2">{title}</h2>
      </div>
      {action}
    </div>
  );
}

export function Stat({ label, value, hint, accent }: { label: string; value: ReactNode; hint?: ReactNode; accent?: boolean }) {
  return (
    <div className="fx-inset px-4 py-3.5">
      <p className="mb-1.5 text-xs text-faint">{label}</p>
      <p className={cx("tabular font-mono text-2xl leading-[1.2] font-bold", accent ? "text-brand" : "text-text")}>{value}</p>
      {hint && <p className="mt-1 text-sm text-muted">{hint}</p>}
    </div>
  );
}

/** Page title block: optional small tag, title and description, with the actions on the right. */
export function PageHeader({ title, description, action, tag }: { title: string; description?: ReactNode; action?: ReactNode; tag?: string }) {
  return (
    <div className="mb-6 flex flex-wrap items-end justify-between gap-4">
      <div className="min-w-0">
        {tag && <p className="fx-section-tag">{tag}</p>}
        <h1 className="fx-title">{title}</h1>
        {description && <p className="mt-1 text-[15px] text-muted">{description}</p>}
      </div>
      {action}
    </div>
  );
}

export function Spinner({ className }: { className?: string }) {
  return (
    <svg className={cx("animate-spin", className ?? "h-5 w-5")} viewBox="0 0 24 24" fill="none" aria-hidden>
      <circle cx="12" cy="12" r="10" stroke="currentColor" strokeOpacity="0.25" strokeWidth="3" />
      <path d="M22 12a10 10 0 0 0-10-10" stroke="currentColor" strokeWidth="3" strokeLinecap="round" />
    </svg>
  );
}

export function Loading({ label = "Carregando…" }: { label?: string }) {
  return (
    <div className="flex items-center gap-3 py-10 text-sm text-muted" role="status">
      <Spinner /> {label}
    </div>
  );
}

export function Skeleton({ className }: { className?: string }) {
  return <div className={cx("animate-pulse rounded-lg bg-surface-2", className)} />;
}

export function ErrorState({ error, onRetry }: { error: ApiError | Error; onRetry?: () => void }) {
  const correlation = "problem" in error ? (error as ApiError).problem.correlationId : undefined;
  return (
    <div className="rounded-xl border border-danger/30 bg-danger/5 p-4 text-sm" role="alert">
      <p className="font-medium text-danger">Não foi possível carregar.</p>
      <p className="mt-1 text-muted">{error.message}</p>
      {correlation && <p className="mt-1 font-mono text-xs text-faint">ID: {correlation}</p>}
      {onRetry && (
        <Button variant="secondary" className="mt-3" onClick={onRetry}>
          Tentar novamente
        </Button>
      )}
    </div>
  );
}

export function EmptyState({ title, description, action }: { title: string; description?: ReactNode; action?: ReactNode }) {
  return (
    <div className="flex flex-col items-center rounded-2xl border border-dashed border-border-strong px-6 py-14 text-center">
      <p className="font-semibold text-text">{title}</p>
      {description && <div className="mt-2 max-w-md text-sm text-muted">{description}</div>}
      {action && <div className="mt-4">{action}</div>}
    </div>
  );
}

export function Badge({ children, tone = "neutral" }: { children: ReactNode; tone?: "neutral" | "accent" | "danger" | "warning" | "success" }) {
  const tones = {
    neutral: "border-border-strong text-muted",
    accent: "border-accent/40 text-accent bg-accent-soft",
    danger: "border-danger/40 text-danger bg-danger/10",
    warning: "border-warning/40 text-warning bg-warning/10",
    success: "border-success/40 text-success bg-success/10",
  };
  return <span className={cx("inline-flex items-center rounded-md border px-2 py-0.5 text-xs leading-none", tones[tone])}>{children}</span>;
}

export function Field({
  label,
  error,
  hint,
  ...input
}: ComponentProps<"input"> & { label: string; error?: string; hint?: string }) {
  return (
    <label className="block">
      <span className="mb-1.5 block text-sm text-muted">{label}</span>
      <input
        {...input}
        aria-invalid={!!error}
        className={cx(
          "min-h-11 w-full rounded-[10px] border bg-[rgba(237,237,237,0.03)] px-3.5 py-2.5 text-base text-text placeholder:text-faint outline-none transition-colors",
          error ? "border-danger" : "border-border-strong focus:border-accent",
        )}
      />
      {error ? <span className="mt-1 block text-xs text-danger">{error}</span> : hint ? <span className="mt-1 block text-xs text-faint">{hint}</span> : null}
    </label>
  );
}

export function Select({ label, error, children, ...rest }: ComponentProps<"select"> & { label: string; error?: string }) {
  return (
    <label className="block">
      <span className="mb-1.5 block text-sm text-muted">{label}</span>
      <select
        {...rest}
        aria-invalid={!!error}
        className={cx(
          // Opaque background: the list the browser opens takes its colour from it.
          "min-h-11 w-full rounded-[10px] border bg-surface-2 px-3.5 py-2.5 text-base text-text outline-none",
          error ? "border-danger" : "border-border-strong focus:border-accent",
        )}
      >
        {children}
      </select>
      {error && <span className="mt-1 block text-xs text-danger">{error}</span>}
    </label>
  );
}

export function Pagination({ page, totalPages, onPage }: { page: number; totalPages: number; onPage: (p: number) => void }) {
  if (totalPages <= 1) return null;
  return (
    <div className="mt-4 flex items-center justify-end gap-2 text-sm">
      <Button variant="ghost" disabled={page <= 1} onClick={() => onPage(page - 1)}>
        Anterior
      </Button>
      <span className="tabular text-muted">
        {page} / {totalPages}
      </span>
      <Button variant="ghost" disabled={page >= totalPages} onClick={() => onPage(page + 1)}>
        Próxima
      </Button>
    </div>
  );
}

/** Link back to the previous level, with where the page is. */
export function Breadcrumb({ href, label, crumb, children }: { href: string; label: string; crumb?: ReactNode; children?: ReactNode }) {
  return (
    <nav className="mb-4 flex flex-wrap items-center gap-2 text-[13px] leading-[1.6]" aria-label="Trilha">
      <Link href={href} className="inline-flex min-h-9 items-center text-muted transition-colors hover:text-text">
        ← {label}
      </Link>
      {crumb && (
        <>
          <span className="text-faint" aria-hidden>
            /
          </span>
          <span className="text-text">{crumb}</span>
        </>
      )}
      {children}
    </nav>
  );
}

/** Square button with an arrow at the end of a row that opens something. */
export function OpenMark() {
  return (
    <span
      className="inline-flex h-8 w-8 items-center justify-center rounded-lg border border-border-strong text-text transition-colors group-hover:border-[rgba(237,237,237,0.3)] group-hover:bg-surface-2"
      aria-hidden
    >
      ›
    </span>
  );
}

export { LOGO_MARK_PATHS } from "@/lib/logo";
import { LOGO_MARK_PATHS } from "@/lib/logo";

/** Grey used by the logo mark and the "Hub" of the wordmark. */
export const LOGO_GREY = "#a1a1a6";

export function LogoMark({ className = "h-7 w-7", color = LOGO_GREY }: { className?: string; color?: string }) {
  return (
    <svg viewBox="155 160 920 920" className={className} aria-hidden>
      <rect x="160" y="165" width="910" height="910" rx="150" fill="var(--surface-2)" stroke="var(--border-strong)" strokeWidth="10" />
      {LOGO_MARK_PATHS.map((d) => (
        <path key={d} d={d} fill="none" stroke={color} strokeWidth="62" strokeLinecap="round" strokeLinejoin="round" />
      ))}
    </svg>
  );
}

export function Logo({ className, color }: { className?: string; color?: string }) {
  return (
    <span className={cx("inline-flex items-center gap-2 font-semibold tracking-tight", className)}>
      <LogoMark color={color} />
      <span className="text-xl font-semibold">
        SimTrace<span style={{ color: LOGO_GREY }}>Hub</span>
      </span>
    </span>
  );
}

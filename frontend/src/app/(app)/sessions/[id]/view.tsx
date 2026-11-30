"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useEffect, useMemo, useRef, useState, type MouseEvent, type ReactNode } from "react";
import { LapConditions } from "@/components/lap-conditions";
import { cx, ErrorState, Loading } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { api, useApi } from "@/lib/api";
import { clock, displayName, isoDateTime, lapKindLabel, lapTimePadded, sectorNote, sectorTime, sessionTypeLabel, simulatorName } from "@/lib/format";
import { exportLap, type LapExportFormat } from "@/lib/lap-export";
import type { Lap, SessionAnalytics, SessionDetail, SessionSummary } from "@/types/api";

export function SessionDetailView() {
  const { id } = useParams<{ id: string }>();
  const router = useRouter();
  const { timeZone } = useUnits();
  const detail = useApi<SessionDetail>(`sessions/${id}`);
  const analytics = useApi<SessionAnalytics>(`analytics/sessions/${id}`);

  const laps = useMemo(() => detail.data?.laps ?? [], [detail.data]);
  // Laps with a time are the ones shown in the table (an unfinished last lap only has telemetry).
  // Most recent first.
  const timedLaps = useMemo(
    () => laps.filter((l) => l.lapTimeMs != null && l.lapTimeMs > 0).sort((a, b) => b.lapNumber - a.lapNumber),
    [laps],
  );
  const validLaps = timedLaps.filter((l) => l.isValid);
  const bestMs = validLaps.length ? Math.min(...validLaps.map((l) => l.lapTimeMs!)) : null;

  if (detail.loading && !detail.data) return <Loading />;
  if (detail.error) {
    return detail.error.status === 404 ? (
      <ErrorState error={new Error("Sessão não encontrada ou sem permissão de acesso.")} />
    ) : (
      <ErrorState error={detail.error} onRetry={detail.reload} />
    );
  }
  if (!detail.data) return null;

  const s = detail.data.session;
  const a = analytics.data;
  const sectorCount = Math.max(0, ...timedLaps.map((l) => l.sectorTimesMs.length));
  const bestSectors = Array.from({ length: sectorCount }, (_, i) => {
    const values = validLaps.map((l) => l.sectorTimesMs[i]).filter((v): v is number => v !== undefined && v > 0);
    return values.length ? Math.min(...values) : null;
  });
  const isRecordSession = a?.personalBestLapId != null && laps.some((l) => l.id === a.personalBestLapId);
  const cleanRatio = timedLaps.length ? validLaps.length / timedLaps.length : 0;

  function showTelemetry(lapNumber: number) {
    router.push(`/sessions/${s.id}/laps/${lapNumber}`);
  }

  const leaderboardHref = `/leaderboards/car?tab=personal&game=${encodeURIComponent(s.simulator.code)}&track=${s.track.id}&car=${s.car.id}`;

  return (
    <>
      <div className="mb-4 flex flex-wrap items-center gap-3 text-sm leading-[1.6]">
        <Link
          href="/sessions"
          className="inline-flex min-h-11 items-center rounded-[10px] border border-border-strong bg-[rgba(237,237,237,0.03)] px-[13.6px] text-[0.85rem] font-medium text-text transition-colors hover:bg-[rgba(237,237,237,0.07)]"
        >
          ← Voltar para sessões
        </Link>
        <span className="text-muted">/</span>
        <span className="text-muted">Detalhes da sessão</span>
      </div>

      <div className="mb-6 flex flex-wrap items-center justify-between gap-4">
        <div>
          <div className="flex flex-wrap gap-2">
            <Tag>{simulatorName(s.simulator)}</Tag>
            <Tag>{s.sessionType ? (sessionTypeLabel[s.sessionType] ?? s.sessionType) : "sessão"}</Tag>
            {s.status === "active" && <Tag tone="accent">ao vivo</Tag>}
            {isRecordSession && <Tag title="Esta sessão tem seu melhor tempo nesta pista com este carro">Melhor recorde geral</Tag>}
          </div>
          <h1 className="mt-1 mb-1 text-[2rem] leading-[1.2] font-medium text-white">{displayName(s.track)}</h1>
          <p className="flex flex-wrap items-center gap-x-4 gap-y-1 text-sm leading-[1.6]">
            <span className="font-medium text-white">{displayName(s.car)}</span>
            <span className="text-muted">•</span>
            <span className="text-muted">{simulatorName(s.simulator)}</span>
            <span className="text-muted">•</span>
            <span className="tabular font-mono text-muted">{isoDateTime(s.startedAt, timeZone)}</span>
          </p>
        </div>
        <div className="flex flex-wrap gap-3">
        {timedLaps.length > 1 && (
          <Link
            href={`/sessions/${s.id}/corners`}
            className="inline-flex min-h-11 items-center rounded-[10px] bg-text px-5 text-base font-medium text-[#111] transition-colors hover:bg-white"
          >
            Análise por curva
          </Link>
        )}
        <Link
          href={leaderboardHref}
          className="inline-flex min-h-11 items-center rounded-[10px] border border-border-strong bg-[rgba(237,237,237,0.03)] px-5 text-base font-medium text-text transition-colors hover:bg-[rgba(237,237,237,0.07)]"
        >
          Classificações
        </Link>
        </div>
      </div>

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <InfoCard title="Duração da sessão" icon={<ClockIcon />} hint="Tempo total ativo na pista">
          <span className="text-white">{clock(s.activeTimeMs)}</span>
        </InfoCard>
        <InfoCard title="Voltas limpas" icon={<CheckIcon />} iconClass="text-faint">
          <span className="text-success">{validLaps.length}</span>
          <span className="ml-2 font-sans text-sm font-normal text-muted">
            / {timedLaps.length} ({(cleanRatio * 100).toFixed(1)}%)
          </span>
          <div className="mt-2 h-2 w-full overflow-hidden rounded bg-white/[0.08]" aria-hidden>
            <div className="h-full rounded bg-text" style={{ width: `${cleanRatio * 100}%` }} />
          </div>
        </InfoCard>
        <InfoCard title="Melhor volta limpa" icon={<AwardIcon />} hint="Volta limpa concluída mais rápida">
          <span className="text-[var(--best)]">{lapTimePadded(bestMs)}</span>
        </InfoCard>
        <InfoCard title="Volta ideal" icon={<StarIcon />} iconClass="text-muted" hint="Soma dos melhores setores limpos">
          <span className="text-muted">{lapTimePadded(a?.optimalLapMs)}</span>
        </InfoCard>
      </div>

      {a && <PaceCards analytics={a} />}

      <section className="mt-6 rounded-[20px] border border-border bg-surface p-5 xl:p-7">
        <div className="mb-[18px] flex flex-wrap items-center justify-between gap-4">
          <div>
            <h2 className="text-xl leading-tight font-medium text-white">Voltas e setores da sessão</h2>
            <p className="mt-1 text-sm leading-[1.3] text-muted">
              Voltas não limpas destacadas em vermelho • Melhores setores limpos destacados em roxo
            </p>
            {sectorCount > 0 && sectorNote(s.simulator.code) && (
              <p className="mt-1 text-sm leading-[1.3] text-muted">{sectorNote(s.simulator.code)}</p>
            )}
          </div>
          <div className="flex items-center gap-3">
            <span className="inline-flex items-center rounded-md border border-border-strong px-2 py-0.5 text-xs leading-3 text-muted">
              {timedLaps.length} {timedLaps.length === 1 ? "volta no total" : "voltas no total"}
            </span>
          </div>
        </div>

        {timedLaps.length === 0 ? (
          <div className="rounded-2xl border border-border px-6 py-10 text-center text-sm text-muted">
            <p>Nenhuma volta cronometrada nesta sessão.</p>
            {s.status !== "active" && <DeleteEmptySession id={s.id} onDeleted={() => router.replace("/sessions")} />}
          </div>
        ) : (
          <div className="overflow-x-auto rounded-[20px] border border-border bg-surface">
            <table className="fx-table w-full whitespace-nowrap text-left">
              <thead>
                <tr>
                  <th>Volta</th>
                  <th>Tempo de volta</th>
                  <th>Diferença</th>
                  <th>Status</th>
                  <th>Ambiente</th>
                  {Array.from({ length: sectorCount }, (_, i) => (
                    <th key={i} className="text-center">
                      S{i + 1}
                    </th>
                  ))}
                  <th className="w-20" aria-label="Ações" />
                </tr>
              </thead>
              <tbody>
                {timedLaps.map((l) => (
                  <LapRow
                    key={l.id}
                    lap={l}
                    bestMs={bestMs}
                    bestSectors={bestSectors}
                    sectorCount={sectorCount}
                    isRecord={l.id === a?.personalBestLapId}
                    session={s}
                    onTelemetry={() => showTelemetry(l.lapNumber)}
                    onDeleted={() => {
                      // The session goes with its last lap.
                      if (timedLaps.length === 1) {
                        router.replace("/sessions");
                        return;
                      }
                      detail.reload();
                      analytics.reload();
                    }}
                  />
                ))}
              </tbody>
            </table>
          </div>
        )}
        {analytics.error && <p className="mt-3 text-xs text-danger">Indicadores indisponíveis: {analytics.error.message}</p>}
      </section>

    </>
  );
}

const seconds = (ms: number) => (ms / 1000).toFixed(3).replace(".", ",");

/** Consistency of the laps that measure pace. Measured values only: no score is made up from them. */
function PaceCards({ analytics: a }: { analytics: SessionAnalytics }) {
  if (a.consistencyStdDevMs === null || a.paceAverageMs === null) return null;
  const trend = a.paceTrendMsPerLap;
  return (
    <section aria-labelledby="pace-title" className="mt-4">
      <h2 id="pace-title" className="sr-only">
        Ritmo e consistência
      </h2>
      <div className="grid gap-4 sm:grid-cols-3">
        <InfoCard
          title="Ritmo médio"
          icon={<ClockIcon />}
          hint={
            `${a.paceLaps} ${a.paceLaps === 1 ? "volta limpa" : "voltas limpas"} de ritmo` +
            (a.unknownKindLaps ? `, ${a.unknownKindLaps} sem tipo informado (podem incluir box)` : "")
          }
        >
          <span className="text-text">{lapTimePadded(a.paceAverageMs)}</span>
        </InfoCard>
        <InfoCard title="Consistência" icon={<TargetIcon />} hint="Desvio padrão das voltas de ritmo: quanto menor, mais constante">
          <span className="text-text">±{seconds(a.consistencyStdDevMs)} s</span>
          <span className="ml-2 font-sans text-sm font-normal text-muted">
            ({((a.consistencyStdDevMs / a.paceAverageMs) * 100).toFixed(2).replace(".", ",")}%)
          </span>
        </InfoCard>
        <InfoCard
          title="Tendência"
          icon={<TrendIcon />}
          hint={trend === null ? "Precisa de pelo menos 5 voltas de ritmo" : trend > 0 ? "Cada volta mais lenta que a anterior, em média" : "Cada volta mais rápida que a anterior, em média"}
        >
          <span className={trend === null ? "text-muted" : "text-text"}>
            {trend === null ? "—" : `${trend > 0 ? "+" : "−"}${seconds(Math.abs(trend))} s`}
          </span>
          {trend !== null && <span className="ml-2 font-sans text-sm font-normal text-muted">por volta</span>}
        </InfoCard>
      </div>
    </section>
  );
}

function DeleteEmptySession({ id, onDeleted }: { id: string; onDeleted: () => void }) {
  const [step, setStep] = useState<"idle" | "confirm" | "busy">("idle");
  const [error, setError] = useState<string | null>(null);
  const button = "min-h-11 rounded-[10px] border px-4 text-[0.85rem] font-medium transition-colors disabled:opacity-60";

  async function remove() {
    setStep("busy");
    setError(null);
    try {
      await api(`sessions/${id}`, { method: "DELETE" });
      onDeleted();
    } catch (e) {
      setError((e as Error).message || "Não foi possível excluir a sessão.");
      setStep("confirm");
    }
  }

  return (
    <div className="mt-4">
      {step === "idle" ? (
        <button type="button" className={cx(button, "border-border-strong text-text")} onClick={() => setStep("confirm")}>
          Excluir sessão
        </button>
      ) : (
        <div className="flex flex-wrap items-center justify-center gap-3">
          <span>Excluir esta sessão e a telemetria dela? Não dá para desfazer.</span>
          <button type="button" className={cx(button, "border-danger/40 bg-danger/15 text-danger")} disabled={step === "busy"} onClick={remove}>
            Excluir
          </button>
          <button type="button" className={cx(button, "border-border-strong text-text")} disabled={step === "busy"} onClick={() => setStep("idle")}>
            Cancelar
          </button>
        </div>
      )}
      {error && (
        <p className="mt-2 text-danger" role="alert">
          {error}
        </p>
      )}
    </div>
  );
}

function LapRow({
  lap: l,
  bestMs,
  bestSectors,
  sectorCount,
  isRecord,
  session,
  onTelemetry,
  onDeleted,
}: {
  lap: Lap;
  bestMs: number | null;
  bestSectors: (number | null)[];
  sectorCount: number;
  isRecord: boolean;
  session: SessionSummary;
  onTelemetry: () => void;
  onDeleted: () => void;
}) {
  const isBest = l.isValid && l.lapTimeMs === bestMs;
  const diff = l.isValid && bestMs ? l.lapTimeMs! - bestMs : null;

  return (
    <tr
      onClick={onTelemetry}
      className={cx(
        "group cursor-pointer transition-colors",
        !l.isValid && "bg-[rgba(237,237,237,0.03)]",
      )}
    >
      <td>
        <span className={cx("tabular font-mono font-semibold", l.isValid ? "text-white" : "text-danger")}>#{l.lapNumber}</span>
      </td>
      <td>
        <span className="flex flex-wrap items-center gap-3">
          <span
            className={cx(
              "tabular font-mono font-semibold",
              !l.isValid ? "text-danger" : isBest ? "text-[var(--best)]" : "text-text",
            )}
          >
            {lapTimePadded(l.lapTimeMs)}
          </span>
          {isRecord && (
            <span
              className="inline-flex items-center rounded-md border border-border-strong px-2 py-0.5 text-xs leading-3 text-muted font-mono"
              title="Seu melhor tempo em todas as sessões nesta pista com este carro"
            >
              Melhor geral
            </span>
          )}
          {l.kind && lapKindLabel[l.kind] && (
            <span
              className="inline-flex items-center rounded-md border border-border-strong px-2 py-0.5 text-xs leading-3 text-muted"
              title={`${lapKindLabel[l.kind].hint} Não entra na consistência.`}
            >
              {lapKindLabel[l.kind].label}
            </span>
          )}
        </span>
      </td>
      <td>
        {diff === null ? (
          <span className="font-mono text-[0.805rem] text-muted">-</span>
        ) : (
          <>
            <p className="tabular font-mono text-white">+{(diff / 1000).toFixed(3)} s</p>
            <p className="tabular font-mono text-[0.805rem] text-muted">{((l.lapTimeMs! / bestMs!) * 100).toFixed(3)}%</p>
          </>
        )}
      </td>
      <td>
        {l.isValid ? (
          <span className="inline-flex rounded-md border border-success/35 bg-success/15 px-[9.6px] py-1 text-xs leading-3 font-semibold text-success">Clean</span>
        ) : (
          <span className="inline-flex rounded-md border border-danger/40 bg-danger/15 px-[9.6px] py-1 text-xs leading-3 font-semibold text-danger">Invalid</span>
        )}
      </td>
      <td>
        <LapConditions lap={l} />
      </td>
      {Array.from({ length: sectorCount }, (_, i) => {
        const v = l.sectorTimesMs[i];
        const best = l.isValid && v !== undefined && v === bestSectors[i];
        return (
          <td key={i} className="text-center">
            <span
              className={cx(
                "tabular font-mono",
                !l.isValid ? "text-[0.805rem] text-danger" : best ? "font-medium text-[#a970ff]" : "font-medium text-text",
              )}
            >
              {v !== undefined ? sectorTime(v) : "—"}
            </span>
          </td>
        );
      })}
      <td className="" onClick={(e) => e.stopPropagation()}>
        <div className="flex items-center justify-end gap-1 text-faint">
          <LapMenu lap={l} session={session} onDeleted={onDeleted} />
          <button aria-label={`Ver detalhes da volta ${l.lapNumber}`} onClick={onTelemetry} className="hover:text-text">
            <svg viewBox="0 0 24 24" className="h-[18px] w-[18px]" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
              <path d="m9 6 6 6-6 6" />
            </svg>
          </button>
        </div>
      </td>
    </tr>
  );
}

/** Approximate height of the lap actions menu (3 exports + separator + remove). */
const MENU_HEIGHT = 200;

function LapMenu({ lap, session, onDeleted }: { lap: Lap; session: SessionSummary; onDeleted: () => void }) {
  // Fixed position (from the button) so the table's scroll container never clips the menu.
  // Opens below the button, or above it when there is not enough room down to the bottom of the window.
  const [pos, setPos] = useState<{ top?: number; bottom?: number; left: number } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [confirming, setConfirming] = useState(false);
  const open = pos !== null;
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return;
    const close = (e: Event) => {
      if (e.type === "mousedown" && ref.current?.contains(e.target as Node)) return;
      setPos(null);
    };
    document.addEventListener("mousedown", close);
    window.addEventListener("scroll", close, true);
    window.addEventListener("resize", close);
    return () => {
      document.removeEventListener("mousedown", close);
      window.removeEventListener("scroll", close, true);
      window.removeEventListener("resize", close);
    };
  }, [open]);

  function toggleMenu(e: MouseEvent<HTMLButtonElement>) {
    if (open) return setPos(null);
    const r = e.currentTarget.getBoundingClientRect();
    const left = Math.max(8, Math.min(r.right - 264, window.innerWidth - 264 - 8));
    const roomBelow = window.innerHeight - r.bottom;
    setPos(roomBelow >= MENU_HEIGHT + 12 || roomBelow >= r.top ? { top: r.bottom + 6, left } : { bottom: window.innerHeight - r.top + 6, left });
  }

  async function runExport(format: LapExportFormat) {
    setPos(null);
    setBusy(true);
    setError(null);
    try {
      await exportLap(session, lap, format);
    } catch (e) {
      setError((e as Error).message || "Não foi possível exportar a volta.");
    } finally {
      setBusy(false);
    }
  }

  const item = "flex w-full items-center gap-3 px-4 py-2.5 text-left text-sm font-semibold hover:bg-surface-2";
  return (
    <div ref={ref} className="relative">
      <button
        aria-label="Opções da volta"
        aria-expanded={open}
        onClick={toggleMenu}
        disabled={busy}
        className={cx(
          "rounded-md border px-1.5 py-[3px] hover:text-text",
          open || busy ? "border-border-strong bg-surface-2 text-text" : "border-transparent",
        )}
        title={busy ? "Exportando…" : (error ?? undefined)}
      >
        <svg viewBox="0 0 24 24" className="h-4 w-4" fill="currentColor" aria-hidden>
          <circle cx="12" cy="5" r="1.6" />
          <circle cx="12" cy="12" r="1.6" />
          <circle cx="12" cy="19" r="1.6" />
        </svg>
      </button>
      {error && <span className="absolute right-0 top-full z-10 mt-1 w-56 whitespace-normal text-right text-xs text-danger">{error}</span>}
      {open && (
        <div
          style={{ top: pos.top, bottom: pos.bottom, left: pos.left }}
          className="fixed z-50 max-h-[calc(100vh-16px)] w-64 overflow-y-auto rounded-xl border border-border bg-bg-elevated py-1.5 shadow-xl"
        >
          {(
            [
              ["csv", "Exportar como CSV"],
              ["csvy", "Exportar como CSVY"],
              ["motec", "Exportar como MoTeC i2"],
            ] as const
          ).map(([format, text]) => (
            <button key={format} className={cx(item, "text-text")} onClick={() => runExport(format)}>
              <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
                <path d="M12 4v11m0 0-4-4m4 4 4-4M5 20h14" />
              </svg>
              {text}
            </button>
          ))}
          <div className="my-1.5 border-t border-border" />
          <button
            className={cx(item, "text-danger")}
            onClick={() => {
              setPos(null);
              setConfirming(true);
            }}
          >
            <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
              <path d="M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3" />
            </svg>
            Remover volta
          </button>
        </div>
      )}
      {confirming && <ConfirmDelete lap={lap} onClose={() => setConfirming(false)} onDeleted={onDeleted} />}
    </div>
  );
}

function ConfirmDelete({ lap, onClose, onDeleted }: { lap: Lap; onClose: () => void; onDeleted: () => void }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function remove() {
    setBusy(true);
    setError(null);
    try {
      await api(`laps/${lap.id}`, { method: "DELETE" });
      onClose();
      onDeleted();
    } catch (e) {
      setError((e as Error).message || "Não foi possível remover a volta.");
      setBusy(false);
    }
  }

  return (
    <div
      className="fixed inset-0 z-[60] flex items-center justify-center whitespace-normal bg-black/60 p-4 text-left"
      role="dialog"
      aria-modal="true"
      aria-labelledby={`del-${lap.id}`}
    >
      <div className="w-full max-w-md rounded-[20px] border border-border bg-surface p-6 shadow-2xl">
        <h3 id={`del-${lap.id}`} className="text-lg font-bold text-text">
          Remover a volta #{lap.lapNumber} ({lapTimePadded(lap.lapTimeMs)})?
        </h3>
        <p className="mt-2 text-sm text-muted">
          A volta, a telemetria e os indicadores dela serão apagados, e os totais da sessão serão recalculados. Isso não pode ser
          desfeito.
        </p>
        {error && <p className="mt-3 text-sm text-danger">{error}</p>}
        <div className="mt-6 flex justify-end gap-3">
          <button
            onClick={onClose}
            disabled={busy}
            className="rounded-xl border border-border-strong px-4 py-2 text-sm font-semibold text-text hover:bg-surface-2"
          >
            Cancelar
          </button>
          <button
            onClick={remove}
            disabled={busy}
            className="rounded-xl border border-danger/40 bg-danger/15 px-4 py-2 text-sm font-semibold text-danger hover:bg-danger/25 disabled:opacity-50"
          >
            {busy ? "Removendo…" : "Remover volta"}
          </button>
        </div>
      </div>
    </div>
  );
}

function Tag({ children, tone, title }: { children: ReactNode; tone?: "accent"; title?: string }) {
  return (
    <span title={title} className={cx("inline-flex items-center rounded-md border border-border-strong px-2 py-0.5 text-xs leading-3 text-muted", tone === "accent" && "!text-text")}>
      {children}
    </span>
  );
}

function InfoCard({
  title,
  icon,
  iconClass = "text-text",
  hint,
  children,
}: {
  title: string;
  icon: ReactNode;
  iconClass?: string;
  hint?: string;
  children: ReactNode;
}) {
  return (
    <div className="h-full rounded-[20px] border border-border bg-surface p-4">
      <div className="flex items-start justify-between gap-3">
        <p className="text-[0.78rem] leading-[1.6] font-semibold text-faint">{title}</p>
        <span className={cx("mt-0.5", iconClass)}>{icon}</span>
      </div>
      <div className="tabular mt-[11px] font-mono text-[1.55rem] leading-[1.1] font-semibold [&>span]:leading-[1.1]">{children}</div>
      {hint && <p className="mt-1 text-sm leading-[1.6] text-muted">{hint}</p>}
    </div>
  );
}

const iconProps = { viewBox: "0 0 24 24", className: "h-[18px] w-[18px]", fill: "none", stroke: "currentColor", strokeWidth: 2, strokeLinecap: "round", strokeLinejoin: "round", "aria-hidden": true } as const;

function ClockIcon() {
  return (
    <svg {...iconProps}>
      <circle cx="12" cy="12" r="9" />
      <path d="M12 7v5l3 2" />
    </svg>
  );
}

function CheckIcon() {
  return (
    <svg {...iconProps}>
      <path d="m5 12 5 5L20 7" />
    </svg>
  );
}

function AwardIcon() {
  return (
    <svg {...iconProps}>
      <circle cx="12" cy="8" r="5" />
      <path d="m9 12.5-1.5 8.5 4.5-2.5 4.5 2.5-1.5-8.5" />
    </svg>
  );
}

function TargetIcon() {
  return (
    <svg {...iconProps}>
      <circle cx="12" cy="12" r="9" />
      <circle cx="12" cy="12" r="4" />
    </svg>
  );
}

function TrendIcon() {
  return (
    <svg {...iconProps}>
      <path d="m3 16 6-6 4 4 8-8M15 6h6v6" />
    </svg>
  );
}

function StarIcon() {
  return (
    <svg {...iconProps}>
      <path d="m12 3 2.8 5.7 6.2.9-4.5 4.4 1.1 6.2L12 17.3l-5.6 2.9 1.1-6.2L3 9.6l6.2-.9z" />
    </svg>
  );
}

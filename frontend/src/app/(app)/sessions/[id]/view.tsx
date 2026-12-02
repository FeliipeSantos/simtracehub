"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useEffect, useMemo, useRef, useState, type MouseEvent, type ReactNode } from "react";
import { LapConditions } from "@/components/lap-conditions";
import { Breadcrumb, ButtonLink, cx, ErrorState, Loading } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { api, useApi } from "@/lib/api";
import { clock, displayName, isoDateTime, lapKindLabel, lapTimePadded, sectorNote, sectorTime, sessionTypeLabel, simulatorName } from "@/lib/format";
import { exportLap, type LapExportFormat } from "@/lib/lap-export";
import { useDialog } from "@/lib/use-dialog";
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
  const bestLap = validLaps.find((l) => l.lapTimeMs === bestMs);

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

  const leaderboardHref = `/leaderboards/car?tab=personal&game=${encodeURIComponent(s.simulator.code)}&track=${s.track.id}&car=${s.car.id}`;

  return (
    <>
      <Breadcrumb href="/sessions" label="Sessões" crumb="Detalhes da sessão" />

      <div className="mb-[22px] flex flex-wrap items-end justify-between gap-4">
        <div className="flex min-w-0 flex-col gap-2">
          <div className="flex flex-wrap gap-1.5">
            <Tag>{simulatorName(s.simulator)}</Tag>
            <Tag>{s.sessionType ? (sessionTypeLabel[s.sessionType] ?? s.sessionType) : "Sessão"}</Tag>
            {s.status === "active" && <Tag tone="accent">ao vivo</Tag>}
            {isRecordSession && (
              <Tag tone="best" title="Esta sessão tem seu melhor tempo nesta pista com este carro">
                Melhor recorde geral
              </Tag>
            )}
          </div>
          <h1 className="fx-title">{displayName(s.track)}</h1>
          <p className="text-sm text-muted">
            <span className="font-semibold text-text">{displayName(s.car)}</span> · <span className="tabular font-mono text-[13px]">{isoDateTime(s.startedAt, timeZone)}</span>
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          {timedLaps.length > 1 && <ButtonLink href={`/sessions/${s.id}/corners`}>Análise por curva</ButtonLink>}
          <ButtonLink href={leaderboardHref} variant={timedLaps.length > 1 ? "outline" : "primary"}>
            Classificações
          </ButtonLink>
          <ButtonLink href={`/progress?game=${s.simulator.code}&track=${s.track.id}&car=${s.car.id}`} variant="outline">
            Evolução
          </ButtonLink>
        </div>
      </div>

      <section className="flex flex-wrap gap-3" aria-label="Resumo da sessão">
        <BestLap lap={bestLap} sectorCount={sectorCount} bestSectors={bestSectors} note={sectorNote(s.simulator.code)} href={bestLap ? `/sessions/${s.id}/laps/${bestLap.lapNumber}` : undefined} />
        <div className="fx-card flex flex-[1_1_320px] flex-col divide-y divide-border px-[22px]">
          <Fact title="Duração da sessão" hint="Tempo total ativo na pista" value={clock(s.activeTimeMs)} />
          <Fact
            title="Voltas limpas"
            hint={`${validLaps.length} de ${timedLaps.length} ${timedLaps.length === 1 ? "volta" : "voltas"} · ${(cleanRatio * 100).toFixed(1)}%`}
            value={
              <span className="text-brand">
                {validLaps.length}
                <span className="text-sm text-faint"> / {timedLaps.length}</span>
              </span>
            }
            bar={cleanRatio}
          />
          <Fact title="Volta ideal" hint="Soma dos melhores setores limpos" value={lapTimePadded(a?.optimalLapMs)} />
        </div>
      </section>

      {a && <PaceCards analytics={a} />}

      <section className="mt-6 flex flex-col gap-2.5">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="text-lg font-bold text-text">Todas as voltas</h2>
          <Tag>
            <span className="tabular font-mono text-text">{timedLaps.length}</span> {timedLaps.length === 1 ? "volta no total" : "voltas no total"}
          </Tag>
        </div>
        {sectorCount > 0 && sectorNote(s.simulator.code) && <p className="text-xs text-faint">{sectorNote(s.simulator.code)}</p>}

        {timedLaps.length === 0 ? (
          <div className="rounded-2xl border border-dashed border-border-strong px-6 py-14 text-center text-sm text-muted">
            <p>Nenhuma volta cronometrada nesta sessão.</p>
            {s.status !== "active" && <DeleteEmptySession id={s.id} onDeleted={() => router.replace("/sessions")} />}
          </div>
        ) : (
          <ul className="flex flex-col gap-2.5">
            {timedLaps.map((l) => (
              <LapRow
                key={l.id}
                lap={l}
                bestMs={bestMs}
                bestSectors={bestSectors}
                sectorCount={sectorCount}
                isRecord={l.id === a?.personalBestLapId}
                session={s}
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
          </ul>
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
    <section aria-labelledby="pace-title" className="mt-3">
      <h2 id="pace-title" className="sr-only">
        Ritmo e consistência
      </h2>
      <div className="grid gap-3 sm:grid-cols-3">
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

/** The best clean lap, with each sector in proportion to its time. */
function BestLap({ lap, sectorCount, bestSectors, note, href }: { lap: Lap | undefined; sectorCount: number; bestSectors: (number | null)[]; note: string | null; href?: string }) {
  const card = "fx-card relative flex flex-[999_1_620px] flex-col justify-center gap-[18px] p-6";
  if (!lap) {
    return (
      <div className={card}>
        <div className="flex flex-col gap-1">
          <span className="text-[13px] text-muted">Melhor volta limpa</span>
          <span className="tabular font-mono text-[clamp(2.25rem,7vw,3.5rem)] leading-none font-bold text-faint">—</span>
          <span className="mt-2 text-[13px] text-faint">Nenhuma volta limpa nesta sessão.</span>
        </div>
      </div>
    );
  }
  const sectors = lap.sectorTimesMs.slice(0, sectorCount);
  const total = sectors.reduce((x, v) => x + v, 0);
  return (
    <div className={cx(card, "border-[rgba(196,107,255,0.3)] bg-[linear-gradient(160deg,rgba(196,107,255,0.10),var(--surface)_55%)]")}>
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="flex flex-col gap-1">
          <span className="text-[13px] text-muted">
            Melhor volta limpa · Volta #{lap.lapNumber}
          </span>
          <Link href={href!} className="tabular font-mono text-[clamp(2.25rem,7vw,3.5rem)] leading-none font-bold tracking-[-1px] text-[var(--best)] after:absolute after:inset-0" aria-label={`Abrir a volta ${lap.lapNumber}, ${lapTimePadded(lap.lapTimeMs)}`}>
            {lapTimePadded(lap.lapTimeMs)}
          </Link>
        </div>
        <span className="fx-pill bg-success/10 text-success">Limpa</span>
      </div>
      {total > 0 && (
        <div className="flex gap-1" title={note ?? undefined}>
          {sectors.map((v, i) => (
            <div key={i} className="flex min-w-0 flex-col gap-2" style={{ flex: `${v} 1 0` }}>
              <span className={cx("h-2.5 rounded-[2px]", i % 2 ? "bg-[#a64dff]" : "bg-[var(--best)]", i === 0 && "rounded-l-[5px]", i === sectors.length - 1 && "rounded-r-[5px]")} aria-hidden />
              <span className="flex min-w-0 flex-col gap-0.5 overflow-hidden rounded-lg bg-[rgba(237,237,237,0.03)] px-2 py-2 sm:px-3">
                <span className="text-[11px] text-faint">S{i + 1}</span>
                <span className={cx("tabular font-mono text-[13px] font-bold sm:text-[15px]", v === bestSectors[i] ? "text-[var(--best)]" : "text-text")}>{sectorTime(v)}</span>
              </span>
            </div>
          ))}
        </div>
      )}
      <span className="relative z-10 w-fit">
        <LapConditions lap={lap} />
      </span>
    </div>
  );
}

function Fact({ title, hint, value, bar }: { title: string; hint: string; value: ReactNode; bar?: number }) {
  return (
    <div className="flex flex-1 flex-col justify-center gap-2.5 py-[18px]">
      <div className="flex items-center justify-between gap-3">
        <div className="flex flex-col gap-0.5">
          <span className="text-[13px] text-muted">{title}</span>
          <span className="text-xs text-faint">{hint}</span>
        </div>
        <span className="tabular font-mono text-2xl font-bold text-text">{value}</span>
      </div>
      {bar !== undefined && (
        <span className="block h-1.5 overflow-hidden rounded-[3px] bg-surface-2" aria-hidden>
          <span className="block h-full bg-brand" style={{ width: `${bar * 100}%` }} />
        </span>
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
  onDeleted,
}: {
  lap: Lap;
  bestMs: number | null;
  bestSectors: (number | null)[];
  sectorCount: number;
  isRecord: boolean;
  session: SessionSummary;
  onDeleted: () => void;
}) {
  const isBest = l.isValid && l.lapTimeMs === bestMs;
  const diff = l.isValid && bestMs ? l.lapTimeMs! - bestMs : null;
  const kind = l.kind ? lapKindLabel[l.kind] : undefined;

  return (
    <li
      className={cx(
        "fx-card group relative flex flex-wrap items-center gap-x-[18px] gap-y-2.5 px-[18px] py-3.5 transition-colors",
        l.isValid ? "hover:border-border-strong" : "border-danger/25 hover:border-danger/50",
      )}
    >
      <span className={cx("tabular w-9 font-mono font-bold", l.isValid ? "text-text" : "text-danger")}>#{l.lapNumber}</span>
      {/* The whole row opens the lap; the menu and the hints stay above this link. */}
      <Link
        href={`/sessions/${session.id}/laps/${l.lapNumber}`}
        className={cx("tabular w-[110px] font-mono text-[17px] font-bold after:absolute after:inset-0 after:rounded-2xl", !l.isValid ? "text-danger" : isBest ? "text-[var(--best)]" : "text-text")}
        aria-label={`Abrir a volta ${l.lapNumber}, ${lapTimePadded(l.lapTimeMs)}`}
      >
        {lapTimePadded(l.lapTimeMs)}
      </Link>
      <span className={cx("fx-pill w-[68px]", l.isValid ? "bg-success/10 text-success" : "bg-danger/10 text-danger")}>{l.isValid ? "Limpa" : "Inválida"}</span>
      <span className="w-[84px]">
        {diff === null ? (
          <span className="font-mono text-[13px] text-faint">—</span>
        ) : (
          <>
            <span className={cx("tabular block font-mono text-[13px]", diff === 0 ? "text-brand" : "text-text")}>+{(diff / 1000).toFixed(3)} s</span>
            <span className="tabular block font-mono text-[11px] text-faint">{((l.lapTimeMs! / bestMs!) * 100).toFixed(3)}%</span>
          </>
        )}
      </span>
      <span className="flex min-w-[min(300px,100%)] flex-1 flex-wrap gap-1.5">
        {Array.from({ length: sectorCount }, (_, i) => {
          const v = l.sectorTimesMs[i];
          const best = l.isValid && v !== undefined && v === bestSectors[i];
          return (
            <span
              key={i}
              className={cx(
                "flex min-w-[84px] flex-1 flex-col gap-0.5 rounded-lg px-3 py-2",
                !l.isValid ? "bg-danger/[0.08]" : best ? "bg-[rgba(196,107,255,0.10)]" : "bg-[rgba(237,237,237,0.03)]",
              )}
            >
              <span className="text-[10px] leading-[1.4] text-faint">S{i + 1}</span>
              <span className={cx("tabular font-mono text-[13px] leading-[1.4]", !l.isValid ? "text-danger" : best ? "text-[var(--best)]" : "text-text")}>{v !== undefined ? sectorTime(v) : "—"}</span>
            </span>
          );
        })}
      </span>
      <span className="flex flex-wrap items-center gap-1.5 xl:min-w-[290px] xl:justify-end">
        {isRecord && (
          <span className="fx-pill relative z-10 bg-[rgba(196,107,255,0.08)] text-[var(--best)]" title="Seu melhor tempo em todas as sessões nesta pista com este carro">
            Melhor geral
          </span>
        )}
        {kind && (
          <span className="fx-pill relative z-10 bg-[rgba(237,237,237,0.06)] text-muted" title={`${kind.hint} Não entra na consistência.`}>
            {kind.label}
          </span>
        )}
        <span className="relative z-10">
          <LapConditions lap={l} />
        </span>
      </span>
      <span className="relative flex items-center gap-1 text-faint">
        <LapMenu lap={l} session={session} onDeleted={onDeleted} />
      </span>
      <span className="text-faint transition-colors group-hover:text-text" aria-hidden>
        ›
      </span>
    </li>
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
  const trigger = useRef<HTMLButtonElement>(null);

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
        ref={trigger}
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
      {confirming && (
        <ConfirmDelete
          lap={lap}
          onClose={() => {
            setConfirming(false);
            trigger.current?.focus();
          }}
          onDeleted={onDeleted}
        />
      )}
    </div>
  );
}

function ConfirmDelete({ lap, onClose, onDeleted }: { lap: Lap; onClose: () => void; onDeleted: () => void }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const box = useRef<HTMLDivElement>(null);
  useDialog(box, onClose, !busy);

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
      ref={box}
    >
      <div className="fx-card w-full max-w-md p-6 shadow-2xl">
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
            data-autofocus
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

function Tag({ children, tone, title }: { children: ReactNode; tone?: "accent" | "best"; title?: string }) {
  return (
    <span
      title={title}
      className={cx(
        "inline-flex items-center gap-1 rounded-md border px-2 py-[3px] text-xs leading-[1.4]",
        tone === "best" ? "border-[rgba(196,107,255,0.4)] bg-[rgba(196,107,255,0.08)] text-[var(--best)]" : tone === "accent" ? "border-brand/40 bg-brand/10 text-brand" : "border-border-strong text-muted",
      )}
    >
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
    <div className="fx-card h-full p-[18px]">
      <div className="flex items-start justify-between gap-3">
        <p className="text-xs font-medium text-faint">{title}</p>
        <span className={cx("mt-0.5", iconClass)}>{icon}</span>
      </div>
      <div className="tabular mt-2 font-mono text-2xl leading-[1.2] font-bold">{children}</div>
      {hint && <p className="mt-1 text-[13px] leading-[1.5] text-muted">{hint}</p>}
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

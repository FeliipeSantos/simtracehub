"use client";

import { useEffect, useMemo, useState, type ReactNode } from "react";
import { useApi } from "@/lib/api";
import { displayName, isoDateTime, lapTimePadded } from "@/lib/format";
import { lapKey, type LapRef } from "@/lib/lap-trace";
import type { CatalogRef, LapCandidate } from "@/types/api";
import { LapConditions } from "./lap-conditions";
import { cx } from "./ui";
import { useUnits } from "./user-context";

/**
 * "Adicionar volta para comparar": timed laps on the same track (and game), the driver's own and those shared by other
 * drivers, with filters for the same car, only my laps and laps faster than the reference. Picking one adds it to the lap view. Layout and metrics follow the
 * reference platform's modal (800 px, 85 px header, 30 px filter chips, 31 px search, 66 px rows).
 */
export function AddLapModal({
  simulator,
  track,
  car,
  referenceMs,
  shownKeys,
  canAdd,
  onAdd,
  onClose,
}: {
  simulator: CatalogRef;
  track: CatalogRef;
  car: CatalogRef;
  /** Lap time used by "Apenas mais rápidas que…". */
  referenceMs: number | null;
  /** Laps already in the view (the first one is the lap being viewed and is not offered). */
  shownKeys: string[];
  canAdd: boolean;
  onAdd: (item: LapCandidate, ref: LapRef) => void;
  onClose: () => void;
}) {
  const { timeZone } = useUnits();
  const [sameCar, setSameCar] = useState(true);
  const [mineOnly, setMineOnly] = useState(false);
  const [fasterOnly, setFasterOnly] = useState(false);
  const [search, setSearch] = useState("");
  const { data, error, loading, reload } = useApi<LapCandidate[]>(
    `comparison/candidates?simulator=${encodeURIComponent(simulator.code)}&track=${encodeURIComponent(track.code)}` +
      `${sameCar ? `&car=${encodeURIComponent(car.code)}` : ""}&mine=${mineOnly}`,
  );

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") onClose();
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onClose]);

  const all = useMemo(() => (data ?? []).filter((i) => lapKey(refOf(i)) !== shownKeys[0]), [data, shownKeys]);
  const items = useMemo(() => {
    const q = search.trim().toLowerCase();
    return all
      .filter((i) => !fasterOnly || (referenceMs !== null && i.lap.lapTimeMs! < referenceMs))
      .filter((i) => {
        if (!q) return true;
        const text = [i.driver, displayName(i.session.car), lapTimePadded(i.lap.lapTimeMs), isoDateTime(i.session.startedAt, timeZone)]
          .join(" ")
          .toLowerCase();
        return text.includes(q);
      })
      .sort((a, b) => a.lap.lapTimeMs! - b.lap.lapTimeMs!);
  }, [all, fasterOnly, referenceMs, search, timeZone]);

  const carName = displayName(car);

  return (
    <div className="fixed inset-0 z-[70] flex items-center justify-center overflow-y-auto bg-black/50 p-4" onMouseDown={onClose}>
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="add-lap-title"
        className="flex max-h-[calc(100vh-2rem)] w-full max-w-[800px] flex-col overflow-hidden rounded-[14px] border border-[rgba(237,237,237,0.14)] bg-[rgba(27,27,28,0.98)] shadow-[0_16px_48px_rgba(0,0,0,0.8)]"
        onMouseDown={(e) => e.stopPropagation()}
      >
        {/* Header: 85 px */}
        <div className="flex items-start justify-between gap-4 border-b border-white/[0.08] p-4">
          <div className="min-w-0">
            <h2 id="add-lap-title" className="text-xl leading-[1.5] font-semibold text-white">
              Adicionar volta para comparar
            </h2>
            <p className="truncate text-sm leading-[1.6] text-muted">{displayName(track)}</p>
          </div>
          <button onClick={onClose} aria-label="Fechar" className="mt-1 h-8 w-8 rounded-md p-2 text-white opacity-70 hover:opacity-100">
            <svg viewBox="0 0 16 16" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
              <path d="M2 2l12 12M14 2 2 14" />
            </svg>
          </button>
        </div>

        {/* Filters and search */}
        <div className="border-b border-[rgba(108,117,125,0.25)] p-4">
          <div className="flex flex-wrap gap-2">
            <Chip active={sameCar} onClick={() => setSameCar((v) => !v)}>
              Mesmo carro: <span>{carName}</span>
            </Chip>
            <Chip active={mineOnly} onClick={() => setMineOnly((v) => !v)}>
              Apenas minhas voltas
            </Chip>
            <Chip
              active={fasterOnly}
              onClick={referenceMs !== null ? () => setFasterOnly((v) => !v) : undefined}
              title={referenceMs === null ? "A volta de referência não tem tempo" : undefined}
            >
              Apenas mais rápidas que <span>{lapTimePadded(referenceMs)}</span>
            </Chip>
          </div>
          <div className="relative mt-2">
            <svg
              viewBox="0 0 24 24"
              className="pointer-events-none absolute top-1/2 left-4 h-3.5 w-3.5 -translate-y-1/2 text-muted"
              fill="none"
              stroke="currentColor"
              strokeWidth="2"
              strokeLinecap="round"
              aria-hidden
            >
              <circle cx="11" cy="11" r="8" />
              <path d="m21 21-4.35-4.35" />
            </svg>
            <input
              autoFocus
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="Buscar por piloto ou carro"
              aria-label="Buscar voltas"
              className="h-[31px] w-full rounded-md border border-white/15 bg-white/5 py-1 pr-2 pl-[35px] text-sm text-white outline-none placeholder:text-faint focus:border-white/40"
            />
          </div>
        </div>

        {/* Laps */}
        <div className="min-h-0 flex-1">
          {error && (
            <p className="p-6 text-center text-base text-danger">
              Não foi possível carregar as voltas.{" "}
              <button className="underline" onClick={reload}>
                Tentar novamente
              </button>
            </p>
          )}
          {!error && loading && !data && <p className="p-6 text-center text-base text-muted">Carregando voltas…</p>}
          {!error && data && all.length === 0 && (
            <p className="p-6 text-center text-base text-muted">
              {sameCar
                ? "Ainda não há outras voltas com este carro. Desative \"Mesmo carro\" para ver todos os carros."
                : mineOnly
                  ? "Você ainda não tem outras voltas nesta pista. Desative \"Apenas minhas voltas\" para ver as de outros pilotos."
                  : "Ainda não há outras voltas nesta pista."}
            </p>
          )}
          {!error && data && all.length > 0 && items.length === 0 && (
            <p className="p-6 text-center text-base text-muted">Nenhuma volta encontrada com esses filtros.</p>
          )}
          {items.length > 0 && (
            <div className="max-h-[420px] overflow-y-auto">
              {items.map((i) => {
                const ref = refOf(i);
                const added = shownKeys.includes(lapKey(ref));
                return (
                  <button
                    key={i.lap.id}
                    disabled={added || !canAdd}
                    onClick={() => onAdd(i, ref)}
                    title={added ? "Esta volta já está na comparação" : !canAdd ? "Limite de 4 voltas" : undefined}
                    className="flex min-h-[66px] w-full items-center gap-3 border-b border-white/[0.04] px-4 py-[9.6px] text-left transition-colors hover:bg-white/[0.03] disabled:cursor-not-allowed disabled:opacity-50 disabled:hover:bg-transparent"
                  >
                    <span className={cx("tabular w-24 shrink-0 font-mono text-base font-bold", i.lap.isValid ? "text-text" : "text-danger")}>
                      {lapTimePadded(i.lap.lapTimeMs)}
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-base leading-[1.6] text-text">{i.driver}</span>
                      <span className="block truncate text-[0.78rem] leading-[1.6] text-muted">
                        {displayName(i.session.car)} · {isoDateTime(i.session.startedAt, timeZone)}
                      </span>
                    </span>
                    <span className="shrink-0">
                      <LapConditions lap={i.lap} />
                    </span>
                  </button>
                );
              })}
            </div>
          )}
          {items.length > 0 && (
            <p className="px-4 py-2 text-sm text-muted">
              {items.length} {items.length === 1 ? "volta" : "voltas"}, mais rápidas primeiro
            </p>
          )}
        </div>

        {/* Footer */}
        <div className="flex justify-end border-t border-white/[0.08] p-3">
          <button
            onClick={onClose}
            className="h-[31px] rounded border border-[#6c757d] px-2 py-1 text-sm text-[#6c757d] transition-colors hover:bg-[#6c757d] hover:text-white"
          >
            Fechar
          </button>
        </div>
      </div>
    </div>
  );
}

/** Own laps are read through their session; laps of other drivers through their lap id. */
function refOf(c: LapCandidate): LapRef {
  return c.isMine
    ? { sessionId: c.lap.sessionId, lapNumber: c.lap.lapNumber }
    : { sessionId: c.lap.sessionId, lapNumber: c.lap.lapNumber, lapId: c.lap.id };
}

function Chip({ active, onClick, title, children }: { active: boolean; onClick?: () => void; title?: string; children: ReactNode }) {
  return (
    <button
      type="button"
      onClick={onClick}
      title={title}
      aria-pressed={active}
      disabled={!onClick}
      className={cx(
        "h-[30px] rounded-full border px-3 py-1 text-[0.8rem] transition-colors",
        active ? "border-[#ededed] bg-[rgba(237,237,237,0.06)] text-[#ededed]" : "border-white/15 text-muted hover:text-text",
        !onClick && "cursor-default",
      )}
    >
      {children}
    </button>
  );
}

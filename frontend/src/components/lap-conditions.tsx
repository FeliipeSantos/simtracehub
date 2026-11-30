import type { ReactNode } from "react";
import type { Lap } from "@/types/api";

type Conditions = Pick<Lap, "trackCondition" | "tyreCompound" | "airTempC" | "trackTempC">;

const temp = (v: number | null) => (v === null ? "—" : `${v.toFixed(1).replace(".", ",")}°C`);

/** "Ambiente" cell: track condition (dry/wet) and tyre compound, with details on hover. */
export function LapConditions({ lap }: { lap: Conditions }) {
  const hasTemps = lap.airTempC !== null || lap.trackTempC !== null;
  if (!lap.trackCondition && !lap.tyreCompound && !hasTemps) return <span className="text-muted" title="O jogo não informa clima, temperaturas nem pneus.">—</span>;

  const weatherTip = (
    <>
      <span className="block">Clima: {lap.trackCondition === "wet" ? "Molhado" : lap.trackCondition === "dry" ? "Seco" : "não informado"}</span>
      <span className="block">
        Temp. do ar: {temp(lap.airTempC)} · Temp. da pista: {temp(lap.trackTempC)}
      </span>
    </>
  );

  return (
    <span className="inline-flex flex-nowrap items-center gap-1.5">
      {lap.trackCondition === "dry" && (
        <Tip text={weatherTip}>
          <span className="inline-flex items-center gap-1 rounded-md border border-warning/35 bg-warning/15 px-[7.5px] py-1 text-[0.72rem] leading-3 font-medium text-warning">
            <svg viewBox="0 0 24 24" className="h-3 w-3" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden>
              <circle cx="12" cy="12" r="4" />
              <path d="M12 2v2M12 20v2M2 12h2M20 12h2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4" />
            </svg>
            Seco
          </span>
        </Tip>
      )}
      {lap.trackCondition === "wet" && (
        <Tip text={weatherTip}>
          <span className="inline-flex items-center gap-1 rounded-md border border-sky-500/35 bg-sky-500/15 px-[7.5px] py-1 text-[0.72rem] leading-3 font-medium text-sky-400">
            <svg viewBox="0 0 24 24" className="h-3 w-3" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
              <path d="M12 3s6 6.5 6 11a6 6 0 0 1-12 0c0-4.5 6-11 6-11z" />
            </svg>
            Molhado
          </span>
        </Tip>
      )}
      {!lap.trackCondition && hasTemps && (
        <Tip text={weatherTip}>
          <span className="inline-flex items-center gap-1 rounded-md border border-[rgba(237,237,237,0.14)] bg-[rgba(237,237,237,0.06)] px-[7.5px] py-1 text-[0.72rem] leading-3 font-medium text-muted">
            {temp(lap.airTempC)}
          </span>
        </Tip>
      )}
      {lap.tyreCompound && (
        <Tip text={`Todos os pneus: ${lap.tyreCompound}`}>
          <span className="inline-flex items-center gap-1 rounded-md border border-[rgba(237,237,237,0.14)] bg-[rgba(237,237,237,0.06)] px-[7.5px] py-1 text-[0.72rem] leading-3 font-medium text-muted">
            <svg viewBox="0 0 24 24" className="h-3 w-3" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden>
              <circle cx="12" cy="12" r="9" />
              <circle cx="12" cy="12" r="3" />
            </svg>
            {lap.tyreCompound}
          </span>
        </Tip>
      )}
    </span>
  );
}

/** Dark tooltip above the element, shown on hover and keyboard focus. */
function Tip({ text, children }: { text: ReactNode; children: ReactNode }) {
  return (
    <span className="group/tip relative inline-flex outline-none" tabIndex={0}>
      {children}
      <span
        role="tooltip"
        className="pointer-events-none absolute bottom-full left-1/2 z-40 mb-2 hidden w-max max-w-64 -translate-x-1/2 rounded-lg bg-black px-3 py-2 text-center text-sm leading-snug whitespace-normal text-white shadow-xl group-hover/tip:block group-focus/tip:block"
      >
        {text}
        <span className="absolute left-1/2 top-full -translate-x-1/2 border-x-[6px] border-t-[6px] border-x-transparent border-t-black" aria-hidden />
      </span>
    </span>
  );
}

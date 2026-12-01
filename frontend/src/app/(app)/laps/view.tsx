"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { Badge, Button, cx, EmptyState, ErrorState, Loading, PageHeader, Pagination } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { dateTime, displayName, lapTime, speed } from "@/lib/format";
import type { LapHistoryItem, Paged } from "@/types/api";

export function LapsView() {
  const router = useRouter();
  const { units, timeZone } = useUnits();
  const [page, setPage] = useState(1);
  const [validOnly, setValidOnly] = useState(true);
  const [selected, setSelected] = useState<string[]>([]);

  const qs = new URLSearchParams({ page: String(page), pageSize: "50" });
  if (validOnly) qs.set("validOnly", "true");
  const { data, error, loading, reload } = useApi<Paged<LapHistoryItem>>(`laps?${qs}`);

  function toggle(id: string) {
    setSelected((cur) => (cur.includes(id) ? cur.filter((x) => x !== id) : cur.length >= 4 ? cur : [...cur, id]));
  }

  return (
    <>
      <PageHeader
        tag="Banco de telemetria"
        title="Histórico de voltas"
        description="Todas as voltas cronometradas, da mais recente para a mais antiga. Selecione até 4 para comparar."
        action={
          <Button disabled={selected.length < 2} onClick={() => router.push(`/compare?laps=${selected.join(",")}`)}>
            Comparar selecionadas {selected.length > 0 && `(${selected.length})`}
          </Button>
        }
      />
      <section className="fx-card overflow-hidden">
        <label className="flex items-center gap-2 px-5 py-4 text-sm text-muted">
          <input
            type="checkbox"
            checked={validOnly}
            onChange={(e) => {
              setPage(1);
              setValidOnly(e.target.checked);
            }}
            className="h-4 w-4 accent-[var(--brand)]"
          />
          Somente voltas válidas
        </label>

        {loading && !data && <div className="px-5"><Loading /></div>}
        {error && <div className="p-5 pt-0"><ErrorState error={error} onRetry={reload} /></div>}
        {data && data.totalCount === 0 && (
          <div className="p-5 pt-0"><EmptyState title="Nenhuma volta cronometrada" description="As voltas aparecem aqui depois que o SimTraceHub Agent sincronizar suas sessões." /></div>
        )}
        {data && data.totalCount > 0 && (
          <>
            <div className="overflow-x-auto border-t border-border">
              <table className="fx-table w-full min-w-[720px] text-sm">
                <thead>
                  <tr className="text-left">
                    <th className="w-10 px-5 py-2" />
                    <th className="px-3 py-2 font-medium">Pista</th>
                    <th className="px-3 py-2 font-medium">Carro</th>
                    <th className="px-3 py-2 font-medium">Sessão</th>
                    <th className="px-3 py-2 text-right font-medium">Volta</th>
                    <th className="px-3 py-2 text-right font-medium">V. máx</th>
                    <th className="px-5 py-2 text-right font-medium">Tempo</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map(({ lap, session }) => (
                    <tr key={lap.id} className={cx("", selected.includes(lap.id) && "bg-accent-soft")}>
                      <td className="px-5 py-2.5">
                        <input
                          type="checkbox"
                          aria-label={`Selecionar volta ${lap.lapNumber}`}
                          checked={selected.includes(lap.id)}
                          onChange={() => toggle(lap.id)}
                          className="h-4 w-4 accent-[var(--brand)]"
                        />
                      </td>
                      <td className="px-3 py-2.5">{displayName(session.track)}</td>
                      <td className="px-3 py-2.5 text-muted">{displayName(session.car)}</td>
                      <td className="px-3 py-2.5">
                        <Link href={`/sessions/${session.id}`} className="tabular text-muted hover:text-accent">
                          {dateTime(session.startedAt, timeZone)}
                        </Link>
                      </td>
                      <td className="tabular px-3 py-2.5 text-right">
                        {lap.lapNumber} {!lap.isValid && <Badge tone="danger">inválida</Badge>}
                      </td>
                      <td className="tabular px-3 py-2.5 text-right text-muted">{speed(lap.result?.maxSpeedKph, units)}</td>
                      <td className="tabular px-5 py-2.5 text-right font-mono"><span className={lap.isValid ? "font-semibold text-text" : "text-danger"}>{lapTime(lap.lapTimeMs)}</span></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="px-5 pb-4 empty:hidden"><Pagination page={data.page} totalPages={data.totalPages} onPage={setPage} /></div>
          </>
        )}
      </section>
    </>
  );
}

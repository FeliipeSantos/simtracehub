"use client";

import { useState } from "react";
import { AgentSetupSteps, DownloadAgentButton } from "@/components/agent-setup";
import { SessionTable } from "@/components/session-table";
import { Card, EmptyState, ErrorState, Pagination, Skeleton } from "@/components/ui";
import { useApi } from "@/lib/api";
import type { Paged, SessionSummary } from "@/types/api";

export function SessionsView() {
  const [page, setPage] = useState(1);
  const { data, error, loading, reload } = useApi<Paged<SessionSummary>>(`sessions?page=${page}&pageSize=20`);
  const total = data?.totalCount ?? 0;

  return (
    <>
      <div className="mb-6 flex flex-col justify-between gap-4 md:flex-row md:items-center">
        <div>
          <p className="fx-section-tag">Banco de telemetria</p>
          <h1 className="mb-1 text-[2rem] leading-[1.2] font-medium text-white">Sessões gravadas</h1>
          <p className="text-base text-muted">Histórico completo de telemetria das sessões.</p>
        </div>
        <span className="inline-flex items-center gap-1.5 rounded-md border border-border-strong px-2 py-0.5 text-xs text-muted">
          <span className="tabular font-mono font-semibold">{total}</span> {total === 1 ? "Total de sessão" : "Total de sessões"}
        </span>
      </div>

      {error && <ErrorState error={error} onRetry={reload} />}
      {loading && !data && <Skeleton className="h-64 rounded-2xl" />}

      {data && total === 0 && (
        <Card className="py-6">
          <EmptyState
            title="Nenhuma sessão gravada ainda"
            description={<AgentSetupSteps className="mx-auto mt-2 max-w-md" />}
            action={<DownloadAgentButton />}
          />
        </Card>
      )}

      {data && total > 0 && (
        <>
          <SessionTable sessions={data.items} />
          <Pagination page={data.page} totalPages={data.totalPages} onPage={setPage} />
        </>
      )}
    </>
  );
}

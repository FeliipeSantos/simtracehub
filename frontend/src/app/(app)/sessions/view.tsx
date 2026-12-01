"use client";

import { useState } from "react";
import { AgentSetupSteps, DownloadAgentButton } from "@/components/agent-setup";
import { SessionTable } from "@/components/session-table";
import { Card, EmptyState, ErrorState, PageHeader, Pagination, Skeleton } from "@/components/ui";
import { useApi } from "@/lib/api";
import type { Paged, SessionSummary } from "@/types/api";

export function SessionsView() {
  const [page, setPage] = useState(1);
  const { data, error, loading, reload } = useApi<Paged<SessionSummary>>(`sessions?page=${page}&pageSize=20`);
  const total = data?.totalCount ?? 0;

  return (
    <>
      <PageHeader
        tag="Banco de telemetria"
        title="Sessões gravadas"
        description="Histórico completo de telemetria das sessões."
        action={
          <span className="inline-flex items-center gap-1.5 rounded-md border border-border-strong bg-bg px-2.5 py-1 text-xs text-muted">
            <span className="tabular font-mono text-text">{total}</span> {total === 1 ? "sessão no total" : "sessões no total"}
          </span>
        }
      />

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
          <SessionTable sessions={data.items} detailed />
          <Pagination page={data.page} totalPages={data.totalPages} onPage={setPage} />
        </>
      )}
    </>
  );
}

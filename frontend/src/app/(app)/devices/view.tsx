"use client";

import { useState } from "react";
import { AgentSetupSteps, DownloadAgentButton } from "@/components/agent-setup";
import { Badge, Button, Card, CardHeader, EmptyState, ErrorState, Loading, PageHeader } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { api, useApi } from "@/lib/api";
import { dateTime, relative } from "@/lib/format";
import type { Device, Subscription } from "@/types/api";

/**
 * PCs connected through the SimTraceHub Agent. Devices are created only by the agent (install + sign-in);
 * here the user can see them and revoke access.
 */
export function DevicesView() {
  const devices = useApi<Device[]>("devices");
  const subscription = useApi<Subscription>("subscriptions/me");
  const { timeZone } = useUnits();
  const [revoking, setRevoking] = useState<string | null>(null);

  const active = devices.data?.filter((d) => d.status === "active").length ?? 0;
  const limit = subscription.data?.limits.maxDevices;

  async function revoke(device: Device) {
    if (!window.confirm(`Desconectar "${device.name}"? O agente desse PC deixará de enviar dados imediatamente.`)) return;
    setRevoking(device.id);
    try {
      await api(`devices/${device.id}/revoke`, { method: "POST" });
      devices.reload();
      subscription.reload();
    } finally {
      setRevoking(null);
    }
  }

  return (
    <>
      <PageHeader
        tag="Conta e configurações"
        title="Dispositivos"
        description="PCs conectados à sua conta pelo SimTraceHub Agent."
        action={limit !== undefined ? <Badge tone="accent">{`${active} de ${limit} ativos`}</Badge> : undefined}
      />

      <div className="grid gap-6 xl:grid-cols-[1fr_1.4fr]">
        <Card>
          <CardHeader title="Conectar um PC" subtitle="Pelo SimTraceHub Agent" />
          <AgentSetupSteps />
          <DownloadAgentButton className="mt-6" />
          {limit !== undefined && active >= limit && (
            <p className="mt-4 text-xs text-warning">
              Seu plano permite {limit} dispositivos ativos. Desconecte um para conectar outro PC.
            </p>
          )}
        </Card>

        <Card>
          <CardHeader title="PCs conectados" />
          {devices.loading && !devices.data && <Loading />}
          {devices.error && <ErrorState error={devices.error} onRetry={devices.reload} />}
          {devices.data && devices.data.length === 0 && (
            <EmptyState title="Nenhum PC conectado" description="Instale o SimTraceHub Agent e entre com sua conta para conectar o primeiro." />
          )}
          {devices.data && devices.data.length > 0 && (
            <ul className="divide-y divide-border">
              {devices.data.map((d) => (
                <li key={d.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
                  <div className="min-w-0">
                    <p className="flex items-center gap-2 font-medium">
                      {d.name}
                      <Badge tone={d.status === "active" ? "success" : "neutral"}>{d.status === "active" ? "conectado" : "desconectado"}</Badge>
                    </p>
                    <p className="mt-0.5 text-xs text-faint">
                      Agente {d.appVersion ?? "—"} · último envio {relative(d.lastSeenAt)} · conectado em {dateTime(d.createdAt, timeZone)}
                    </p>
                  </div>
                  {d.status === "active" && (
                    <Button variant="danger" onClick={() => revoke(d)} loading={revoking === d.id}>
                      Desconectar
                    </Button>
                  )}
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
    </>
  );
}

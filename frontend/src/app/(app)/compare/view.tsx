"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { LineChart, SERIES_COLORS } from "@/components/charts";
import { ButtonLink, Card, CardHeader, cx, EmptyState, ErrorState, Loading, PageHeader } from "@/components/ui";
import { useUnits } from "@/components/user-context";
import { useApi } from "@/lib/api";
import { date, delta, lapTime } from "@/lib/format";
import type { LapComparison } from "@/types/api";

const CHANNELS: { key: string; label: string; scale?: number; domain?: [number, number]; height?: number }[] = [
  { key: "speed", label: "Velocidade" },
  { key: "throttle", label: "Acelerador (%)", scale: 100, domain: [0, 100], height: 120 },
  { key: "brake", label: "Freio (%)", scale: 100, domain: [0, 100], height: 120 },
  { key: "gear", label: "Marcha", height: 100 },
  { key: "steering", label: "Volante (°)", height: 120 },
];

export function CompareView() {
  const params = useSearchParams();
  const ids = (params.get("laps") ?? "").split(",").filter(Boolean);
  const { units, timeZone } = useUnits();
  const valid = ids.length >= 2 && ids.length <= 4;
  const { data, error, loading, reload } = useApi<LapComparison>(
    valid ? `comparison/laps?lapIds=${ids.join(",")}&channels=speed,throttle,brake,gear,steering&points=600` : null,
  );

  if (!valid) {
    return (
      <>
        <PageHeader title="Comparar voltas" />
        <EmptyState
          title="Selecione de 2 a 4 voltas"
          description="Escolha as voltas no histórico ou nos detalhes de uma sessão e clique em Comparar. A primeira volta selecionada é a referência."
          action={<ButtonLink href="/laps">Ir para o histórico de voltas</ButtonLink>}
        />
      </>
    );
  }

  const conv = units === "imperial" ? 0.621371 : 1;
  const xUnit = data?.axis === "distance" ? "m" : "fração da volta";

  return (
    <>
      <div className="mb-2 text-sm">
        <Link href="/laps" className="text-muted hover:text-text">
          ← Histórico de voltas
        </Link>
      </div>
      <PageHeader title="Comparar voltas" description="A primeira volta é a referência para os deltas." />

      {loading && !data && <Loading />}
      {error && <ErrorState error={error.status === 404 ? new Error("Uma ou mais voltas não foram encontradas.") : error} onRetry={reload} />}

      {data && (
        <div className="space-y-6">
          <Card>
            <div className="-mx-5 overflow-x-auto">
              <table className="fx-table w-full min-w-[640px] text-sm">
                <thead>
                  <tr className="text-left">
                    <th className="px-5 py-2 font-medium">Volta</th>
                    <th className="px-3 py-2 font-medium">Pista · carro</th>
                    <th className="px-3 py-2 text-right font-medium">Tempo</th>
                    <th className="px-3 py-2 text-right font-medium">Δ referência</th>
                    <th className="px-5 py-2 text-right font-medium">Setores</th>
                  </tr>
                </thead>
                <tbody>
                  {data.laps.map((l, i) => (
                    <tr key={l.lapId} className="border-b border-border/60 last:border-0">
                      <td className="px-5 py-2.5">
                        <span className="mr-2 inline-block h-2.5 w-2.5 rounded-full" style={{ background: SERIES_COLORS[i] }} />
                        <Link href={`/sessions/${l.sessionId}`} className="hover:text-accent">
                          Volta {l.lapNumber}
                        </Link>
                        <span className="ml-2 text-xs text-faint">{date(l.sessionStartedAt, timeZone)}</span>
                        {i === 0 && <span className="ml-2 text-xs text-accent">referência</span>}
                      </td>
                      <td className="px-3 py-2.5 capitalize text-muted">
                        {l.track.replace(/[-_]+/g, " ")} · {l.car.replace(/[-_]+/g, " ")}
                      </td>
                      <td className="tabular px-3 py-2.5 text-right font-mono">{lapTime(l.lapTimeMs)}</td>
                      <td
                        className={cx(
                          "tabular px-3 py-2.5 text-right font-mono",
                          i === 0 ? "text-faint" : (l.deltaToReferenceMs ?? 0) > 0 ? "text-danger" : "text-success",
                        )}
                      >
                        {i === 0 ? "—" : delta(l.deltaToReferenceMs)}
                      </td>
                      <td className="tabular px-5 py-2.5 text-right font-mono text-xs text-muted">
                        {l.sectorTimesMs.length ? l.sectorTimesMs.map((s) => (s / 1000).toFixed(3)).join(" · ") : "—"}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {data.sectorDeltasMs.length > 0 && (
              <div className="mt-4 flex flex-wrap gap-2 text-xs">
                {data.sectorDeltasMs.map((d, i) => (
                  <span
                    key={i}
                    className={cx(
                      "tabular rounded-md border px-2 py-1 font-mono",
                      d === null ? "border-border text-faint" : d > 0 ? "border-danger/30 text-danger" : "border-success/30 text-success",
                    )}
                  >
                    S{i + 1} {delta(d)}
                  </span>
                ))}
              </div>
            )}
          </Card>

          <Card>
            <CardHeader title="Traçados" subtitle={data.axis === "distance" ? "Alinhado por distância na pista" : "Alinhado por tempo normalizado (sem dado de distância)"} />
            <div className="space-y-6">
              {CHANNELS.map((c) => {
                const series = data.traces.map((t, i) => ({
                  name: `Volta ${data.laps[i].lapNumber}`,
                  color: SERIES_COLORS[i],
                  x: t.x,
                  y: (t.channels[c.key] ?? []).map((v) => (v === null ? null : v * (c.key === "speed" ? conv : (c.scale ?? 1)))),
                }));
                if (!series.some((s) => s.y.some((v) => v !== null))) return null;
                return (
                  <LineChart
                    key={c.key}
                    yLabel={c.key === "speed" ? (units === "imperial" ? "Velocidade (mph)" : "Velocidade (km/h)") : c.label}
                    xLabel={xUnit}
                    yDomain={c.domain}
                    height={c.height ?? 180}
                    series={series}
                    formatX={(v) => (data.axis === "distance" ? v.toFixed(0) : v.toFixed(2))}
                    formatY={(v) => v.toFixed(c.key === "speed" ? 0 : 0)}
                  />
                );
              })}
            </div>
          </Card>
        </div>
      )}
    </>
  );
}

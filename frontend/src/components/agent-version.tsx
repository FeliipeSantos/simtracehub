import { connection } from "next/server";
import { Suspense } from "react";
import { latestAgentRelease } from "@/lib/agent-release";

/** Version of the agent on this server, beside its menu item. Nothing when there is no package. */
export function AgentVersion() {
  return (
    <Suspense fallback={null}>
      <Badge />
    </Suspense>
  );
}

async function Badge() {
  await connection(); // the package on disk can change without a rebuild
  const release = await latestAgentRelease();
  if (!release) return null;
  return <span className="rounded-[5px] border border-brand/30 px-1.5 py-0.5 font-mono text-[10px] leading-[1.3] text-brand">v{release.version}</span>;
}

import { createReadStream } from "node:fs";
import { Readable } from "node:stream";
import { latestAgentRelease } from "@/lib/agent-release";

/**
 * GET /downloads/agent → latest SimTraceHub Agent package (SimTraceHubAgentSetup-<version>.zip, with the installer inside).
 * Files come from AGENT_DOWNLOADS_DIR (in docker compose: agent/dist mounted read-only).
 */
export async function GET() {
  const release = await latestAgentRelease();
  if (!release) {
    return new Response("Instalador do SimTraceHub Agent ainda não disponível neste servidor.", {
      status: 404,
      headers: { "Content-Type": "text/plain; charset=utf-8" },
    });
  }

  const body = Readable.toWeb(createReadStream(release.path)) as ReadableStream;
  return new Response(body, {
    headers: {
      "Content-Type": "application/zip",
      "Content-Length": String(release.size),
      "Content-Disposition": `attachment; filename="${release.file}"`,
      "Cache-Control": "no-store",
      "X-Content-Type-Options": "nosniff",
    },
  });
}

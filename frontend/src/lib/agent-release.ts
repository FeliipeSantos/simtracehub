import "server-only";
import { readdir, stat } from "node:fs/promises";
import path from "node:path";

/** The newest SimTraceHub Agent package (the installer inside a .zip) on this server (AGENT_DOWNLOADS_DIR). */
export type AgentRelease = { file: string; path: string; version: string; installer: string; size: number; publishedAt: Date };

const PACKAGE = /^SimTraceHubAgentSetup-([\d.]+)\.zip$/;

export async function latestAgentRelease(): Promise<AgentRelease | null> {
  const dir = process.env.AGENT_DOWNLOADS_DIR ?? path.join(/* turbopackIgnore: true */ process.cwd(), "downloads");
  let files: string[];
  try {
    files = (await readdir(dir)).filter((f) => PACKAGE.test(f));
  } catch {
    return null;
  }
  if (files.length === 0) return null;

  // Highest version first (numeric comparison of the dotted version).
  const version = (f: string) => f.match(PACKAGE)![1].split(".").map(Number);
  files.sort((a, b) => {
    const va = version(a);
    const vb = version(b);
    for (let i = 0; i < Math.max(va.length, vb.length); i++) {
      const d = (vb[i] ?? 0) - (va[i] ?? 0);
      if (d !== 0) return d;
    }
    return 0;
  });

  const file = files[0];
  const full = path.join(dir, file);
  const info = await stat(full);
  return { file, path: full, version: file.match(PACKAGE)![1], installer: file.replace(/\.zip$/, ".exe"), size: info.size, publishedAt: info.mtime };
}

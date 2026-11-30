import { NextResponse, type NextRequest } from "next/server";
import { backendFetch, problem } from "@/lib/server/backend";
import { ACCESS_COOKIE, clearAuthCookies, isTrustedMutation, REFRESH_COOKIE, setAuthCookies } from "@/lib/server/session";
import type { AuthResult } from "@/types/api";

/**
 * Authenticated proxy: /bff/api/<path> → API /api/v1/<path>, adding the Bearer token from the httpOnly cookie.
 * On 401 it rotates the refresh token once and retries, so the browser never handles tokens.
 */
// auth has its own BFF; ingestion is device-only; devices are created only by the agent at sign-in.
const BLOCKED_PREFIXES = ["auth/", "ingestion/batches", "devices/register"];

async function handle(req: NextRequest, ctx: { params: Promise<{ path: string[] }> }) {
  const { path } = await ctx.params;
  const joined = path.map(encodeURIComponent).join("/");
  if (BLOCKED_PREFIXES.some((p) => joined.startsWith(p)) && !(req.method === "POST" && joined.endsWith("/reprocess")))
    return problem(404, "Not found");

  if (req.method !== "GET" && !isTrustedMutation(req)) return problem(403, "Forbidden", "Invalid request origin.");

  const target = `/api/v1/${joined}${req.nextUrl.search}`;
  const body = req.method === "GET" || req.method === "HEAD" ? undefined : await req.arrayBuffer();
  const contentType = req.headers.get("content-type") ?? "application/json";

  const send = (accessToken?: string) =>
    backendFetch(target, {
      method: req.method,
      accessToken,
      headers: body ? { "Content-Type": contentType } : undefined,
      body: body && body.byteLength > 0 ? body : undefined,
    });

  let accessToken = req.cookies.get(ACCESS_COOKIE)?.value;
  const refreshToken = req.cookies.get(REFRESH_COOKIE)?.value;
  let refreshed: AuthResult | null = null;

  let upstream: Response;
  try {
    upstream = accessToken ? await send(accessToken) : new Response(null, { status: 401 });

    if (upstream.status === 401 && refreshToken) {
      const r = await backendFetch("/api/v1/auth/refresh", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ refreshToken }),
      });
      if (r.ok) {
        refreshed = (await r.json()) as AuthResult;
        accessToken = refreshed.accessToken;
        upstream = await send(accessToken);
      }
    }
  } catch {
    return problem(502, "Bad gateway", "API indisponível. Tente novamente em instantes.");
  }

  const res = new NextResponse(upstream.status === 204 ? null : upstream.body, {
    status: upstream.status,
    headers: {
      "Content-Type": upstream.headers.get("Content-Type") ?? "application/json",
      "Cache-Control": "no-store",
      ...(upstream.headers.get("X-Correlation-ID") ? { "X-Correlation-ID": upstream.headers.get("X-Correlation-ID")! } : {}),
      // Packed lap telemetry: lets the browser show download progress.
      ...(upstream.headers.get("X-Packed-Bytes") ? { "X-Packed-Bytes": upstream.headers.get("X-Packed-Bytes")! } : {}),
      ...(upstream.headers.get("X-Sample-Count") ? { "X-Sample-Count": upstream.headers.get("X-Sample-Count")! } : {}),
    },
  });
  if (refreshed) setAuthCookies(res, refreshed);
  else if (upstream.status === 401) clearAuthCookies(res);
  return res;
}

export { handle as GET, handle as POST, handle as PATCH, handle as PUT, handle as DELETE };

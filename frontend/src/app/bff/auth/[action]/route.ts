import { NextResponse, type NextRequest } from "next/server";
import { backendFetch, problem } from "@/lib/server/backend";
import { clearAuthCookies, isTrustedMutation, REFRESH_COOKIE, setAuthCookies } from "@/lib/server/session";
import type { AuthResult } from "@/types/api";

/**
 * BFF auth endpoints: /bff/auth/login | register | logout.
 * Tokens returned by the API are moved into httpOnly cookies; only the user profile reaches the browser.
 */
export async function POST(req: NextRequest, ctx: { params: Promise<{ action: string }> }) {
  const { action } = await ctx.params;
  if (!isTrustedMutation(req)) return problem(403, "Forbidden", "Invalid request origin.");

  if (action === "logout") {
    const refreshToken = req.cookies.get(REFRESH_COOKIE)?.value;
    if (refreshToken) {
      await backendFetch("/api/v1/auth/logout", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ refreshToken }),
      }).catch(() => undefined);
    }
    const res = new NextResponse(null, { status: 204 });
    clearAuthCookies(res);
    return res;
  }

  if (action !== "login" && action !== "register") return problem(404, "Not found");

  let body: unknown;
  try {
    body = await req.json();
  } catch {
    return problem(400, "Bad request", "Invalid JSON.");
  }

  const upstream = await backendFetch(`/api/v1/auth/${action}`, {
    method: "POST",
    headers: { "Content-Type": "application/json", "X-Forwarded-For": req.headers.get("x-forwarded-for") ?? "" },
    body: JSON.stringify(body),
  }).catch(() => null);

  if (!upstream) return problem(502, "Bad gateway", "API indisponível. Tente novamente em instantes.");
  if (!upstream.ok) {
    return new NextResponse(upstream.body, {
      status: upstream.status,
      headers: { "Content-Type": upstream.headers.get("Content-Type") ?? "application/problem+json" },
    });
  }

  const auth = (await upstream.json()) as AuthResult;
  const res = NextResponse.json({ user: auth.user }, { status: upstream.status });
  setAuthCookies(res, auth);
  return res;
}

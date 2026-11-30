import "server-only";
import type { NextRequest, NextResponse } from "next/server";
import type { AuthResult } from "@/types/api";

/**
 * Tokens live in httpOnly cookies set by the BFF route handlers; browser JavaScript never sees them.
 * The refresh cookie is scoped to /bff so it is only sent to the BFF, never to page requests.
 */
export const ACCESS_COOKIE = "sth_at";
export const REFRESH_COOKIE = "sth_rt";
/** Non-sensitive marker read by proxy.ts to decide whether to show app routes or the login page. */
export const SESSION_HINT_COOKIE = "sth_session";

const secure = process.env.COOKIE_SECURE === "true";

export function setAuthCookies(res: NextResponse, auth: AuthResult) {
  const now = Date.now();
  const accessMaxAge = Math.max(0, Math.floor((Date.parse(auth.accessTokenExpiresAt) - now) / 1000));
  const refreshMaxAge = Math.max(0, Math.floor((Date.parse(auth.refreshTokenExpiresAt) - now) / 1000));

  res.cookies.set(ACCESS_COOKIE, auth.accessToken, {
    httpOnly: true, secure, sameSite: "lax", path: "/bff", maxAge: accessMaxAge,
  });
  res.cookies.set(REFRESH_COOKIE, auth.refreshToken, {
    httpOnly: true, secure, sameSite: "strict", path: "/bff", maxAge: refreshMaxAge,
  });
  res.cookies.set(SESSION_HINT_COOKIE, "1", {
    httpOnly: true, secure, sameSite: "lax", path: "/", maxAge: refreshMaxAge,
  });
}

export function clearAuthCookies(res: NextResponse) {
  for (const [name, path] of [[ACCESS_COOKIE, "/bff"], [REFRESH_COOKIE, "/bff"], [SESSION_HINT_COOKIE, "/"]] as const) {
    res.cookies.set(name, "", { httpOnly: true, secure, sameSite: "lax", path, maxAge: 0 });
  }
}

/**
 * CSRF defence for state-changing BFF calls: same-origin Origin header plus a custom header
 * (cross-site forms cannot set custom headers). Combined with SameSite cookies.
 */
export function isTrustedMutation(req: NextRequest): boolean {
  if (req.headers.get("x-requested-with") !== "simtracehub") return false;
  const origin = req.headers.get("origin");
  if (!origin) return true; // same-origin fetches may omit Origin on GET-like requests
  const host = req.headers.get("x-forwarded-host") ?? req.headers.get("host");
  try {
    return new URL(origin).host === host;
  } catch {
    return false;
  }
}

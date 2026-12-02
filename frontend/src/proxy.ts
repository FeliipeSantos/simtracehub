import { NextResponse, type NextRequest } from "next/server";
import { registrationEnabled } from "@/lib/server/registration";

// Optimistic route protection only: real authorization happens in the API on every call.
const SESSION_HINT_COOKIE = "sth_session";
const APP_PREFIXES = ["/dashboard", "/sessions", "/leaderboards", "/progress", "/laps", "/compare", "/profile", "/devices", "/settings", "/download-agent"];
const AUTH_PAGES = ["/login", "/register"];

export function proxy(request: NextRequest) {
  const { pathname, search } = request.nextUrl;
  const hasSession = request.cookies.has(SESSION_HINT_COOKIE);

  if (!hasSession && APP_PREFIXES.some((p) => pathname === p || pathname.startsWith(`${p}/`))) {
    const url = new URL("/login", request.url);
    url.searchParams.set("next", `${pathname}${search}`);
    return NextResponse.redirect(url);
  }

  if (hasSession && AUTH_PAGES.includes(pathname)) {
    return NextResponse.redirect(new URL("/dashboard", request.url));
  }

  // The landing page (app/page.tsx) is hidden for now: "/" always goes to the sign-in page.
  if (pathname === "/" || (pathname === "/register" && !registrationEnabled())) {
    return NextResponse.redirect(new URL("/login", request.url));
  }

  return NextResponse.next();
}

export const config = {
  matcher: [
    "/",
    "/dashboard/:path*",
    "/sessions/:path*",
    "/leaderboards/:path*",
    "/progress/:path*",
    "/laps/:path*",
    "/compare/:path*",
    "/profile/:path*",
    "/devices/:path*",
    "/settings/:path*",
    "/download-agent",
    "/login",
    "/register",
  ],
};

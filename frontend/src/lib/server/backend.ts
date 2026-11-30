import "server-only";

/** Base URL of SimTraceHub Cloud API, reachable from the Next.js server (not from the browser). */
export function apiBaseUrl(): string {
  return (process.env.API_BASE_URL ?? "http://localhost:5080").replace(/\/+$/, "");
}

export async function backendFetch(path: string, init: RequestInit & { accessToken?: string } = {}): Promise<Response> {
  const { accessToken, headers, ...rest } = init;
  const h = new Headers(headers);
  if (accessToken) h.set("Authorization", `Bearer ${accessToken}`);
  if (!h.has("Accept")) h.set("Accept", "application/json");
  return fetch(`${apiBaseUrl()}${path}`, { ...rest, headers: h, cache: "no-store" });
}

export function problem(status: number, title: string, detail?: string) {
  return Response.json({ status, title, detail }, { status, headers: { "Content-Type": "application/problem+json" } });
}

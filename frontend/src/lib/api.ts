"use client";

import { useCallback, useEffect, useState } from "react";
import type { ProblemDetails } from "@/types/api";
import { translate } from "./messages";

export class ApiError extends Error {
  constructor(
    public status: number,
    public problem: ProblemDetails,
  ) {
    super(translate(problem.detail || problem.title) || `Erro ${status}`);
  }

  /** First message for a field, from RFC 7807 validation errors (case-insensitive key), in Portuguese. */
  field(name: string): string | undefined {
    const errors = this.problem.errors ?? {};
    const key = Object.keys(errors).find((k) => k.toLowerCase() === name.toLowerCase());
    return key ? translate(errors[key]?.[0]) : undefined;
  }
}

const MUTATION_HEADERS = { "X-Requested-With": "simtracehub" };

async function parse<T>(res: Response): Promise<T> {
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  const data = text ? JSON.parse(text) : undefined;
  if (!res.ok) {
    if (res.status === 401 && typeof window !== "undefined" && !window.location.pathname.startsWith("/login")) {
      // Session is gone: full reload to /login on purpose, discarding all client state of the old session.
      // eslint-disable-next-line @next/next/no-location-assign-relative-destination
      window.location.href = `/login?next=${encodeURIComponent(window.location.pathname + window.location.search)}`;
    }
    throw new ApiError(res.status, (data as ProblemDetails) ?? { title: res.statusText });
  }
  return data as T;
}

/** Calls the API through the BFF (/bff/api/...). Paths are relative to /api/v1. */
export async function api<T>(path: string, init: { method?: string; body?: unknown; signal?: AbortSignal } = {}): Promise<T> {
  const method = init.method ?? "GET";
  let res: Response;
  try {
    res = await fetch(`/bff/api/${path.replace(/^\/+/, "")}`, {
      method,
      signal: init.signal,
      credentials: "same-origin",
      headers: {
        ...(method !== "GET" ? MUTATION_HEADERS : {}),
        ...(init.body !== undefined ? { "Content-Type": "application/json" } : {}),
      },
      body: init.body !== undefined ? JSON.stringify(init.body) : undefined,
    });
  } catch (e) {
    if ((e as Error).name === "AbortError") throw e;
    throw new ApiError(0, { title: "Sem conexão", detail: "Não foi possível falar com o servidor." });
  }
  return parse<T>(res);
}

export async function authAction<T>(action: "login" | "register" | "logout", body?: unknown): Promise<T> {
  const res = await fetch(`/bff/auth/${action}`, {
    method: "POST",
    credentials: "same-origin",
    headers: { ...MUTATION_HEADERS, "Content-Type": "application/json" },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  if (!res.ok && res.status === 401) {
    const data = (await res.json().catch(() => ({}))) as ProblemDetails;
    throw new ApiError(401, data);
  }
  return parse<T>(res);
}

export type Resource<T> = {
  data: T | undefined;
  error: ApiError | undefined;
  loading: boolean;
  reload: () => void;
};

/**
 * Minimal data-fetching hook with loading/error states and request cancellation. Pass null to skip.
 * Loading is derived from "the latest settled request is not the current one", so no state is set
 * synchronously inside the effect. Previous data stays visible while reloading (no flicker on pagination).
 */
export function useApi<T>(path: string | null): Resource<T> {
  const [nonce, setNonce] = useState(0);
  const key = path === null ? null : `${path}#${nonce}`;
  const [state, setState] = useState<{ key: string | null; data?: T; error?: ApiError }>({ key: null });

  useEffect(() => {
    if (key === null || path === null) return;
    const controller = new AbortController();
    api<T>(path, { signal: controller.signal })
      .then((data) => setState({ key, data }))
      .catch((e) => {
        if ((e as Error).name !== "AbortError") setState((s) => ({ key, data: s.data, error: e as ApiError }));
      });
    return () => controller.abort();
  }, [key, path]);

  const reload = useCallback(() => setNonce((n) => n + 1), []);
  const loading = key !== null && state.key !== key;
  return { data: state.data, error: loading ? undefined : state.error, loading, reload };
}

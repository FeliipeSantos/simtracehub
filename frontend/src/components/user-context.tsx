"use client";

import { createContext, useContext, useEffect, type ReactNode } from "react";
import { useApi, type Resource } from "@/lib/api";
import { applyAccent } from "@/lib/accent";
import type { UserDto } from "@/types/api";

const UserContext = createContext<Resource<UserDto> | null>(null);

/** Loads the signed-in user once for the whole app shell. */
export function UserProvider({ children }: { children: ReactNode }) {
  const user = useApi<UserDto>("users/me");
  const accent = user.data?.accentColor;
  useEffect(() => {
    if (accent) applyAccent(accent);
  }, [accent]);
  return <UserContext value={user}>{children}</UserContext>;
}

export function useUser(): Resource<UserDto> {
  const ctx = useContext(UserContext);
  if (!ctx) throw new Error("useUser must be used within UserProvider");
  return ctx;
}

export function useUnits() {
  const { data } = useUser();
  return { units: data?.units ?? "metric", timeZone: data?.timeZone ?? "UTC" } as const;
}

import { AgentVersion } from "@/components/agent-version";
import { AppShell } from "@/components/app-shell";
import { SourceLink } from "@/components/source-link";
import { UserProvider } from "@/components/user-context";

/** Authenticated area. Access is gated by proxy.ts (optimistic) and by the API on every call. */
export default function AppLayout({ children }: { children: React.ReactNode }) {
  return (
    <UserProvider>
      <AppShell version={<AgentVersion />} footer={<SourceLink className="mt-3 block text-center text-xs text-faint hover:text-text" />}>{children}</AppShell>
    </UserProvider>
  );
}

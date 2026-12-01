import Link from "next/link";
import { SourceLink } from "@/components/source-link";
import { Logo } from "@/components/ui";

export default function AuthLayout({ children }: { children: React.ReactNode }) {
  return (
    <div className="app-bg relative flex min-h-screen flex-col">
      <header className="relative px-6 py-5">
        <Link href="/">
          <Logo color="var(--brand)" />
        </Link>
      </header>
      <main className="relative flex flex-1 items-center justify-center px-4 pb-16">
        <div className="w-full max-w-sm fx-card p-7 shadow-2xl shadow-black/40 backdrop-blur">
          {children}
        </div>
      </main>
      <footer className="relative pb-6 text-center">
        <SourceLink className="text-xs text-faint hover:text-text" />
      </footer>
    </div>
  );
}

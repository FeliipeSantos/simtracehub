import type { Metadata } from "next";
import "./globals.css";

export const metadata: Metadata = {
  title: { default: "SimTraceHub", template: "%s · SimTraceHub" },
  description: "Plataforma de telemetria e análise de desempenho para sim racing.",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="pt-BR">
      <body className="min-h-screen bg-bg text-text">{children}</body>
    </html>
  );
}

import type { Metadata } from "next";
import { Suspense } from "react";
import { LogoMark } from "@/components/ui";
import { AuthForm } from "../auth-form";

export const metadata: Metadata = { title: "Criar conta" };

export default function RegisterPage() {
  return (
    <>
      <div className="mb-7 text-center">
        <LogoMark className="mx-auto mb-4 h-9 w-9" color="var(--brand)" />
        <h1 className="text-[28px] leading-tight font-bold">Cadastrar-se</h1>
        <p className="mt-2 text-[15px] text-muted">Junte-se ao sistema de telemetria SimTraceHub</p>
      </div>
      <Suspense>
        <AuthForm mode="register" />
      </Suspense>
    </>
  );
}

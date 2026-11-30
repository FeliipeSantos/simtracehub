import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthForm } from "../auth-form";

export const metadata: Metadata = { title: "Criar conta" };

export default function RegisterPage() {
  return (
    <>
      <h1 className="text-xl font-semibold">Criar conta</h1>
      <p className="mb-6 mt-1 text-sm text-muted">Comece no plano Free. Sem cartão de crédito.</p>
      <Suspense>
        <AuthForm mode="register" />
      </Suspense>
    </>
  );
}

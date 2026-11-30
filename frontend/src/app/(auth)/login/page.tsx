import type { Metadata } from "next";
import { connection } from "next/server";
import { Suspense } from "react";
import { registrationEnabled } from "@/lib/server/registration";
import { AuthForm } from "../auth-form";

export const metadata: Metadata = { title: "Entrar" };

/** REGISTRATION_ENABLED is a run-time setting: read it per request, never at build time. */
async function LoginForm() {
  await connection();
  return <AuthForm mode="login" canRegister={registrationEnabled()} />;
}

export default function LoginPage() {
  return (
    <>
      <h1 className="text-xl font-semibold">Entrar</h1>
      <p className="mb-6 mt-1 text-sm text-muted">Acesse sua telemetria e seus históricos de volta.</p>
      <Suspense>
        <LoginForm />
      </Suspense>
    </>
  );
}

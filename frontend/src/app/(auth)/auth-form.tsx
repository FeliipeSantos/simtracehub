"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState, useSyncExternalStore, type FormEvent } from "react";
import { ApiError, authAction } from "@/lib/api";
import { Button, Field, Select } from "@/components/ui";
import { countries } from "@/lib/countries";

const noSubscription = () => () => undefined;

/** Only allow same-site relative redirects after login (prevents open redirects). */
function safeNext(next: string | null): string {
  return next && next.startsWith("/") && !next.startsWith("//") ? next : "/dashboard";
}

export function AuthForm({ mode, canRegister = true }: { mode: "login" | "register"; canRegister?: boolean }) {
  const router = useRouter();
  const params = useSearchParams();
  const register = mode === "register";
  // Only in the browser: the country names and their order come from its own language data.
  const inBrowser = useSyncExternalStore(noSubscription, () => true, () => false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<ApiError | null>(null);

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    if (register && form.get("password") !== form.get("confirmPassword")) {
      setError(new ApiError(400, { errors: { confirmPassword: ["As senhas não conferem."] } }));
      return;
    }
    setLoading(true);
    setError(null);
    try {
      await authAction(mode, {
        email: form.get("email"),
        password: form.get("password"),
        ...(mode === "register" ? { displayName: form.get("displayName"), country: form.get("country") || null } : {}),
      });
      router.replace(safeNext(params.get("next")));
      router.refresh();
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, { detail: "Erro inesperado." }));
      setLoading(false);
    }
  }

  const general =
    error && !error.problem.errors
      ? error.status === 401
        ? "E-mail ou senha inválidos."
        : error.problem.code === "registration_disabled"
          ? "Novos cadastros estão desabilitados no momento."
        : error.status === 409
          ? "Já existe uma conta com este e-mail."
          : error.status === 429
            ? "Muitas tentativas. Aguarde um minuto."
            : error.message
      : null;

  return (
    <form onSubmit={onSubmit} className="space-y-4" noValidate>
      {mode === "register" && (
        <Field label="Nome de exibição" placeholder="Sim Racer" name="displayName" autoComplete="nickname" required minLength={2} maxLength={60} error={error?.field("displayName")} />
      )}
      <Field
        label={register ? "Endereço de e-mail" : "E-mail"}
        placeholder={register ? "voce@exemplo.com" : undefined}
        name="email"
        type="email"
        autoComplete="email"
        required
        error={error?.field("email")}
      />
      {register && (
        <Select label="País" name="country" autoComplete="country" defaultValue="" error={error?.field("country")}>
          <option value="">Selecionar país (opcional)</option>
          {inBrowser &&
            countries().map((c) => (
              <option key={c.code} value={c.code}>
                {c.name}
              </option>
            ))}
        </Select>
      )}
      <Field
        label="Senha"
        placeholder={register ? "••••••••" : undefined}
        name="password"
        type="password"
        autoComplete={mode === "login" ? "current-password" : "new-password"}
        required
        minLength={mode === "register" ? 10 : undefined}
        hint={mode === "register" ? "Mínimo de 10 caracteres, com letras e números." : undefined}
        error={error?.field("password")}
      />
      {register && (
        <Field
          label="Confirmar senha"
          placeholder="••••••••"
          name="confirmPassword"
          type="password"
          autoComplete="new-password"
          required
          error={error?.field("confirmPassword")}
        />
      )}
      {general && (
        <p className="rounded-lg border border-danger/30 bg-danger/10 px-3 py-2 text-sm text-danger" role="alert">
          {general}
        </p>
      )}
      <Button type="submit" variant={register ? "outline" : "primary"} className="w-full py-2.5" loading={loading}>
        {mode === "login" ? "Entrar" : "Criar conta"}
      </Button>
      {(mode === "register" || canRegister) && (
      <p className="text-center text-sm text-muted">
        {mode === "login" ? (
          <>
            Ainda não tem conta?{" "}
            <Link href="/register" className="text-accent hover:underline">
              Cadastre-se
            </Link>
          </>
        ) : (
          <>
            Já tem cadastro?{" "}
            <Link href="/login" className="text-accent hover:underline">
              Entrar
            </Link>
          </>
        )}
      </p>
      )}
      {register && (
        <p className="text-center text-sm">
          <Link href="/" className="font-semibold text-text hover:underline">
            Voltar à página inicial
          </Link>
        </p>
      )}
    </form>
  );
}

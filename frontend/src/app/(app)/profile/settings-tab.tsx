"use client";

import { useRouter } from "next/navigation";
import { useMemo, useState, type FormEvent, type ReactNode } from "react";
import { cx, Spinner } from "@/components/ui";
import { ACCENTS, applyAccent, type Accent } from "@/lib/accent";
import { api, ApiError, authAction } from "@/lib/api";
import type { UserDto } from "@/types/api";
import { countries } from "@/lib/countries";

type Status = { tone: "success" | "danger"; text: string } | null;

const INPUT =
  "min-h-11 w-full rounded-[10px] border border-border-strong bg-bg px-[.9rem] py-[.55rem] text-sm leading-[1.6] text-text transition-[border-color,box-shadow] outline-none focus:border-brand focus:shadow-[0_0_0_3px_color-mix(in_srgb,_var(--brand)_12%,_transparent)]";
const LABEL = "mb-[.4rem] block text-[.8rem] leading-[1.6] font-semibold text-faint";
const SAVE =
  "inline-flex min-h-11 items-center justify-center gap-2 rounded-[10px] bg-[#ededed] px-[18px] text-sm leading-[1.6] font-semibold text-[#121213] transition-shadow hover:enabled:shadow-[0_6px_22px_#ededed2e] disabled:cursor-not-allowed disabled:bg-[#ffffff12] disabled:text-muted max-sm:w-full";

const SECTIONS = [
  { id: "perfil", label: "Perfil" },
  { id: "cor", label: "Cor" },
  { id: "preferencias", label: "Preferências" },
  { id: "notificacoes", label: "Notificações por e-mail" },
  { id: "privacidade", label: "Privacidade" },
  { id: "seguranca", label: "Segurança" },
];

/** Saves a partial profile update and reports the result in the card. */
function useSaver(reload: () => void) {
  const [status, setStatus] = useState<Status>(null);
  const [busy, setBusy] = useState(false);
  async function save(body: Record<string, unknown>, ok: string) {
    setBusy(true);
    setStatus(null);
    try {
      await api<UserDto>("users/me", { method: "PATCH", body });
      setStatus({ tone: "success", text: ok });
      reload();
      return true;
    } catch (err) {
      setStatus({ tone: "danger", text: (err as ApiError).message });
      return false;
    } finally {
      setBusy(false);
    }
  }
  return { status, busy, save, setStatus };
}

export function SettingsTab({ user, reload }: { user: UserDto; reload: () => void }) {
  return (
    <div>
      <nav className="mb-4 flex gap-2 overflow-x-auto [scrollbar-width:none] md:hidden" aria-label="Seções das configurações">
        {SECTIONS.map((s) => (
          <a
            key={s.id}
            href={`#${s.id}`}
            className="inline-flex shrink-0 items-center rounded-full border border-border px-[.9rem] py-[.4rem] text-[.85rem] font-medium text-muted transition-colors hover:text-white"
          >
            {s.label}
          </a>
        ))}
      </nav>
      {/* Two columns when there is room, so the cards fill the page. */}
      <div className="gap-3 2xl:columns-2">
      <ProfileCard user={user} reload={reload} />
      <ColorCard user={user} reload={reload} />
      <PreferencesCard user={user} reload={reload} />
      <EmailCard user={user} reload={reload} />
      <PrivacyCard user={user} reload={reload} />
      <SecurityCard />
      </div>
    </div>
  );
}

function Card({ id, title, sub, children }: { id: string; title: string; sub?: ReactNode; children: ReactNode }) {
  return (
    <section id={id} className="fx-card mb-3 scroll-mt-6 break-inside-avoid p-[22px]">
      <h2 className={cx("text-lg leading-[1.25] font-bold text-text", sub ? "" : "mb-3")}>{title}</h2>
      {sub && <p className="mt-[.1rem] mb-4 text-[.82rem] leading-[1.6] text-faint">{sub}</p>}
      {children}
    </section>
  );
}

function Alert({ status }: { status: Status }) {
  if (!status) return null;
  return (
    <div
      role={status.tone === "danger" ? "alert" : "status"}
      className={cx(
        "mb-5 flex items-center gap-3 rounded-xl border px-[1.1rem] py-[.85rem] text-[.92rem]",
        status.tone === "success" ? "border-[#4cc38a66] bg-[#4cc38a1f] text-[#4cc38a]" : "border-[#e5484d66] bg-[#e5484d1f] text-[#e5484d]",
      )}
    >
      {status.text}
    </div>
  );
}

/** Row: title + description on the left, control on the right. */
function Row({ title, desc, hint, children }: { title: string; desc: ReactNode; hint?: string; children: ReactNode }) {
  return (
    <div className="flex items-center justify-between gap-6 border-t border-border py-[.85rem] first:border-t-0 last:pb-0 max-md:flex-col max-md:items-stretch max-md:gap-[.65rem]">
      <div className="min-w-0">
        <div className="text-[.92rem] leading-[1.6] font-semibold text-white">{title}</div>
        <p className="mt-[.15rem] text-[.85rem] leading-[1.6] text-muted">{desc}</p>
        {hint && <p className="mt-[.2rem] text-[.78rem] leading-[1.5] text-faint max-md:hidden">{hint}</p>}
      </div>
      <div className="shrink-0">{children}</div>
    </div>
  );
}

function Segmented<T extends string>({
  name,
  value,
  options,
  disabled,
  onChange,
}: {
  name: string;
  value: T;
  options: { value: T; label: string }[];
  disabled?: boolean;
  onChange: (v: T) => void;
}) {
  return (
    <div className="grid auto-cols-fr grid-flow-col gap-1 rounded-xl border border-border bg-bg p-1" role="radiogroup">
      {options.map((o) => (
        <label key={o.value} className="cursor-pointer">
          <input
            type="radio"
            name={name}
            value={o.value}
            checked={value === o.value}
            disabled={disabled}
            onChange={() => onChange(o.value)}
            className="peer sr-only"
          />
          <span className="block rounded-[9px] px-[1.1rem] py-[.45rem] border border-transparent text-center text-[.88rem] leading-[1.6] font-semibold text-faint transition-colors peer-checked:border-brand/40 peer-checked:bg-brand/15 peer-checked:text-brand peer-focus-visible:outline-2 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-[#ededed]">
            {o.label}
          </span>
        </label>
      ))}
    </div>
  );
}

/* ───────────── Perfil ───────────── */

function ProfileCard({ user, reload }: { user: UserDto; reload: () => void }) {
  const list = useMemo(() => countries(), []);
  const [name, setName] = useState(user.displayName);
  const [country, setCountry] = useState(user.country ?? "");
  const { status, busy, save } = useSaver(reload);
  const dirty = name.trim() !== user.displayName || country !== (user.country ?? "");

  async function submit(e: FormEvent) {
    e.preventDefault();
    await save({ displayName: name.trim(), country }, "Perfil salvo.");
  }

  return (
    <Card id="perfil" title="Perfil" sub="Sua identidade pública nas classificações e sessões.">
      <Alert status={status} />
      <form onSubmit={submit}>
        <div className="grid gap-4 md:grid-cols-2">
          <div>
            <label className={LABEL} htmlFor="displayName">
              Nome de exibição
            </label>
            <input id="displayName" className={INPUT} value={name} onChange={(e) => setName(e.target.value)} required minLength={2} maxLength={60} />
          </div>
          <div>
            <label className={LABEL} htmlFor="country">
              País / região
            </label>
            <select id="country" className={cx(INPUT, "appearance-auto")} value={country} onChange={(e) => setCountry(e.target.value)}>
              <option value="">Selecionar país (opcional)</option>
              {list.map((c) => (
                <option key={c.code} value={c.code}>
                  {c.name}
                </option>
              ))}
            </select>
          </div>
          <div className="md:col-span-2">
            <label className={LABEL} htmlFor="email">
              E-mail
            </label>
            <div className="flex items-center gap-[.65rem] rounded-[10px] border border-[#ffffff0d] bg-[rgba(24,24,25,0.5)] px-[.9rem] py-[.65rem] text-[.8rem] leading-[1.6] text-muted">
              <svg className="shrink-0 max-md:hidden" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
                <rect x="3" y="11" width="18" height="11" rx="2" ry="2" />
                <path d="M7 11V7a5 5 0 0 1 10 0v4" />
              </svg>
              <input id="email" type="email" value={user.email} readOnly disabled className="min-w-0 flex-1 cursor-not-allowed border-0 bg-transparent p-0 text-[.95rem] text-inherit outline-none" />
              <span className="whitespace-nowrap max-md:hidden">Não pode ser alterado aqui</span>
            </div>
          </div>
        </div>
        <div className="mt-4 border-t border-border pt-4">
          <button type="submit" className={SAVE} disabled={!dirty || busy || name.trim().length < 2}>
            {busy && <Spinner className="h-4 w-4" />}
            Salvar perfil
          </button>
        </div>
      </form>
    </Card>
  );
}

/* ───────────── Cor ───────────── */

function ColorCard({ user, reload }: { user: UserDto; reload: () => void }) {
  const { status, busy, save } = useSaver(reload);
  const [choice, setChoice] = useState<Accent | null>(null);
  const current = choice ?? user.accentColor;

  async function pick(accent: Accent) {
    setChoice(accent);
    applyAccent(accent); // at once; back to the saved one if it could not be saved
    if (!(await save({ accentColor: accent }, "Cor atualizada."))) {
      setChoice(null);
      applyAccent(user.accentColor);
    }
  }

  return (
    <Card id="cor" title="Cor" sub="Cor de destaque do site para a sua conta.">
      {status?.tone === "danger" && <Alert status={status} />}
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-4" role="radiogroup" aria-label="Cor de destaque">
        {ACCENTS.map((a) => (
          <label
            key={a.value}
            data-accent={a.value}
            className={cx(
              "flex min-h-11 items-center gap-2.5 rounded-xl border px-3 py-2 text-sm font-semibold transition-colors has-[input:focus-visible]:outline-2 has-[input:focus-visible]:outline-offset-2 has-[input:focus-visible]:outline-[#ededed]",
              busy ? "cursor-wait" : "cursor-pointer",
              current === a.value ? "border-brand/50 bg-brand/10 text-text" : "border-border bg-bg text-muted hover:border-border-strong hover:text-text",
            )}
          >
            <input type="radio" name="accent" className="sr-only" checked={current === a.value} disabled={busy} onChange={() => pick(a.value)} />
            <span className="h-5 w-5 shrink-0 rounded-full bg-brand" aria-hidden />
            {a.label}
          </label>
        ))}
      </div>
    </Card>
  );
}

/* ───────────── Preferências ───────────── */

function PreferencesCard({ user, reload }: { user: UserDto; reload: () => void }) {
  const { status, busy, save } = useSaver(reload);
  const timeZones = useMemo(() => {
    try {
      return Intl.supportedValuesOf("timeZone");
    } catch {
      return ["UTC", "America/Sao_Paulo"];
    }
  }, []);

  return (
    <Card id="preferencias" title="Preferências" sub="Como o SimTraceHub exibe seus dados.">
      <Alert status={status} />
      <div>
        <Row title="Unidades" desc="Usado na página de análise de voltas." hint={user.units === "imperial" ? "mph, °F, psi, in" : "km/h, °C, kPa, mm"}>
          <Segmented
            name="units"
            value={user.units}
            disabled={busy}
            options={[
              { value: "metric", label: "Métrico" },
              { value: "imperial", label: "Imperial" },
            ]}
            onChange={(v) => save({ units: v }, "Unidades atualizadas.")}
          />
        </Row>
        <Row title="Idioma" desc="Idioma da interface do SimTraceHub.">
          <select className={cx(INPUT, "w-auto")} value="pt-BR" onChange={() => undefined} aria-label="Idioma">
            <option value="pt-BR">Português (Brasil)</option>
          </select>
        </Row>
        <Row title="Fuso horário" desc="Usado nas datas e horários das sessões.">
          <select
            className={cx(INPUT, "w-auto max-w-[260px] min-w-[200px]")}
            value={user.timeZone}
            disabled={busy}
            aria-label="Fuso horário"
            onChange={(e) => save({ timeZone: e.target.value }, "Fuso horário atualizado.")}
          >
            {!timeZones.includes(user.timeZone) && <option value={user.timeZone}>{user.timeZone}</option>}
            {timeZones.map((tz) => (
              <option key={tz} value={tz}>
                {tz}
              </option>
            ))}
          </select>
        </Row>
      </div>
    </Card>
  );
}

/* ───────────── Notificações por e-mail ───────────── */

const YES_NO = [
  { value: "yes" as const, label: "Sim" },
  { value: "no" as const, label: "Não" },
];

function EmailCard({ user, reload }: { user: UserDto; reload: () => void }) {
  const { status, busy, save } = useSaver(reload);
  return (
    <Card id="notificacoes" title="Notificações por e-mail" sub="Escolha quais notificações o SimTraceHub também envia para o seu e-mail.">
      <Alert status={status} />
      <div>
        <Row title="E-mails do sistema" desc="Novidades, anúncios e novas versões do SimTraceHub Agent.">
          <Segmented
            name="emailSystem"
            value={user.emailSystem ? "yes" : "no"}
            options={YES_NO}
            disabled={busy}
            onChange={(v) => save({ emailSystem: v === "yes" }, "Preferência de e-mail salva.")}
          />
        </Row>
        <Row title="E-mails pessoais" desc="Recordes perdidos, pedidos para entrar na equipe e respostas do suporte.">
          <Segmented
            name="emailPersonal"
            value={user.emailPersonal ? "yes" : "no"}
            options={YES_NO}
            disabled={busy}
            onChange={(v) => save({ emailPersonal: v === "yes" }, "Preferência de e-mail salva.")}
          />
        </Row>
      </div>
    </Card>
  );
}

/* ───────────── Privacidade ───────────── */

function PrivacyCard({ user, reload }: { user: UserDto; reload: () => void }) {
  const { status, busy, save } = useSaver(reload);
  const options = [
    {
      value: true,
      title: "Pública",
      desc: "Compartilhada nas classificações gerais e na comparação de voltas com outros pilotos.",
      icon: (
        <>
          <circle cx="12" cy="12" r="10" />
          <line x1="2" y1="12" x2="22" y2="12" />
          <path d="M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z" />
        </>
      ),
    },
    {
      value: false,
      title: "Privado",
      desc: "Visível apenas para você e oculta das classificações gerais.",
      icon: (
        <>
          <rect x="3" y="11" width="18" height="11" rx="2" ry="2" />
          <path d="M7 11V7a5 5 0 0 1 10 0v4" />
        </>
      ),
    },
  ];
  return (
    <Card id="privacidade" title="Privacidade da telemetria" sub="Visibilidade das suas voltas válidas para outros pilotos.">
      <Alert status={status} />
      <div className="grid gap-3 md:grid-cols-2" role="radiogroup" aria-label="Visibilidade das voltas">
        {options.map((o) => (
          <label
            key={o.title}
            className={cx(
              "flex cursor-pointer flex-col gap-[.4rem] rounded-xl border bg-bg p-4 transition-colors has-[input:focus-visible]:outline-2 has-[input:focus-visible]:outline-offset-2 has-[input:focus-visible]:outline-[#ededed]",
              user.shareLaps === o.value ? "border-brand/40 bg-brand/10" : "border-border hover:border-border-strong",
            )}
          >
            <input
              type="radio"
              name="visibility"
              className="sr-only"
              checked={user.shareLaps === o.value}
              disabled={busy}
              onChange={() => save({ shareLaps: o.value }, o.value ? "Suas voltas agora são públicas." : "Suas voltas agora são privadas.")}
            />
            <span className="flex items-center gap-2 leading-[1.6] font-semibold text-white">
              <svg className="shrink-0 max-md:hidden" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
                {o.icon}
              </svg>
              {o.title}
            </span>
            <span className={cx("text-[.82rem] leading-[1.45]", user.shareLaps === o.value ? "text-muted" : "text-faint")}>{o.desc}</span>
          </label>
        ))}
      </div>
    </Card>
  );
}

/* ───────────── Segurança ───────────── */

function SecurityCard() {
  const router = useRouter();
  const [pwBusy, setPwBusy] = useState(false);
  const [pwError, setPwError] = useState<ApiError | null>(null);
  const [agentsBusy, setAgentsBusy] = useState(false);
  const [status, setStatus] = useState<Status>(null);

  async function changePassword(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    if (form.get("newPassword") !== form.get("confirm")) {
      setPwError(new ApiError(400, { errors: { confirm: ["As senhas não conferem."] } }));
      return;
    }
    setPwBusy(true);
    setPwError(null);
    try {
      await api("users/me/password", {
        method: "POST",
        body: { currentPassword: form.get("currentPassword"), newPassword: form.get("newPassword") },
      });
      // Every session is revoked on password change: sign in again.
      await authAction("logout").catch(() => undefined);
      router.replace("/login?changed=1");
    } catch (err) {
      setPwError(err as ApiError);
      setPwBusy(false);
    }
  }

  async function disconnectAgents() {
    if (!window.confirm("Desconectar todos os agentes desktop? Cada agente precisará ser autorizado novamente.")) return;
    setAgentsBusy(true);
    setStatus(null);
    try {
      const r = await api<{ revoked: number }>("devices/revoke-all", { method: "POST" });
      setStatus({
        tone: "success",
        text: r.revoked === 0 ? "Nenhum agente estava conectado." : r.revoked === 1 ? "1 agente desconectado." : `${r.revoked} agentes desconectados.`,
      });
    } catch (err) {
      setStatus({ tone: "danger", text: (err as ApiError).message });
    } finally {
      setAgentsBusy(false);
    }
  }

  const fieldError = (name: string) => pwError?.field(name);

  return (
    <Card id="seguranca" title="Segurança" sub="Sua senha e agentes desktop conectados.">
      <Alert status={status} />
      <details className="group">
        <summary className="flex cursor-pointer list-none flex-col items-stretch gap-[.65rem] py-[.85rem] md:flex-row md:items-center md:justify-between md:gap-6 [&::-webkit-details-marker]:hidden">
          <div>
            <div className="text-[.92rem] leading-[1.6] font-semibold text-white">Senha</div>
            <p className="mt-[.15rem] text-[.85rem] leading-[1.6] text-muted">Use pelo menos 10 caracteres, com letras e números.</p>
          </div>
          <span className="inline-flex min-h-11 shrink-0 items-center justify-center rounded-[10px] border border-border-strong bg-[rgba(237,237,237,0.03)] px-[18px] text-sm font-semibold text-text transition-colors hover:bg-[rgba(237,237,237,0.07)]">
            Alterar senha
          </span>
        </summary>
        <form onSubmit={changePassword} className="grid gap-4 pb-4 md:grid-cols-2">
          <PasswordField name="currentPassword" label="Senha atual" placeholder="••••••••" autoComplete="current-password" error={fieldError("currentPassword")} wide />
          <PasswordField name="newPassword" label="Nova senha" placeholder="Pelo menos 10 caracteres" autoComplete="new-password" error={fieldError("newPassword")} minLength={10} />
          <PasswordField name="confirm" label="Confirmar nova senha" placeholder="Repetir nova senha" autoComplete="new-password" error={fieldError("confirm")} minLength={10} />
          {pwError && !pwError.problem.errors && <p className="text-sm text-danger md:col-span-2">{pwError.message}</p>}
          <div className="md:col-span-2">
            <button type="submit" className={SAVE} disabled={pwBusy}>
              {pwBusy && <Spinner className="h-4 w-4" />}
              Atualizar senha
            </button>
          </div>
        </form>
      </details>
      <div className="flex flex-col items-stretch gap-[.65rem] border-t border-border pt-[.85rem] md:flex-row md:items-center md:justify-between md:gap-6">
        <div>
          <div className="text-[.92rem] leading-[1.6] font-semibold text-white">Agentes desktop</div>
          <p className="mt-[.15rem] text-[.85rem] leading-[1.6] text-muted">Desconectar todos os agentes desktop. Cada agente precisará ser autorizado novamente.</p>
        </div>
        <button
          type="button"
          onClick={disconnectAgents}
          disabled={agentsBusy}
          className="inline-flex min-h-11 shrink-0 items-center justify-center gap-[.4rem] rounded-[10px] border border-[rgba(229,72,77,0.6)] bg-transparent px-[18px] text-sm leading-[1.6] font-semibold text-text transition-colors hover:bg-[#e5484d1f] disabled:opacity-60"
        >
          {agentsBusy ? (
            <Spinner className="h-4 w-4" />
          ) : (
            <svg className="max-md:hidden" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
              <path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4" />
              <polyline points="16 17 21 12 16 7" />
              <line x1="21" y1="12" x2="9" y2="12" />
            </svg>
          )}
          Desconectar todos os agentes
        </button>
      </div>
    </Card>
  );
}

function PasswordField({
  name,
  label,
  autoComplete,
  error,
  minLength,
  wide,
  placeholder,
}: {
  name: string;
  label: string;
  autoComplete: string;
  error?: string;
  minLength?: number;
  wide?: boolean;
  placeholder?: string;
}) {
  return (
    <div className={cx(wide && "md:col-span-2")}>
      <label className={LABEL} htmlFor={`pw-${name}`}>
        {label}
      </label>
      <input
        id={`pw-${name}`}
        name={name}
        type="password"
        autoComplete={autoComplete}
        required
        minLength={minLength}
        placeholder={placeholder}
        className={cx(INPUT, error && "border-[#e5484d66]")}
        aria-invalid={error ? true : undefined}
      />
      {error && <p className="mt-1 text-[.8rem] text-[#e5484d]">{error}</p>}
    </div>
  );
}

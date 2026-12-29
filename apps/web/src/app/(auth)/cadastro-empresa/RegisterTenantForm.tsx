"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { Building2, CheckCircle2 } from "lucide-react";
import { persistAuthToken } from "@/lib/auth-token";
import { registerTenant } from "@/lib/register-tenant";

const inputClass =
  "mt-1 min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1";
const labelClass = "text-xs font-medium text-foreground/80";

export function RegisterTenantForm() {
  const router = useRouter();
  const [companyName, setCompanyName] = useState("");
  const [adminName, setAdminName] = useState("");
  const [adminEmail, setAdminEmail] = useState("");
  const [adminPassword, setAdminPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [acceptedTerms, setAcceptedTerms] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState<{ trialEndsAt: string | null } | null>(
    null,
  );

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    if (adminPassword.length < 8) {
      setError("A senha precisa ter pelo menos 8 caracteres.");
      return;
    }
    if (adminPassword !== confirmPassword) {
      setError("As senhas não conferem.");
      return;
    }
    if (!acceptedTerms) {
      setError("Aceite os termos para continuar.");
      return;
    }
    setBusy(true);
    try {
      const result = await registerTenant({
        companyName: companyName.trim(),
        adminName: adminName.trim(),
        adminEmail: adminEmail.trim(),
        adminPassword,
        acceptedTerms,
      });
      if (!result.ok) {
        setError(result.message);
        return;
      }
      if (result.accessToken) {
        persistAuthToken(result.accessToken, result.expiresIn ?? 12 * 3600);
        router.push("/dashboard");
        router.refresh();
        return;
      }
      setDone({ trialEndsAt: result.trialEndsAt });
    } finally {
      setBusy(false);
    }
  }

  if (done) {
    return (
      <div className="rounded-2xl border border-border bg-surface p-8 text-center shadow-xl">
        <CheckCircle2 className="mx-auto h-10 w-10 text-success" aria-hidden />
        <h1 className="mt-3 text-xl font-semibold text-foreground">
          Conta criada
        </h1>
        <p className="mt-2 text-sm text-muted">
          Sua empresa já pode usar o VisoHelp
          {done.trialEndsAt
            ? ` — teste grátis até ${new Date(done.trialEndsAt).toLocaleDateString("pt-BR")}`
            : " em teste grátis"}
          . Entre com o e-mail e a senha que você acabou de cadastrar.
        </p>
        <Link
          href="/login"
          className="mt-6 inline-flex min-h-10 items-center justify-center rounded-lg bg-primary px-5 py-2.5 text-sm font-semibold text-on-primary hover:bg-primary-hover"
        >
          Entrar
        </Link>
      </div>
    );
  }

  return (
    <div className="rounded-2xl border border-border bg-surface p-8 shadow-xl">
      <div className="flex items-center gap-2">
        <Building2 className="h-5 w-5 text-primary" aria-hidden />
        <h1 className="text-xl font-semibold text-foreground">
          Criar conta da empresa
        </h1>
      </div>
      <p className="mt-1 text-sm text-muted">
        Comece o teste grátis do VisoHelp para a sua equipe de TI. Sem cartão
        para começar.
      </p>

      <form className="mt-6 space-y-4" onSubmit={onSubmit}>
        <div>
          <label className={labelClass} htmlFor="company-name">
            Nome da empresa
          </label>
          <input
            id="company-name"
            required
            autoComplete="organization"
            className={inputClass}
            value={companyName}
            onChange={(e) => setCompanyName(e.target.value)}
          />
        </div>
        <div>
          <label className={labelClass} htmlFor="admin-name">
            Seu nome
          </label>
          <input
            id="admin-name"
            required
            autoComplete="name"
            className={inputClass}
            value={adminName}
            onChange={(e) => setAdminName(e.target.value)}
          />
        </div>
        <div>
          <label className={labelClass} htmlFor="admin-email">
            E-mail de trabalho
          </label>
          <input
            id="admin-email"
            type="email"
            required
            autoComplete="email"
            className={inputClass}
            value={adminEmail}
            onChange={(e) => setAdminEmail(e.target.value)}
          />
        </div>
        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <label className={labelClass} htmlFor="admin-password">
              Senha
            </label>
            <input
              id="admin-password"
              type="password"
              required
              minLength={8}
              autoComplete="new-password"
              className={inputClass}
              value={adminPassword}
              onChange={(e) => setAdminPassword(e.target.value)}
            />
            <p className="mt-1 text-xs text-muted">Mínimo de 8 caracteres.</p>
          </div>
          <div>
            <label className={labelClass} htmlFor="confirm-password">
              Confirmar senha
            </label>
            <input
              id="confirm-password"
              type="password"
              required
              autoComplete="new-password"
              className={inputClass}
              value={confirmPassword}
              onChange={(e) => setConfirmPassword(e.target.value)}
            />
          </div>
        </div>
        <label className="flex cursor-pointer items-start gap-2 text-sm text-foreground/85">
          <input
            type="checkbox"
            required
            checked={acceptedTerms}
            onChange={(e) => setAcceptedTerms(e.target.checked)}
            className="mt-0.5"
          />
          <span>Aceito os termos de uso e a política de privacidade.</span>
        </label>
        {error ? (
          <p className="text-sm text-danger" role="alert">
            {error}
          </p>
        ) : null}
        <button
          type="submit"
          disabled={busy}
          className="min-h-10 w-full rounded-lg bg-primary py-2.5 text-sm font-semibold text-on-primary transition hover:bg-primary-hover disabled:opacity-50"
        >
          {busy ? "Criando conta..." : "Começar teste grátis"}
        </button>
      </form>

      <p className="mt-6 text-center text-sm text-muted">
        Já tem conta?{" "}
        <Link href="/login" className="text-primary hover:underline">
          Entrar
        </Link>
      </p>
    </div>
  );
}

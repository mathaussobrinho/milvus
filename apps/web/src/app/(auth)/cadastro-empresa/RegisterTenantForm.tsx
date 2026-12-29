"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { Building2 } from "lucide-react";
import { persistAuthToken, persistTenantSlug } from "@/lib/auth-token";
import { MIN_PASSWORD_LENGTH, signupTenant } from "@/lib/signup";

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
  const [slug, setSlug] = useState("");
  const [acceptedTerms, setAcceptedTerms] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    if (adminPassword.trim().length < MIN_PASSWORD_LENGTH) {
      setError(
        `A senha precisa ter pelo menos ${MIN_PASSWORD_LENGTH} caracteres.`,
      );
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
      const result = await signupTenant({
        companyName: companyName.trim(),
        adminName: adminName.trim(),
        email: adminEmail.trim(),
        password: adminPassword,
        slug: slug.trim() || undefined,
      });
      if (!result.ok) {
        setError(
          result.slugConflict
            ? `${result.message} Ajuste o identificador da empresa abaixo e tente de novo.`
            : result.message,
        );
        if (result.slugConflict) {
          document.getElementById("company-slug")?.focus();
        }
        return;
      }
      // Signup já devolve o token (LoginResponse): entra direto.
      persistAuthToken(result.accessToken, result.expiresIn);
      persistTenantSlug(result.tenantSlug);
      router.push("/dashboard");
      router.refresh();
    } finally {
      setBusy(false);
    }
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
          <label className={labelClass} htmlFor="company-slug">
            Identificador da empresa (opcional)
          </label>
          <input
            id="company-slug"
            autoComplete="off"
            maxLength={60}
            placeholder="ex.: minha-empresa"
            className={inputClass}
            value={slug}
            onChange={(e) => setSlug(e.target.value)}
          />
          <p className="mt-1 text-xs text-muted">
            Usado para identificar sua empresa no login quando o mesmo e-mail
            existe em mais de uma. Se deixar em branco, criamos a partir do
            nome da empresa.
          </p>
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
              minLength={MIN_PASSWORD_LENGTH}
              autoComplete="new-password"
              className={inputClass}
              value={adminPassword}
              onChange={(e) => setAdminPassword(e.target.value)}
            />
            <p className="mt-1 text-xs text-muted">
              Mínimo de {MIN_PASSWORD_LENGTH} caracteres.
            </p>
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

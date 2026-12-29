"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { getApiBase } from "@/lib/api-base";
import {
  clearStoredTenantSlug,
  getStoredTenantSlug,
  persistAuthToken,
  persistTenantSlug,
} from "@/lib/auth-token";

/** Só caminho interno: rejeita //host e /\host (open redirect). */
function safeNextPath(next: string | null): string {
  if (!next || !next.startsWith("/") || next.startsWith("//") || next.startsWith("/\\"))
    return "/dashboard";
  return next;
}

type LoginResponse = {
  accessToken: string;
  expiresIn: number;
  analyst: {
    id: string;
    name: string;
    email: string;
    mustChangePassword: boolean;
    tenantId?: string;
    role?: string;
  };
  tenant?: { id: string; name: string; trialEndsAt: string | null } | null;
};

export function LoginForm() {
  const router = useRouter();
  const searchParams = useSearchParams();
  const nextPath = safeNextPath(searchParams.get("next"));
  const sessionExpired = searchParams.get("sessao") === "expirada";

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  // Slug só é exigido quando o e-mail existe em mais de uma empresa (409).
  const [tenantSlug, setTenantSlug] = useState("");
  const [needsTenantSlug, setNeedsTenantSlug] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    const fromUrl = searchParams.get("tenant")?.trim();
    if (fromUrl) {
      setTenantSlug(fromUrl);
      setNeedsTenantSlug(true);
    } else {
      // Slug salvo fica visível e editável: em PC compartilhado ele não
      // pode travar o login de outra empresa sem campo para corrigir.
      const stored = getStoredTenantSlug();
      setTenantSlug(stored);
      if (stored) setNeedsTenantSlug(true);
    }
  }, [searchParams]);

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const res = await fetch(`${getApiBase()}/api/v1/auth/login`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          email: email.trim(),
          password,
          ...(tenantSlug.trim() ? { tenantSlug: tenantSlug.trim() } : {}),
        }),
      });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as {
          error?: string;
        } | null;
        if (res.status === 409) {
          // E-mail em mais de uma empresa: pede o slug e tenta de novo.
          setNeedsTenantSlug(true);
          setError(
            j?.error ??
              "Este e-mail existe em mais de uma empresa. Informe o identificador da empresa.",
          );
        } else if (res.status === 403) {
          setError(j?.error ?? "Empresa suspensa. Fale com o suporte.");
        } else if (res.status === 429) {
          setError("Muitas tentativas em pouco tempo. Aguarde e tente de novo.");
        } else {
          setError("E-mail ou senha inválidos.");
        }
        return;
      }
      const data = (await res.json()) as LoginResponse;
      persistAuthToken(data.accessToken, data.expiresIn);
      persistTenantSlug(data.tenant?.id ?? data.analyst.tenantId);
      // Senha provisória: vai direto trocar, sem cair no painel antes.
      router.push(
        data.analyst.mustChangePassword
          ? "/configuracoes/perfil?trocar-senha=1"
          : nextPath,
      );
      router.refresh();
    } catch {
      setError("Não foi possível conectar. Confira sua conexão e tente de novo.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="vh-card rounded-3xl p-8">
      <h1 className="vh-display text-3xl text-foreground">Entrar</h1>
      <p className="mt-1 text-sm text-muted">
        Acesse o painel com seu e-mail corporativo.
      </p>

      {sessionExpired ? (
        <p className="mt-4 rounded-xl border border-warning/40 bg-warning/10 px-3.5 py-2.5 text-sm text-foreground" role="status">
          Sua sessão expirou. Entre de novo para continuar de onde parou.
        </p>
      ) : null}

      <form className="mt-6 space-y-4" onSubmit={onSubmit}>
        <div>
          <label className="text-xs font-medium text-foreground/80" htmlFor="email">
            E-mail
          </label>
          <input
            id="email"
            type="email"
            autoComplete="username"
            required
            className="mt-1 w-full rounded-xl border border-border bg-background px-3.5 py-3 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
        </div>
        <div>
          <label className="text-xs font-medium text-foreground/80" htmlFor="password">
            Senha
          </label>
          <input
            id="password"
            type="password"
            autoComplete="current-password"
            required
            className="mt-1 w-full rounded-xl border border-border bg-background px-3.5 py-3 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        </div>
        {needsTenantSlug ? (
          <div>
            <label
              className="text-xs font-medium text-foreground/80"
              htmlFor="tenant-slug"
            >
              Identificador da empresa
            </label>
            <input
              id="tenant-slug"
              autoComplete="organization"
              placeholder="ex.: minha-empresa"
              className="mt-1 w-full rounded-xl border border-border bg-background px-3.5 py-3 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
              value={tenantSlug}
              onChange={(e) => setTenantSlug(e.target.value)}
            />
            <p className="mt-1 text-xs text-muted">
              É o identificador criado no cadastro da empresa (veio no e-mail
              de boas-vindas).{" "}
              <button
                type="button"
                className="font-medium text-primary hover:underline"
                onClick={() => {
                  clearStoredTenantSlug();
                  setTenantSlug("");
                  setNeedsTenantSlug(false);
                }}
              >
                Entrar em outra empresa
              </button>
            </p>
          </div>
        ) : null}
        {error ? (
          <p className="text-sm text-danger" role="alert">
            {error}
          </p>
        ) : null}
        <button
          type="submit"
          disabled={busy}
          className="w-full rounded-full bg-gradient-to-r from-teal-700 to-teal-600 py-3 text-sm font-bold text-white shadow-lg shadow-teal-600/25 transition hover:-translate-y-px hover:shadow-xl disabled:opacity-50"
        >
          {busy ? "Entrando..." : "Entrar"}
        </button>
      </form>

      <p className="mt-6 text-center text-sm text-muted">
        <Link href="/esqueci-senha" className="text-primary hover:underline">
          Esqueci a senha
        </Link>
      </p>
      <p className="mt-3 border-t border-border pt-4 text-center text-sm text-muted">
        Sua empresa ainda não usa o VisoHelp?{" "}
        <Link
          href="/cadastro-empresa"
          className="font-semibold text-primary hover:underline"
        >
          Criar conta e testar grátis
        </Link>
      </p>
    </div>
  );
}

"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { getApiBase } from "@/lib/api-base";
import { showToast } from "@/lib/toast";
import { MIN_PASSWORD_LENGTH } from "@/lib/signup";

export function RedefinirSenhaForm() {
  const router = useRouter();
  const searchParams = useSearchParams();
  const [email, setEmail] = useState("");
  const [token, setToken] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [tenantSlug, setTenantSlug] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    // Link do e-mail do backend: ?email=...&tenant=<slug>&token=...
    const t = searchParams.get("token");
    if (t) setToken(t);
    const e = searchParams.get("email");
    if (e) setEmail(e);
    const tenant = searchParams.get("tenant");
    if (tenant) setTenantSlug(tenant);
  }, [searchParams]);

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const res = await fetch(`${getApiBase()}/api/v1/auth/reset-password`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          email: email.trim(),
          token: token.trim(),
          newPassword,
          ...(tenantSlug.trim() ? { tenantSlug: tenantSlug.trim() } : {}),
        }),
      });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as { error?: string } | null;
        const message = j?.error ?? "Não foi possível redefinir. Verifique e-mail e token.";
        setError(message);
        showToast({ title: "Erro ao salvar nova senha", description: message, variant: "error" });
        return;
      }
      showToast({
        title: "Senha redefinida",
        description: "Nova senha salva com sucesso.",
        variant: "success",
      });
      router.push("/login");
    } catch {
      setError("Não foi possível conectar. Confira sua conexão e tente de novo.");
      showToast({
        title: "Erro ao salvar nova senha",
        description: "Não foi possível conectar. Confira sua conexão e tente de novo.",
        variant: "error",
      });
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="rounded-2xl border border-border bg-surface p-8 shadow-xl">
      <h1 className="text-xl font-semibold text-foreground">Redefinir senha</h1>
      <p className="mt-1 text-sm text-muted">
        Use o token recebido após &quot;Esqueci a senha&quot; (válido por 1 hora).
      </p>

      <form className="mt-6 space-y-4" onSubmit={onSubmit}>
        <div>
          <label className="text-xs font-medium text-foreground/80" htmlFor="email">
            E-mail
          </label>
          <input
            id="email"
            type="email"
            required
            className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
        </div>
        <div>
          <label className="text-xs font-medium text-foreground/80" htmlFor="token">
            Token
          </label>
          <input
            id="token"
            required
            className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
            value={token}
            onChange={(e) => setToken(e.target.value)}
            placeholder="Cole o token"
          />
        </div>
        <div>
          <label className="text-xs font-medium text-foreground/80" htmlFor="np">
            Nova senha
          </label>
          <input
            id="np"
            type="password"
            required
            minLength={MIN_PASSWORD_LENGTH}
            className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
            value={newPassword}
            onChange={(e) => setNewPassword(e.target.value)}
          />
        </div>
        <div>
          <label className="text-xs font-medium text-foreground/80" htmlFor="tenant-slug">
            Identificador da empresa (se o e-mail estiver em mais de uma)
          </label>
          <input
            id="tenant-slug"
            autoComplete="organization"
            placeholder="ex.: minha-empresa"
            className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
            value={tenantSlug}
            onChange={(e) => setTenantSlug(e.target.value)}
          />
        </div>
        {error ? (
          <p className="text-sm text-danger" role="alert">
            {error}
          </p>
        ) : null}
        <button
          type="submit"
          disabled={busy}
          className="w-full rounded-lg bg-primary py-2.5 text-sm font-semibold text-on-primary transition hover:bg-primary/90 disabled:opacity-50"
        >
          {busy ? "Salvando…" : "Salvar nova senha"}
        </button>
      </form>

      <p className="mt-6 text-center text-sm text-muted">
        <Link href="/login" className="text-primary hover:underline">
          Voltar ao login
        </Link>
      </p>
    </div>
  );
}

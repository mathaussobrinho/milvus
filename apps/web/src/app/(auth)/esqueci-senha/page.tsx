"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { getApiBase } from "@/lib/api-base";
import { getStoredTenantSlug } from "@/lib/auth-token";

export default function EsqueciSenhaPage() {
  const [email, setEmail] = useState("");
  const [tenantSlug, setTenantSlug] = useState("");

  useEffect(() => {
    setTenantSlug(getStoredTenantSlug());
  }, []);
  const [message, setMessage] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    setMessage(null);
    setBusy(true);
    try {
      const res = await fetch(`${getApiBase()}/api/v1/auth/forgot-password`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          email: email.trim(),
          ...(tenantSlug.trim() ? { tenantSlug: tenantSlug.trim() } : {}),
        }),
      });
      const data = (await res.json().catch(() => null)) as {
        message?: string;
      } | null;
      setMessage(
        data?.message ??
          "Se o e-mail estiver cadastrado, você receberá as instruções para redefinir a senha.",
      );
    } catch {
      setMessage("Não foi possível conectar. Confira sua conexão e tente de novo.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="rounded-2xl border border-border bg-surface p-8 shadow-xl">
      <h1 className="text-xl font-semibold text-foreground">Esqueci a senha</h1>
      <p className="mt-1 text-sm text-muted">
        Informe seu e-mail cadastrado e enviaremos as instruções para
        redefinir a senha.
      </p>

      <form className="mt-6 space-y-4" onSubmit={onSubmit}>
        <div>
          <label className="text-xs font-medium text-foreground/80" htmlFor="email">
            E-mail
          </label>
          <input
            id="email"
            type="email"
            autoComplete="email"
            required
            className="mt-1 min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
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
            className="mt-1 min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none ring-primary focus:border-primary focus:ring-1"
            value={tenantSlug}
            onChange={(e) => setTenantSlug(e.target.value)}
          />
        </div>
        <button
          type="submit"
          disabled={busy}
          className="min-h-10 w-full rounded-lg bg-primary py-2.5 text-sm font-semibold text-on-primary transition hover:bg-primary-hover disabled:opacity-50"
        >
          {busy ? "Enviando…" : "Enviar instruções"}
        </button>
      </form>

      {message ? (
        <p className="mt-4 text-sm text-foreground/90" role="status">
          {message}
        </p>
      ) : null}

      <p className="mt-6 text-center text-sm text-muted">
        <Link href="/login" className="text-primary hover:underline">
          Voltar ao login
        </Link>
      </p>
    </div>
  );
}

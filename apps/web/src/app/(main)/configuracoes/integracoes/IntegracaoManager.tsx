"use client";

import { useCallback, useEffect, useState } from "react";
import { Check, Copy, KeyRound, Plus, ShieldAlert, Trash2 } from "lucide-react";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { EmptyState, ErrorState, LoadingSkeleton } from "@/components/ui/States";
import { apiFetch } from "@/lib/client-api";
import { showToast } from "@/lib/toast";

type ServiceKey = {
  id: string;
  name: string;
  prefix: string;
  scopes: string;
  lastUsedAt: string | null;
  revokedAt: string | null;
  createdAt: string;
};

type CreatedKey = {
  id: string;
  name: string;
  prefix: string;
  scopes: string;
  apiKey: string;
};

type Profile = {
  isMaster: boolean;
  role?: string;
};

function formatDate(value: string | null): string {
  if (!value) return "—";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "—";
  return date.toLocaleString("pt-BR", {
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });
}

async function readError(res: Response, fallback: string): Promise<string> {
  const j = (await res.json().catch(() => null)) as { error?: string } | null;
  return j?.error ?? fallback;
}

export function IntegracaoManager() {
  const [isAdmin, setIsAdmin] = useState<boolean | null>(null);
  const [keys, setKeys] = useState<ServiceKey[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [name, setName] = useState("");
  const [creating, setCreating] = useState(false);
  const [created, setCreated] = useState<CreatedKey | null>(null);
  const [copied, setCopied] = useState(false);
  const [revokeTarget, setRevokeTarget] = useState<ServiceKey | null>(null);
  const [revoking, setRevoking] = useState(false);

  const loadKeys = useCallback(async () => {
    const res = await apiFetch("/api/v1/admin/service-keys");
    if (!res.ok) {
      throw new Error(
        await readError(res, "Não foi possível carregar as chaves de API."),
      );
    }
    const data = (await res.json()) as ServiceKey[];
    setKeys(Array.isArray(data) ? data : []);
  }, []);

  const load = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const profileRes = await apiFetch("/api/v1/account/profile");
      if (!profileRes.ok) {
        setLoadError("Não foi possível carregar seu perfil. Faça login novamente.");
        return;
      }
      const profile = (await profileRes.json()) as Profile;
      const admin =
        profile.isMaster ||
        (profile.role ?? "").toLowerCase() === "admin";
      setIsAdmin(admin);
      if (admin) {
        await loadKeys();
      }
    } catch (e) {
      setLoadError(
        e instanceof Error
          ? e.message
          : "Não foi possível conectar. Confira sua conexão e tente de novo.",
      );
    } finally {
      setLoading(false);
    }
  }, [loadKeys]);

  useEffect(() => {
    void load();
  }, [load]);

  async function onCreate(e: React.FormEvent) {
    e.preventDefault();
    const trimmed = name.trim();
    if (!trimmed || creating) return;
    setCreating(true);
    setCopied(false);
    try {
      const res = await apiFetch("/api/v1/admin/service-keys", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ name: trimmed }),
      });
      if (!res.ok) {
        const message = await readError(res, "Não foi possível gerar a chave.");
        showToast({
          title: "Erro ao gerar chave",
          description: message,
          variant: "error",
        });
        return;
      }
      const data = (await res.json()) as CreatedKey;
      setCreated(data);
      setName("");
      await loadKeys().catch(() => {
        /* a chave já foi gerada; a lista atualiza no próximo carregamento */
      });
    } catch {
      showToast({
        title: "Erro ao gerar chave",
        description: "Não foi possível conectar. Confira sua conexão e tente de novo.",
        variant: "error",
      });
    } finally {
      setCreating(false);
    }
  }

  async function copyCreated() {
    if (!created) return;
    try {
      await navigator.clipboard.writeText(created.apiKey);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 2000);
    } catch {
      showToast({ title: "Não foi possível copiar.", variant: "error" });
    }
  }

  async function onRevoke() {
    if (!revokeTarget || revoking) return;
    setRevoking(true);
    try {
      const res = await apiFetch(
        `/api/v1/admin/service-keys/${revokeTarget.id}`,
        { method: "DELETE" },
      );
      if (!res.ok) {
        const message = await readError(res, "Não foi possível revogar a chave.");
        showToast({
          title: "Erro ao revogar chave",
          description: message,
          variant: "error",
        });
        return;
      }
      showToast({
        title: "Chave revogada",
        description: `A chave "${revokeTarget.name}" não funciona mais.`,
        variant: "success",
      });
      setRevokeTarget(null);
      await loadKeys().catch(() => {
        /* lista atualiza no próximo carregamento */
      });
    } catch {
      showToast({
        title: "Erro ao revogar chave",
        description: "Não foi possível conectar. Confira sua conexão e tente de novo.",
        variant: "error",
      });
    } finally {
      setRevoking(false);
    }
  }

  if (loading) {
    return (
      <div className="max-w-3xl">
        <LoadingSkeleton rows={4} />
      </div>
    );
  }

  if (loadError) {
    return (
      <div className="max-w-3xl">
        <ErrorState
          title={loadError}
          action={
            <button
              type="button"
              onClick={() => void load()}
              className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
            >
              Tentar de novo
            </button>
          }
        />
      </div>
    );
  }

  if (!isAdmin) {
    return (
      <div className="max-w-3xl">
        <EmptyState
          title="Acesso restrito a administradores"
          description="As chaves de API da integração só podem ser geradas e revogadas por um administrador da empresa."
        />
      </div>
    );
  }

  return (
    <div className="max-w-3xl space-y-6">
      <section className="rounded-xl border border-border bg-surface p-4 shadow-sm sm:p-6">
        <h2 className="flex items-center gap-2 text-sm font-semibold text-foreground">
          <KeyRound className="h-4.5 w-4.5 text-primary" aria-hidden />
          Gerar chave de API
        </h2>
        <p className="mt-2 text-sm text-muted">
          A chave permite que outra ferramenta (por exemplo, o CRM da empresa) acesse a
          API do VisoHelp em nome da sua empresa. Dê um nome para reconhecer
          onde ela será usada.
        </p>
        <form
          onSubmit={onCreate}
          className="mt-4 flex flex-col gap-3 sm:flex-row sm:items-end"
        >
          <div className="flex-1">
            <label
              htmlFor="service-key-name"
              className="mb-1 block text-sm font-medium text-foreground"
            >
              Nome da chave
            </label>
            <input
              id="service-key-name"
              type="text"
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder="Ex.: integração do CRM"
              maxLength={200}
              className="min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted focus:border-primary focus:outline-none"
            />
          </div>
          <button
            type="submit"
            disabled={creating || !name.trim()}
            className="inline-flex min-h-10 shrink-0 items-center justify-center gap-2 rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-on-primary shadow-sm transition hover:bg-primary-hover disabled:opacity-50"
          >
            <Plus className="h-4 w-4" aria-hidden />
            {creating ? "Gerando…" : "Gerar chave"}
          </button>
        </form>

        {created ? (
          <div
            role="status"
            className="mt-5 rounded-xl border border-primary/40 bg-primary/8 p-4"
          >
            <p className="flex items-start gap-2 text-sm font-semibold text-foreground">
              <ShieldAlert className="mt-0.5 h-4 w-4 shrink-0 text-primary" aria-hidden />
              Chave &ldquo;{created.name}&rdquo; gerada — copie agora
            </p>
            <p className="mt-1 text-sm text-muted">
              Ela aparece <strong className="text-foreground">uma única vez</strong>.
              Guarde em local seguro (cofre de senhas): depois de sair desta
              tela não dá para ver de novo, só gerar outra.
            </p>
            <div className="mt-3 flex flex-col gap-2 sm:flex-row sm:items-center">
              <code className="min-w-0 flex-1 break-all rounded-lg border border-border bg-background px-3 py-2.5 font-mono text-xs text-foreground">
                {created.apiKey}
              </code>
              <button
                type="button"
                onClick={() => void copyCreated()}
                className="inline-flex min-h-10 shrink-0 items-center justify-center gap-2 rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-on-primary shadow-sm transition hover:bg-primary-hover"
              >
                {copied ? (
                  <Check className="h-4 w-4" aria-hidden />
                ) : (
                  <Copy className="h-4 w-4" aria-hidden />
                )}
                {copied ? "Copiada" : "Copiar"}
              </button>
            </div>
            <button
              type="button"
              onClick={() => setCreated(null)}
              className="mt-3 text-sm font-medium text-muted underline-offset-2 hover:text-foreground hover:underline"
            >
              Já guardei, ocultar a chave
            </button>
          </div>
        ) : null}
      </section>

      <section className="rounded-xl border border-border bg-surface p-4 shadow-sm sm:p-6">
        <h2 className="text-sm font-semibold text-foreground">
          Chaves existentes
        </h2>
        {keys.length === 0 ? (
          <p className="mt-2 text-sm text-muted">
            Nenhuma chave gerada ainda. Gere a primeira acima.
          </p>
        ) : (
          <ul className="mt-4 divide-y divide-border">
            {keys.map((key) => (
              <li
                key={key.id}
                className="flex flex-col gap-3 py-4 first:pt-0 last:pb-0 sm:flex-row sm:items-center sm:justify-between"
              >
                <div className="min-w-0">
                  <p className="flex flex-wrap items-center gap-2 text-sm font-semibold text-foreground">
                    {key.name}
                    {key.revokedAt ? (
                      <span className="rounded-full bg-danger/12 px-2 py-0.5 text-xs font-medium text-danger">
                        Revogada
                      </span>
                    ) : (
                      <span className="rounded-full bg-primary/12 px-2 py-0.5 text-xs font-medium text-primary">
                        Ativa
                      </span>
                    )}
                  </p>
                  <p className="mt-1 break-all font-mono text-xs text-muted">
                    {key.prefix}••••••••
                  </p>
                  <p className="mt-1 text-xs text-muted">
                    Criada em {formatDate(key.createdAt)} · Último uso:{" "}
                    {key.lastUsedAt ? formatDate(key.lastUsedAt) : "nunca"}
                    {key.revokedAt
                      ? ` · Revogada em ${formatDate(key.revokedAt)}`
                      : ""}
                  </p>
                </div>
                {!key.revokedAt ? (
                  <button
                    type="button"
                    onClick={() => setRevokeTarget(key)}
                    className="inline-flex min-h-10 shrink-0 items-center justify-center gap-2 rounded-lg border border-danger/45 bg-danger/10 px-4 py-2 text-sm font-semibold text-danger transition hover:bg-danger/18"
                  >
                    <Trash2 className="h-4 w-4" aria-hidden />
                    Revogar
                  </button>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </section>

      <ConfirmDialog
        open={revokeTarget !== null}
        title="Revogar esta chave?"
        description={
          revokeTarget
            ? `A chave "${revokeTarget.name}" para de funcionar imediatamente e quem a usa perde o acesso à API. Isso não pode ser desfeito — seria preciso gerar uma chave nova.`
            : ""
        }
        confirmLabel="Revogar"
        busy={revoking}
        onConfirm={() => void onRevoke()}
        onCancel={() => {
          if (!revoking) setRevokeTarget(null);
        }}
      />
    </div>
  );
}

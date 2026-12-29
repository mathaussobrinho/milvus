"use client";

import { useCallback, useEffect, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { RefreshCw } from "lucide-react";
import { ErrorState, LoadingSkeleton } from "@/components/ui/States";
import { apiFetch, readApiErrorMessage } from "@/lib/client-api";
import { clearAuthToken } from "@/lib/auth-token";
import { MIN_PASSWORD_LENGTH } from "@/lib/signup";
import { AVATAR_MAX_BYTES, compressImageFileToDataUrl } from "@/lib/compress-image";
import { showToast } from "@/lib/toast";

type Profile = {
  id: string;
  name: string;
  email: string;
  phone: string | null;
  avatarDataUrl: string | null;
  isMaster: boolean;
  mustChangePassword: boolean;
  groups: string[];
};

export function PerfilForm() {
  const router = useRouter();
  const searchParams = useSearchParams();
  const mustChangeFromLogin = searchParams.get("trocar-senha") === "1";
  const [profile, setProfile] = useState<Profile | null>(null);
  const [name, setName] = useState("");
  const [phone, setPhone] = useState("");
  const [loadError, setLoadError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [avatarPreview, setAvatarPreview] = useState<string | null>(null);
  const [avatarPending, setAvatarPending] = useState<string | null>(null);
  const [avatarCompressing, setAvatarCompressing] = useState(false);
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [passwordError, setPasswordError] = useState<string | null>(null);
  const [passwordBusy, setPasswordBusy] = useState(false);

  const load = useCallback(async () => {
    setLoadError(null);
    try {
      const res = await apiFetch("/api/v1/account/profile");
      if (!res.ok) {
        setLoadError("Não foi possível carregar o perfil. Faça login novamente.");
        return;
      }
      const data = (await res.json()) as Profile;
      setProfile(data);
      setName(data.name);
      setPhone(data.phone ?? "");
      setAvatarPreview(data.avatarDataUrl);
      setAvatarPending(null);
    } catch {
      setLoadError(
        "Não foi possível conectar. Confira sua conexão e tente de novo.",
      );
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  async function onSave(e: React.FormEvent) {
    e.preventDefault();
    setSaveError(null);
    setBusy(true);
    try {
      const res = await apiFetch("/api/v1/account/profile", {
        method: "PATCH",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          name,
          phone,
          ...(avatarPending !== null
            ? {
                avatarDataUrl:
                  avatarPending === "__clear__" ? "" : avatarPending,
              }
            : {}),
        }),
      });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as { error?: string } | null;
        const message = j?.error ?? "Não foi possível salvar.";
        setSaveError(message);
        showToast({
          title: "Erro ao salvar perfil",
          description: message,
          variant: "error",
        });
        return;
      }
      const refreshed = await apiFetch("/api/v1/account/profile");
      if (refreshed.ok) {
        const data = (await refreshed.json()) as Profile;
        setProfile(data);
        setAvatarPreview(data.avatarDataUrl);
        setAvatarPending(null);
      }
      window.dispatchEvent(new Event("visohelp-profile-changed"));
      showToast({
        title: "Perfil salvo",
        description: "As alterações foram gravadas com sucesso.",
        variant: "success",
      });
    } catch {
      setSaveError("Não foi possível conectar. Confira sua conexão e tente de novo.");
      showToast({
        title: "Erro ao salvar perfil",
        description: "Não foi possível conectar. Confira sua conexão e tente de novo.",
        variant: "error",
      });
    } finally {
      setBusy(false);
    }
  }

  async function onChangePassword(e: React.FormEvent) {
    e.preventDefault();
    setPasswordError(null);
    if (newPassword.length < MIN_PASSWORD_LENGTH) {
      setPasswordError(`A nova senha precisa de pelo menos ${MIN_PASSWORD_LENGTH} caracteres.`);
      return;
    }
    if (newPassword !== confirmPassword) {
      setPasswordError("A confirmação não confere com a nova senha.");
      return;
    }
    if (newPassword === currentPassword) {
      setPasswordError("A nova senha deve ser diferente da atual.");
      return;
    }
    setPasswordBusy(true);
    try {
      const res = await apiFetch("/api/v1/account/change-password", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ currentPassword, newPassword }),
      });
      if (!res.ok) {
        setPasswordError(
          await readApiErrorMessage(res, "Não foi possível alterar a senha."),
        );
        return;
      }
      // O backend revoga as sessões ao trocar: volta ao login com a nova senha.
      showToast({
        title: "Senha alterada",
        description: "Entre de novo com a nova senha.",
        variant: "success",
      });
      clearAuthToken();
      router.push("/login");
      router.refresh();
    } catch {
      setPasswordError("Não foi possível conectar. Confira sua conexão e tente de novo.");
    } finally {
      setPasswordBusy(false);
    }
  }

  if (loadError) {
    return (
      <ErrorState
        title={loadError}
        action={
          <button
            type="button"
            onClick={() => void load()}
            className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
          >
            <RefreshCw className="h-4 w-4" aria-hidden />
            Tentar de novo
          </button>
        }
      />
    );
  }

  if (!profile) {
    return <LoadingSkeleton rows={4} />;
  }

  return (
    <div className="mx-auto max-w-xl space-y-6">
      <section className="rounded-xl border border-border bg-surface p-6 shadow-sm">
        <h2 className="text-base font-semibold text-foreground">Dados pessoais</h2>
        <p className="mt-1 text-sm text-muted">
          O e-mail de acesso não pode ser alterado aqui; fale com um administrador se precisar
          mudar o e-mail.
        </p>

        <form className="mt-5 space-y-4" onSubmit={onSave}>
          <div>
            <span className="text-xs font-medium text-muted">Foto do perfil</span>
            <div className="mt-2 flex flex-wrap items-center gap-4">
              <div className="flex h-20 w-20 shrink-0 items-center justify-center overflow-hidden rounded-full border-2 border-primary/40 bg-background">
                {avatarPending && avatarPending !== "__clear__" ? (
                  // eslint-disable-next-line @next/next/no-img-element
                  <img
                    src={avatarPending}
                    alt=""
                    className="h-full w-full object-cover"
                  />
                ) : avatarPreview ? (
                  // eslint-disable-next-line @next/next/no-img-element
                  <img
                    src={avatarPreview}
                    alt=""
                    className="h-full w-full object-cover"
                  />
                ) : (
                  <span className="text-2xl font-semibold text-primary">
                    {name.trim().charAt(0).toUpperCase() || "?"}
                  </span>
                )}
              </div>
              <div className="flex flex-col gap-2 text-sm">
                <label
                  className={`cursor-pointer rounded-lg border border-border bg-background px-3 py-2 text-center font-medium hover:bg-background/80 ${avatarCompressing ? "pointer-events-none opacity-60" : ""}`}
                >
                  {avatarCompressing ? "Otimizando..." : "Carregar imagem"}
                  <input
                    type="file"
                    accept="image/jpeg,image/png,image/webp,image/gif"
                    className="sr-only"
                    disabled={avatarCompressing}
                    onChange={(e) => {
                      const f = e.target.files?.[0];
                      e.target.value = "";
                      if (!f) return;
                      setSaveError(null);
                      setAvatarCompressing(true);
                      void (async () => {
                        try {
                          const dataUrl = await compressImageFileToDataUrl(f, AVATAR_MAX_BYTES);
                          setAvatarPending(dataUrl);
                        } catch (err) {
                          setSaveError(
                            err instanceof Error ? err.message : "Falha ao processar a imagem."
                          );
                        } finally {
                          setAvatarCompressing(false);
                        }
                      })();
                    }}
                  />
                </label>
                {avatarPreview || (avatarPending && avatarPending !== "__clear__") ? (
                <button
                  type="button"
                  className="text-xs text-danger hover:underline"
                  onClick={() => {
                    setAvatarPending("__clear__");
                    setAvatarPreview(null);
                  }}
                >
                  Remover foto
                </button>
                ) : null}
              </div>
            </div>
            <p className="mt-1 text-xs text-muted">
              JPEG, PNG, WebP ou GIF. A foto é ajustada automaticamente para no máximo ~450 KB (JPEG).
              Aparece na barra lateral; salve com &quot;Salvar alterações&quot;.
            </p>
          </div>
          <div>
            <label className="text-xs font-medium text-muted" htmlFor="nome">
              Nome
            </label>
            <input
              id="nome"
              required
              maxLength={200}
              autoComplete="name"
              className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm"
              value={name}
              onChange={(e) => setName(e.target.value)}
            />
          </div>
          <div>
            <span className="text-xs font-medium text-muted">E-mail</span>
            <p className="mt-1 rounded-lg border border-border bg-background/50 px-3 py-2 text-sm text-foreground">
              {profile.email}
            </p>
          </div>
          <div>
            <label className="text-xs font-medium text-muted" htmlFor="tel">
              Telefone
            </label>
            <input
              id="tel"
              type="tel"
              maxLength={50}
              autoComplete="tel"
              className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm"
              value={phone}
              onChange={(e) => setPhone(e.target.value)}
              placeholder="Opcional"
            />
          </div>
          {saveError ? (
            <p className="text-sm text-danger" role="alert">
              {saveError}
            </p>
          ) : null}
          <button
            type="submit"
            disabled={busy || avatarCompressing}
            className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary/90 disabled:opacity-50"
          >
            {busy ? "Salvando…" : "Salvar alterações"}
          </button>
        </form>
      </section>

      <section className="rounded-xl border border-border bg-surface p-6 shadow-sm">
        <h2 className="text-base font-semibold text-foreground">Alterar senha</h2>
        {profile.mustChangePassword || mustChangeFromLogin ? (
          <p className="mt-2 rounded-lg border border-warning/40 bg-warning/10 px-3 py-2 text-sm text-foreground" role="status">
            Sua senha atual é provisória. Defina uma nova senha para continuar.
          </p>
        ) : (
          <p className="mt-1 text-sm text-muted">
            Ao trocar, você sai da conta e entra de novo com a nova senha.
          </p>
        )}
        <form className="mt-5 space-y-4" onSubmit={onChangePassword}>
          <div>
            <label className="text-xs font-medium text-muted" htmlFor="senha-atual">
              Senha atual
            </label>
            <input
              id="senha-atual"
              type="password"
              autoComplete="current-password"
              required
              className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm"
              value={currentPassword}
              onChange={(e) => setCurrentPassword(e.target.value)}
            />
          </div>
          <div>
            <label className="text-xs font-medium text-muted" htmlFor="senha-nova">
              Nova senha (mínimo de {MIN_PASSWORD_LENGTH} caracteres)
            </label>
            <input
              id="senha-nova"
              type="password"
              autoComplete="new-password"
              required
              minLength={MIN_PASSWORD_LENGTH}
              className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm"
              value={newPassword}
              onChange={(e) => setNewPassword(e.target.value)}
            />
          </div>
          <div>
            <label className="text-xs font-medium text-muted" htmlFor="senha-confirma">
              Confirmar nova senha
            </label>
            <input
              id="senha-confirma"
              type="password"
              autoComplete="new-password"
              required
              minLength={MIN_PASSWORD_LENGTH}
              className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm"
              value={confirmPassword}
              onChange={(e) => setConfirmPassword(e.target.value)}
            />
          </div>
          {passwordError ? (
            <p className="text-sm text-danger" role="alert">{passwordError}</p>
          ) : null}
          <button
            type="submit"
            disabled={passwordBusy}
            className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover disabled:opacity-50"
          >
            {passwordBusy ? "Alterando…" : "Alterar senha"}
          </button>
        </form>
      </section>

      <section className="rounded-xl border border-border bg-surface p-6 shadow-sm">
        <h2 className="text-base font-semibold text-foreground">Grupos</h2>
        <p className="mt-1 text-sm text-muted">
          Equipes e grupos aos quais sua conta está vinculada (definidos pelos cadastros de
          analistas).
        </p>
        {profile.groups.length === 0 ? (
          <p className="mt-4 text-sm text-muted">Nenhum grupo vinculado ainda.</p>
        ) : (
          <ul className="mt-4 flex flex-wrap gap-2">
            {profile.groups.map((g) => (
              <li
                key={g}
                className="rounded-full border border-primary/40 bg-primary/10 px-3 py-1 text-xs font-medium text-primary"
              >
                {g}
              </li>
            ))}
          </ul>
        )}
        {profile.isMaster ? (
          <p className="mt-4 text-xs text-warning">
            Conta administradora: acesso completo à plataforma.
          </p>
        ) : null}
        {profile.mustChangePassword ? (
          <p className="mt-2 text-xs text-danger">
            Senha provisória ativa: troque na seção &quot;Alterar senha&quot; acima.
          </p>
        ) : null}
      </section>
    </div>
  );
}

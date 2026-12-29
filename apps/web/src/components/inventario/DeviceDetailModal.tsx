"use client";

import { useCallback, useEffect, useState } from "react";
import { KeyRound, RefreshCw, Trash2, X } from "lucide-react";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { MaskedSecret } from "@/components/ui/MaskedSecret";
import { ErrorState, LoadingSkeleton } from "@/components/ui/States";
import { useModalA11y } from "@/components/ui/useModalA11y";
import {
  formatAntivirusSummary,
  formatHardwareSummaryLine,
} from "@/components/inventario/hardwareSummary";
import { apiFetch } from "@/lib/client-api";
import { showToast } from "@/lib/toast";

type ClientOpt = { id: string; name: string };

type DeviceDetail = {
  id: string;
  clientId: string | null;
  clientName: string;
  hostname: string;
  ipAddress: string;
  macAddress: string;
  username: string;
  operatingSystem: string;
  isOnline: boolean;
  openAlertCount: number;
  openTicketCount: number;
  lastSeenAt: string;
  totalRamMb: number | null;
  totalDiskGb: number | null;
  antivirusSummary: string | null;
  cpuSummary: string | null;
  gpuSummary: string | null;
  lastOsBootAt: string | null;
  cpuTempC: number | null;
  agentVersion: string | null;
  freeDiskGb: number | null;
  diskSummary: string | null;
  adoptionStatus: string;
  possibleDuplicateOfDeviceId: string | null;
  notes: string | null;
  agentKey: string;
  createdAt: string;
};

type Props = {
  deviceId: string;
  clients: ClientOpt[];
  onClose: () => void;
  onSaved: () => void;
};

export function DeviceDetailModal({ deviceId, clients, onClose, onSaved }: Props) {
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [detail, setDetail] = useState<DeviceDetail | null>(null);
  const [clientName, setClientName] = useState("");
  const [hostname, setHostname] = useState("");
  const [username, setUsername] = useState("");
  const [clientId, setClientId] = useState<string>("");
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [confirmRotate, setConfirmRotate] = useState(false);
  const [rotating, setRotating] = useState(false);
  const [rotatedKey, setRotatedKey] = useState<string | null>(null);
  const dialogRef = useModalA11y<HTMLDivElement>(true, onClose);

  const clientLinkedByAgent = Boolean(detail?.clientId);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      const res = await apiFetch(`/api/v1/devices/${deviceId}`);
      if (!res.ok) {
        setDetail(null);
        return;
      }
      const d = (await res.json()) as DeviceDetail;
      setDetail(d);
      setClientName(d.clientName);
      setHostname(d.hostname);
      setUsername(d.username);
      setClientId(d.clientId ?? "");
    } catch {
      setDetail(null);
    } finally {
      setLoading(false);
    }
  }, [deviceId]);

  useEffect(() => {
    void load();
  }, [load]);

  async function onSave(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    try {
      const body: Record<string, unknown> = {
        clientName: clientName.trim(),
        hostname: hostname.trim(),
        username: username.trim(),
      };
      if (!clientLinkedByAgent) {
        const cid = clientId.trim();
        if (cid) body.clientId = cid;
        else body.clearClientId = true;
      }

      const res = await apiFetch(`/api/v1/devices/${deviceId}`, {
        method: "PATCH",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(body),
      });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as { error?: string } | null;
        showToast({
          title: j?.error ?? "Não foi possível salvar.",
          variant: "error",
        });
        return;
      }
      showToast({ title: "Dispositivo atualizado.", variant: "success" });
      onSaved();
      onClose();
    } catch {
      showToast({ title: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
    } finally {
      setSaving(false);
    }
  }

  async function onDelete() {
    setDeleting(true);
    try {
      const res = await apiFetch(`/api/v1/devices/${deviceId}`, { method: "DELETE" });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as { error?: string } | null;
        showToast({
          title: j?.error ?? "Não foi possível excluir.",
          variant: "error",
        });
        return;
      }
      showToast({ title: "Dispositivo excluído.", variant: "success" });
      setConfirmDelete(false);
      onSaved();
      onClose();
    } catch {
      showToast({ title: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
    } finally {
      setDeleting(false);
    }
  }

  async function onRotateAgentKey() {
    setRotating(true);
    try {
      const res = await apiFetch(`/api/v1/devices/${deviceId}/rotate-agent-key`, {
        method: "POST",
      });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as {
          error?: string;
        } | null;
        showToast({
          title:
            j?.error ??
            (res.status === 403
              ? "Só um Admin pode rotacionar a chave do agente."
              : "Não foi possível rotacionar a chave."),
          variant: "error",
        });
        return;
      }
      const data = (await res.json()) as { agentKey: string };
      setRotatedKey(data.agentKey);
      setConfirmRotate(false);
      showToast({
        title: "Chave rotacionada. Copie a nova chave agora: ela não aparece de novo.",
        variant: "success",
      });
      void load();
    } catch {
      showToast({ title: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
    } finally {
      setRotating(false);
    }
  }

  const [adoptionBusy, setAdoptionBusy] = useState(false);

  async function onAdoption(action: "merge" | "approve" | "reject") {
    if (!detail) return;
    setAdoptionBusy(true);
    try {
      const res =
        action === "reject"
          ? await apiFetch(`/api/v1/devices/${deviceId}/reject-adoption`, {
              method: "POST",
            })
          : await apiFetch(`/api/v1/devices/${deviceId}/approve-adoption`, {
              method: "POST",
              headers: { "Content-Type": "application/json" },
              body: JSON.stringify({
                mergeIntoDeviceId:
                  action === "merge"
                    ? detail.possibleDuplicateOfDeviceId
                    : null,
              }),
            });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as {
          error?: string;
        } | null;
        showToast({
          title:
            j?.error ??
            (res.status === 403
              ? "Só um Admin pode decidir a adoção deste dispositivo."
              : "Não foi possível concluir."),
          variant: "error",
        });
        return;
      }
      showToast({
        title:
          action === "merge"
            ? "Dispositivo fundido no cadastro existente. Histórico preservado."
            : action === "approve"
              ? "Dispositivo aprovado como novo."
              : "Dispositivo rejeitado e removido da quarentena.",
        variant: "success",
      });
      onSaved();
      onClose();
    } catch {
      showToast({ title: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
    } finally {
      setAdoptionBusy(false);
    }
  }

  const registeredClientLabel =
    detail?.clientId &&
    clients.find((c) => c.id === detail.clientId)?.name;

  return (
    <div
      className="fixed inset-0 z-[100] flex items-center justify-center bg-foreground/40 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="device-detail-title"
      onMouseDown={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
    >
      <div ref={dialogRef} tabIndex={-1} className="max-h-[90vh] w-full max-w-lg overflow-y-auto rounded-xl border border-border bg-surface p-4 shadow-xl sm:p-6">
        <div className="mb-4 flex items-start justify-between gap-2">
          <h2 id="device-detail-title" className="text-lg font-semibold text-foreground">Dispositivo</h2>
          <button
            type="button"
            onClick={onClose}
            aria-label="Fechar"
            className="flex min-h-10 min-w-10 items-center justify-center rounded-lg text-muted hover:bg-background hover:text-foreground"
          >
            <X className="h-5 w-5" aria-hidden />
          </button>
        </div>

        {loading ? (
          <LoadingSkeleton rows={5} />
        ) : !detail ? (
          <ErrorState
            title="Não foi possível carregar o dispositivo."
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
        ) : (
          <form onSubmit={onSave} className="space-y-3 text-sm">
            {detail.adoptionStatus === "pending" ? (
              <div className="rounded-lg border border-warning/40 bg-warning/10 px-3 py-3 text-xs">
                <p className="font-semibold text-foreground">
                  Reinstalação aguardando aprovação (Admin)
                </p>
                <p className="mt-1 text-muted">
                  Este agente sincronizou com chave nova, mas o MAC/hostname
                  bate com um dispositivo já cadastrado deste cliente. Ele
                  está em quarentena: não abre chamado nem entra nas
                  contagens até você decidir. Fundir mantém o histórico do
                  cadastro antigo e passa a usar a chave nova.
                </p>
                <div className="mt-2 flex flex-wrap gap-2">
                  {detail.possibleDuplicateOfDeviceId ? (
                    <button
                      type="button"
                      disabled={adoptionBusy}
                      onClick={() => void onAdoption("merge")}
                      className="min-h-10 rounded-lg bg-primary px-3 py-1.5 font-semibold text-on-primary disabled:opacity-50"
                    >
                      Fundir no dispositivo existente
                    </button>
                  ) : null}
                  <button
                    type="button"
                    disabled={adoptionBusy}
                    onClick={() => void onAdoption("approve")}
                    className="min-h-10 rounded-lg border border-border bg-surface px-3 py-1.5 font-semibold text-foreground disabled:opacity-50"
                  >
                    Aprovar como novo
                  </button>
                  <button
                    type="button"
                    disabled={adoptionBusy}
                    onClick={() => void onAdoption("reject")}
                    className="min-h-10 rounded-lg border border-danger/50 px-3 py-1.5 font-semibold text-danger disabled:opacity-50"
                  >
                    Rejeitar
                  </button>
                </div>
              </div>
            ) : null}
            <div className="rounded-lg border border-border bg-background/50 px-3 py-2 text-xs text-muted">
              <p>
                <span className="font-medium text-foreground">Status:</span>{" "}
                {detail.isOnline ? "Online" : "Offline"}
              </p>
              <p>
                <span className="font-medium text-foreground">Última sincronização:</span>{" "}
                {new Date(detail.lastSeenAt).toLocaleString("pt-BR")}
              </p>
              <p>
                <span className="font-medium text-foreground">Último boot do SO:</span>{" "}
                {detail.lastOsBootAt
                  ? new Date(detail.lastOsBootAt).toLocaleString("pt-BR")
                  : "—"}
              </p>
              <p>
                <span className="font-medium text-foreground">Temperatura CPU (aprox.):</span>{" "}
                {detail.cpuTempC != null ? `${detail.cpuTempC} °C` : "—"}
              </p>
              <p>
                <span className="font-medium text-foreground">Versão do agente:</span>{" "}
                {detail.agentVersion ?? "antiga (não reporta versão) — atualize o agente nesta máquina"}
              </p>
              <p>
                <span className="font-medium text-foreground">SO:</span> {detail.operatingSystem}
              </p>
              <p>
                <span className="font-medium text-foreground">IP / MAC:</span> {detail.ipAddress}{" "}
                / {detail.macAddress || "—"}
              </p>
              <p className="break-words">
                <span className="font-medium text-foreground">
                  RAM · Disco · CPU · GPU:
                </span>{" "}
                {formatHardwareSummaryLine(detail)}
              </p>
              <p className="break-words">
                <span className="font-medium text-foreground">Antivírus:</span>{" "}
                {formatAntivirusSummary(detail)}
              </p>
              <p className="flex flex-wrap items-center gap-2">
                <span className="inline-flex items-center gap-1.5 font-medium text-foreground">
                  <KeyRound className="h-4 w-4 text-primary" aria-hidden />
                  Chave do agente:
                </span>
                {/* Backend devolve a chave mascarada (**** + ultimos 4). */}
                <code className="font-mono text-xs text-foreground">
                  {detail.agentKey}
                </code>
                <button
                  type="button"
                  onClick={() => setConfirmRotate(true)}
                  disabled={rotating}
                  className="min-h-10 rounded-lg border border-border bg-surface px-3 py-1.5 text-xs font-semibold text-foreground transition hover:bg-background disabled:opacity-50"
                >
                  Rotacionar chave (Admin)
                </button>
              </p>
              <p className="text-muted">
                Por segurança, a chave aparece mascarada. O valor completo só
                é mostrado uma vez, ao rotacionar (Admin) — e a chave antiga
                para de funcionar na hora.
              </p>
              {rotatedKey ? (
                <p className="flex flex-wrap items-center gap-2 rounded-lg border border-warning/40 bg-warning/10 px-3 py-2">
                  <span className="font-medium text-foreground">
                    Nova chave (copie agora):
                  </span>
                  <MaskedSecret
                    value={rotatedKey}
                    label="nova chave do agente"
                    initiallyRevealed
                  />
                </p>
              ) : null}
            </div>

            <div>
              <label className="text-xs font-medium text-muted" htmlFor="device-client">Cliente (cadastro)</label>
              {clientLinkedByAgent ? (
                <p className="mt-1 rounded-lg border border-border bg-muted/30 px-3 py-2 text-foreground">
                  {registeredClientLabel ?? detail.clientName}
                  <span className="mt-1 block text-xs text-muted">
                    Vinculado pelo código da empresa na instalação do agente; não pode ser alterado aqui.
                  </span>
                </p>
              ) : (
                <select
                  id="device-client"
                  className="mt-1 min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2"
                  value={clientId}
                  onChange={(e) => setClientId(e.target.value)}
                >
                  <option value="">(sem cliente vinculado)</option>
                  {clients.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.name}
                    </option>
                  ))}
                </select>
              )}
            </div>

            <div>
              <label className="text-xs font-medium text-muted" htmlFor="device-client-name">Nome exibido (cliente)</label>
              <input
                id="device-client-name"
                className="mt-1 min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2"
                value={clientName}
                onChange={(e) => setClientName(e.target.value)}
                maxLength={200}
              />
            </div>

            <div>
              <label className="text-xs font-medium text-muted" htmlFor="device-hostname">Hostname</label>
              <input
                id="device-hostname"
                className="mt-1 min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2"
                value={hostname}
                onChange={(e) => setHostname(e.target.value)}
                maxLength={150}
              />
            </div>

            <div>
              <label className="text-xs font-medium text-muted" htmlFor="device-username">Usuário</label>
              <input
                id="device-username"
                className="mt-1 min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2"
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                maxLength={120}
              />
            </div>

            <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-4">
              <button
                type="button"
                onClick={() => setConfirmDelete(true)}
                disabled={deleting || saving}
                className="rounded-lg border border-danger/50 px-4 py-2 text-sm text-danger hover:bg-danger/10 disabled:opacity-50"
              >
                <Trash2 className="h-4 w-4" aria-hidden /> Excluir dispositivo
              </button>
              <div className="flex gap-2">
                <button
                  type="button"
                  onClick={onClose}
                  className="rounded-lg border border-border px-4 py-2 text-sm"
                >
                  Cancelar
                </button>
                <button
                  type="submit"
                  disabled={saving || deleting}
                  className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary disabled:opacity-50"
                >
                  {saving ? "Salvando…" : "Salvar"}
                </button>
              </div>
            </div>
          </form>
        )}
      </div>
      <ConfirmDialog
        open={confirmRotate}
        title="Rotacionar a chave do agente?"
        description="A chave atual para de funcionar imediatamente e o agente deste dispositivo só volta a sincronizar com a nova chave. A nova chave é mostrada uma única vez."
        confirmLabel="Rotacionar chave"
        busy={rotating}
        onConfirm={() => void onRotateAgentKey()}
        onCancel={() => setConfirmRotate(false)}
      />
      <ConfirmDialog
        open={confirmDelete}
        title="Excluir este dispositivo?"
        description="Ele sai do inventário. Chamados antigos continuam existindo, mas deixam de apontar para esta máquina."
        confirmLabel="Excluir dispositivo"
        busy={deleting}
        onConfirm={() => void onDelete()}
        onCancel={() => setConfirmDelete(false)}
      />
    </div>
  );
}

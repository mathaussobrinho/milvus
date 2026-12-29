"use client";

import { isTerminalStatus } from "@/components/tickets/ticketLabels";
import { apiFetch } from "@/lib/client-api";
import { unwrapItems } from "@/lib/pagination";
import { showToast } from "@/lib/toast";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useState } from "react";
import {
  History,
  Mail,
  MonitorSmartphone,
  Phone,
  RefreshCw,
  Timer,
  Trash2,
  UserRound,
  X,
} from "lucide-react";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { ErrorState, LoadingSkeleton } from "@/components/ui/States";
import { useModalA11y } from "@/components/ui/useModalA11y";
import { SlaBadge } from "./SlaBadge";
/** TicketDetailDto do backend (fase1-2), nomes reais dos campos. */
export type TicketDetail = {
  id: string;
  title: string;
  clientProvidedDescription: string | null;
  description: string | null;
  status: string;
  priority: string;
  clientId: string | null;
  clientName: string | null;
  assigneeAnalystId: string | null;
  assigneeName: string | null;
  deviceId: string | null;
  createdAt: string;
  updatedAt: string;
  requesterName: string | null;
  requesterEmail: string | null;
  requesterPhone: string | null;
  requesterDepartment: string | null;
  requesterRole: string | null;
  device: {
    id: string;
    hostname: string;
    username: string;
    operatingSystem: string;
    isOnline: boolean;
    lastSeenAt: string;
  } | null;
  firstResponseAt: string | null;
  resolvedAt: string | null;
  slaFirstResponseDueAt: string | null;
  slaResolutionDueAt: string | null;
  slaBreached: boolean;
  slaAtRisk: boolean;
  events:
    | {
        id: string;
        type: string;
        actorName: string;
        details: string | null;
        createdAt: string;
      }[]
    | null;
  comments: {
    id: string;
    body: string;
    isInternalOnly: boolean;
    authorName: string;
    isFromClient: boolean;
    authorAnalystId: string | null;
    createdAt: string;
  }[];
};

type ClientOption = { id: string; name: string };
type DeviceOption = { id: string; hostname: string; clientName: string };
type AnalystOption = { id: string; name: string };

type Props = {
  ticketId: string | null;
  onClose: () => void;
};

export function TicketDetailModal({ ticketId, onClose }: Props) {
  const router = useRouter();
  const [detail, setDetail] = useState<TicketDetail | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [commentBody, setCommentBody] = useState("");
  const [internalOnly, setInternalOnly] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [tab, setTab] = useState<"detalhes" | "comentários">("detalhes");
  const [clients, setClients] = useState<ClientOption[]>([]);
  const [devices, setDevices] = useState<DeviceOption[]>([]);
  const [editTitle, setEditTitle] = useState("");
  const [editInternal, setEditInternal] = useState("");
  const [editPriority, setEditPriority] = useState("medium");
  const [editStatus, setEditStatus] = useState("open");
  const [editClientId, setEditClientId] = useState("");
  const [editDeviceId, setEditDeviceId] = useState("");
  const [editAssigneeId, setEditAssigneeId] = useState("");
  const [analysts, setAnalysts] = useState<AnalystOption[]>([]);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const dialogRef = useModalA11y<HTMLDivElement>(Boolean(ticketId), onClose);

  const load = useCallback(async () => {
    if (!ticketId) return;
    setLoadError(null);
    try {
      const res = await apiFetch(`/api/v1/tickets/${ticketId}`);
      if (!res.ok) {
        setLoadError("Não foi possível carregar o chamado.");
        setDetail(null);
        return;
      }
      const data = (await res.json()) as TicketDetail;
      setDetail(data);
      setEditTitle(data.title);
      setEditInternal(data.description ?? "");
      setEditPriority(data.priority);
      setEditStatus(data.status);
      setEditClientId(data.clientId ?? "");
      setEditDeviceId(data.deviceId ?? "");
      setEditAssigneeId(data.assigneeAnalystId ?? "");
    } catch {
      setLoadError("Não foi possível conectar. Confira sua conexão e tente de novo.");
      setDetail(null);
    }
  }, [ticketId]);

  useEffect(() => {
    if (!ticketId) {
      setDetail(null);
      setCommentBody("");
      setInternalOnly(false);
      setTab("detalhes");
      return;
    }
    load();
  }, [ticketId, load]);

  useEffect(() => {
    if (!ticketId) return;
    let cancelled = false;
    (async () => {
      try {
        const [cRes, dRes, aRes] = await Promise.all([
          apiFetch("/api/v1/clients"),
          apiFetch("/api/v1/devices"),
          apiFetch("/api/v1/analysts"),
        ]);
        if (cancelled) return;
        if (cRes.ok) {
          const list = unwrapItems<{ id: string; name: string }>(
            await cRes.json(),
          );
          setClients(list.map((c) => ({ id: c.id, name: c.name })));
        }
        if (dRes.ok) {
          const list = unwrapItems<{
            id: string;
            hostname: string;
            clientName: string;
          }>(await dRes.json());
          setDevices(
            list.map((d) => ({
              id: d.id,
              hostname: d.hostname,
              clientName: d.clientName,
            })),
          );
        }
        if (aRes.ok) {
          const list = unwrapItems<{ id: string; name: string }>(
            await aRes.json(),
          );
          setAnalysts(list.map((x) => ({ id: x.id, name: x.name })));
        }
      } catch {
        /* ignore */
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [ticketId]);

  async function submitComment(e: React.FormEvent) {
    e.preventDefault();
    if (!ticketId || !commentBody.trim()) return;
    if (detail && isTerminalStatus(detail.status)) {
      showToast({
        title: "Chamado encerrado; não é possível comentar.",
        variant: "error",
      });
      return;
    }
    setSubmitting(true);
    try {
      const res = await apiFetch(`/api/v1/tickets/${ticketId}/comments`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          body: commentBody.trim(),
          isInternalOnly: internalOnly,
        }),
      });
      if (!res.ok) return;
      setCommentBody("");
      setInternalOnly(false);
      await load();
      router.refresh();
    } finally {
      setSubmitting(false);
    }
  }

  async function saveTicketEdits(e: React.FormEvent) {
    e.preventDefault();
    if (!ticketId) return;
    setSaveError(null);
    setSaving(true);
    try {
      const body: Record<string, unknown> = {
        title: editTitle.trim(),
        description: editInternal.trim() || null,
        updateDescription: true,
        priority: editPriority,
        status: editStatus,
        clientId: editClientId,
        deviceId: editDeviceId || null,
        updateAssignee: true,
        assigneeAnalystId: editAssigneeId ? editAssigneeId : null,
      };
      const res = await apiFetch(`/api/v1/tickets/${ticketId}`, {
        method: "PATCH",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(body),
      });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as { error?: string } | null;
        const message = j?.error ?? "Não foi possível salvar.";
        setSaveError(message);
        showToast({ title: "Erro ao salvar chamado", description: message, variant: "error" });
        if (detail) setEditStatus(detail.status);
        return;
      }
      await load();
      router.refresh();
      showToast({
        title: "Chamado atualizado",
        description: "Alterações salvas com sucesso.",
        variant: "success",
      });
    } catch {
      setSaveError("Não foi possível conectar. Confira sua conexão e tente de novo.");
      showToast({ title: "Erro ao salvar chamado", description: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
      if (detail) setEditStatus(detail.status);
    } finally {
      setSaving(false);
    }
  }

  async function deleteTicket() {
    if (!ticketId || !detail) return;
    setDeleting(true);
    try {
      const res = await apiFetch(`/api/v1/tickets/${ticketId}`, {
        method: "DELETE",
      });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as { error?: string } | null;
        showToast({
          title: "Erro ao excluir",
          description: j?.error ?? "Não foi possível excluir o chamado.",
          variant: "error",
        });
        return;
      }
      showToast({
        title: "Chamado excluído",
        description: "O registro foi removido.",
        variant: "success",
      });
      setConfirmDelete(false);
      onClose();
      router.refresh();
    } catch {
      showToast({
        title: "Erro ao excluir",
        description: "Não foi possível conectar. Confira sua conexão e tente de novo.",
        variant: "error",
      });
    } finally {
      setDeleting(false);
    }
  }

  if (!ticketId) return null;

  return (
    <div
      className="fixed inset-0 z-60 flex items-center justify-center bg-foreground/35 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="ticket-detail-title"
    >
      <div ref={dialogRef} tabIndex={-1} className="flex max-h-[90vh] w-full max-w-3xl flex-col overflow-hidden rounded-xl border border-border bg-surface shadow-2xl">
        <header className="flex shrink-0 items-start justify-between gap-3 border-b border-border px-5 py-4">
          <div className="min-w-0">
            <p className="font-mono text-xs text-primary">
              #{ticketId.slice(0, 8).toUpperCase()}
            </p>
            <h2
              id="ticket-detail-title"
              className="mt-1 text-lg font-semibold text-foreground"
            >
              {detail?.title ?? "Carregando…"}
            </h2>
            {detail?.clientName ? (
              <p className="mt-1 text-sm text-muted">{detail.clientName}</p>
            ) : null}
            {detail ? (
              <p className="mt-2 flex">
                <SlaBadge ticket={detail} />
              </p>
            ) : null}
          </div>
          <button
            type="button"
            onClick={onClose}
            className="flex min-h-10 min-w-10 shrink-0 items-center justify-center rounded-lg text-muted hover:bg-background hover:text-foreground"
            aria-label="Fechar"
          >
            <X className="h-5 w-5" aria-hidden />
          </button>
        </header>

        <div className="flex shrink-0 gap-2 border-b border-border px-5 py-2">
          <button
            type="button"
            onClick={() => setTab("detalhes")}
            className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
              tab === "detalhes"
                ? "bg-primary text-on-primary"
                : "text-foreground/70 hover:bg-background"
            }`}
          >
            Detalhes
          </button>
          <button
            type="button"
            onClick={() => setTab("comentários")}
            className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
              tab === "comentários"
                ? "bg-primary text-on-primary"
                : "text-foreground/70 hover:bg-background"
            }`}
          >
            Comentarios
            {detail ? (
              <span className="ml-1 rounded-full bg-primary/15 px-1.5 text-xs text-foreground">
                {detail.comments.length}
              </span>
            ) : null}
          </button>
        </div>

        <div className="min-h-0 flex-1 overflow-y-auto px-5 py-4">
          {loadError ? (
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
          ) : !detail ? (
            <LoadingSkeleton rows={5} />
          ) : tab === "detalhes" ? (
            <div className="space-y-5 text-sm text-foreground/90">
              {(() => {
                const requester = {
                  name: detail.requesterName,
                  email: detail.requesterEmail,
                  phone: detail.requesterPhone,
                  department: detail.requesterDepartment,
                  role: detail.requesterRole,
                };
                if (!requester.name && !requester.email && !requester.phone)
                  return null;
                return (
                  <section
                    aria-label="Solicitante"
                    className="rounded-lg border border-border bg-background/60 p-4"
                  >
                    <h3 className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-muted">
                      <UserRound className="h-4 w-4 text-primary" aria-hidden />
                      Solicitante
                    </h3>
                    <dl className="mt-2 grid gap-1.5 text-sm sm:grid-cols-2">
                      {requester.name ? (
                        <div>
                          <dt className="sr-only">Nome</dt>
                          <dd className="font-medium text-foreground">
                            {requester.name}
                            {requester.role ? (
                              <span className="font-normal text-muted">
                                {" "}
                                · {requester.role}
                              </span>
                            ) : null}
                          </dd>
                        </div>
                      ) : null}
                      {requester.department ? (
                        <div>
                          <dt className="sr-only">Setor</dt>
                          <dd className="text-muted">{requester.department}</dd>
                        </div>
                      ) : null}
                      {requester.email ? (
                        <div>
                          <dt className="sr-only">E-mail</dt>
                          <dd>
                            <a
                              className="inline-flex items-center gap-1.5 text-primary hover:underline"
                              href={`mailto:${requester.email}`}
                            >
                              <Mail className="h-4 w-4" aria-hidden />
                              {requester.email}
                            </a>
                          </dd>
                        </div>
                      ) : null}
                      {requester.phone ? (
                        <div>
                          <dt className="sr-only">Telefone</dt>
                          <dd>
                            <a
                              className="inline-flex items-center gap-1.5 text-primary hover:underline"
                              href={`tel:${requester.phone}`}
                            >
                              <Phone className="h-4 w-4" aria-hidden />
                              {requester.phone}
                            </a>
                          </dd>
                        </div>
                      ) : null}
                    </dl>
                  </section>
                );
              })()}
              <div className="rounded-lg border border-warning/35 bg-warning/10 p-4">
                <h3 className="text-xs font-semibold uppercase tracking-wide text-warning">
                  Relato do solicitante (não editável)
                </h3>
                <p className="mt-2 whitespace-pre-wrap text-foreground">
                  {detail.clientProvidedDescription?.trim() ||
                    "Nenhum relato registrado na abertura."}
                </p>
              </div>

              <form className="space-y-4" onSubmit={saveTicketEdits}>
                <h3 className="text-xs font-semibold uppercase tracking-wide text-muted">
                  Edição do chamado
                </h3>
                <div>
                  <label className="text-xs text-muted" htmlFor="ed-title">
                    Título
                  </label>
                  <input
                    id="ed-title"
                    className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                    value={editTitle}
                    onChange={(e) => setEditTitle(e.target.value)}
                  />
                </div>
                <div>
                  <label className="text-xs text-muted" htmlFor="ed-int">
                    Observações internas (equipe)
                  </label>
                  <textarea
                    id="ed-int"
                    rows={4}
                    className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                    value={editInternal}
                    onChange={(e) => setEditInternal(e.target.value)}
                    placeholder="Notas da equipe; visível conforme regras do chamado."
                  />
                </div>
                <div className="grid gap-3 sm:grid-cols-2">
                  <div>
                    <label className="text-xs text-muted" htmlFor="ed-st">
                      Status
                    </label>
                    <select
                      id="ed-st"
                      className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                      value={editStatus}
                      onChange={(e) => setEditStatus(e.target.value)}
                      aria-label="Status do chamado"
                    >
                      <option value="open" disabled={!!detail && isTerminalStatus(detail.status)}>
                        Aberto
                      </option>
                      <option
                        value="in_progress"
                        disabled={!!detail && isTerminalStatus(detail.status)}
                      >
                        Em andamento
                      </option>
                      <option value="waiting" disabled={!!detail && isTerminalStatus(detail.status)}>
                        Aguardando
                      </option>
                      <option value="resolved">Resolvido</option>
                      <option value="closed">Fechado</option>
                    </select>
                  </div>
                  <div>
                    <label className="text-xs text-muted" htmlFor="ed-pr">
                      Prioridade
                    </label>
                    <select
                      id="ed-pr"
                      className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                      value={editPriority}
                      onChange={(e) => setEditPriority(e.target.value)}
                    >
                      <option value="low">Baixa</option>
                      <option value="medium">Média</option>
                      <option value="high">Alta</option>
                      <option value="critical">Crítica</option>
                    </select>
                  </div>
                </div>
                <div>
                  <label className="text-xs text-muted" htmlFor="ed-cl">
                    Empresa / cliente vinculado
                  </label>
                  <select
                    id="ed-cl"
                    required
                    className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                    value={editClientId}
                    onChange={(e) => setEditClientId(e.target.value)}
                  >
                    <option value="">Selecione</option>
                    {clients.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.name}
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="text-xs text-muted" htmlFor="ed-dev">
                    Dispositivo
                  </label>
                  <select
                    id="ed-dev"
                    className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                    value={editDeviceId}
                    onChange={(e) => setEditDeviceId(e.target.value)}
                  >
                    <option value="">Nenhum</option>
                    {devices.map((d) => (
                      <option key={d.id} value={d.id}>
                        {d.clientName} — {d.hostname}
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="text-xs text-muted" htmlFor="ed-asg">
                    Responsável (analista)
                  </label>
                  <select
                    id="ed-asg"
                    className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                    value={editAssigneeId}
                    onChange={(e) => setEditAssigneeId(e.target.value)}
                  >
                    <option value="">Nenhum</option>
                    {analysts.map((a) => (
                      <option key={a.id} value={a.id}>
                        {a.name}
                      </option>
                    ))}
                  </select>
                </div>
                {saveError ? (
                  <p className="text-sm text-danger">{saveError}</p>
                ) : null}
                <button
                  type="submit"
                  disabled={saving}
                  className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover disabled:opacity-50"
                >
                  {saving ? "Salvando…" : "Salvar alterações"}
                </button>
              </form>

              {detail.device ? (
                <section
                  aria-label="Dispositivo"
                  className="rounded-lg border border-border bg-background/60 p-4"
                >
                  <h3 className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-muted">
                    <MonitorSmartphone className="h-4 w-4 text-primary" aria-hidden />
                    Dispositivo
                    <span
                      className={
                        detail.device.isOnline
                          ? "rounded bg-success/12 px-1.5 py-0.5 text-xs font-medium normal-case text-success"
                          : "rounded bg-background px-1.5 py-0.5 text-xs font-medium normal-case text-muted"
                      }
                    >
                      {detail.device.isOnline ? "Online" : "Offline"}
                    </span>
                  </h3>
                  <dl className="mt-2 grid gap-1.5 text-sm sm:grid-cols-2">
                    <div>
                      <dt className="text-xs text-muted">Computador</dt>
                      <dd className="font-medium text-foreground">
                        {detail.device.hostname}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted">Usuário</dt>
                      <dd>{detail.device.username || "—"}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted">Sistema</dt>
                      <dd>{detail.device.operatingSystem}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted">Último contato</dt>
                      <dd>
                        {new Date(detail.device.lastSeenAt).toLocaleString(
                          "pt-BR",
                        )}
                      </dd>
                    </div>
                  </dl>
                </section>
              ) : null}

              <section
                aria-label="SLA"
                className="rounded-lg border border-border bg-background/60 p-4"
              >
                <h3 className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-muted">
                  <Timer className="h-4 w-4 text-primary" aria-hidden />
                  SLA
                  <SlaBadge ticket={detail} />
                </h3>
                <dl className="mt-2 grid gap-1.5 text-sm sm:grid-cols-2">
                  <div>
                    <dt className="text-xs text-muted">1ª resposta até</dt>
                    <dd>
                      {detail.slaFirstResponseDueAt
                        ? new Date(
                            detail.slaFirstResponseDueAt,
                          ).toLocaleString("pt-BR")
                        : "—"}
                      {detail.firstResponseAt
                        ? ` · respondido em ${new Date(detail.firstResponseAt).toLocaleString("pt-BR")}`
                        : " · aguardando"}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted">Resolução até</dt>
                    <dd>
                      {detail.slaResolutionDueAt
                        ? new Date(detail.slaResolutionDueAt).toLocaleString(
                            "pt-BR",
                          )
                        : "—"}
                      {detail.resolvedAt
                        ? ` · resolvido em ${new Date(detail.resolvedAt).toLocaleString("pt-BR")}`
                        : ""}
                    </dd>
                  </div>
                </dl>
              </section>

              {detail.events && detail.events.length > 0 ? (
                <section
                  aria-label="Histórico"
                  className="rounded-lg border border-border bg-background/60 p-4"
                >
                  <h3 className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-muted">
                    <History className="h-4 w-4 text-primary" aria-hidden />
                    Histórico
                  </h3>
                  <ul className="mt-2 space-y-2 text-sm">
                    {detail.events.map((ev) => (
                      <li key={ev.id} className="flex flex-wrap gap-x-2">
                        <span className="text-xs text-muted">
                          {new Date(ev.createdAt).toLocaleString("pt-BR")}
                        </span>
                        <span className="font-medium text-foreground">
                          {ev.actorName}
                        </span>
                        <span className="text-muted">
                          {ev.details ?? ev.type}
                        </span>
                      </li>
                    ))}
                  </ul>
                </section>
              ) : null}

              <dl className="grid gap-2 border-t border-border pt-4 text-xs text-muted sm:grid-cols-2">
                <div>
                  <dt className="text-muted">Criado</dt>
                  <dd>{new Date(detail.createdAt).toLocaleString("pt-BR")}</dd>
                </div>
                <div>
                  <dt className="text-muted">Atualizado</dt>
                  <dd>{new Date(detail.updatedAt).toLocaleString("pt-BR")}</dd>
                </div>
              </dl>
            </div>
          ) : (
            <div className="space-y-6">
              <ul className="space-y-4">
                {detail.comments.length === 0 ? (
                  <li className="text-sm text-muted">Nenhum comentário ainda.</li>
                ) : (
                  detail.comments.map((c) => (
                    <li
                      key={c.id}
                      className="rounded-lg border border-border bg-background/70 p-3"
                    >
                      <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted">
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="font-semibold text-foreground">
                            {c.authorName}
                          </span>
                          {c.isFromClient ? (
                            <span className="rounded bg-info/12 px-1.5 py-0.5 text-xs font-medium uppercase text-info">
                              Cliente
                            </span>
                          ) : (
                            <span className="rounded bg-primary/12 px-1.5 py-0.5 text-xs font-medium uppercase text-primary">
                              Analista
                            </span>
                          )}
                          <span>
                            {new Date(c.createdAt).toLocaleString("pt-BR")}
                          </span>
                        </div>
                        <span
                          className={
                            c.isInternalOnly
                              ? "rounded bg-warning/12 px-1.5 py-0.5 text-warning"
                              : "rounded bg-info/12 px-1.5 py-0.5 text-info"
                          }
                        >
                          {c.isInternalOnly
                            ? "Somente analistas"
                            : "Cliente e analistas"}
                        </span>
                      </div>
                      <p className="mt-2 whitespace-pre-wrap text-sm text-foreground">
                        {c.body}
                      </p>
                    </li>
                  ))
                )}
              </ul>

              {detail && isTerminalStatus(detail.status) ? (
                <p className="mt-4 border-t border-border pt-4 text-sm text-muted">
                  Chamado encerrado: não é possível adicionar comentários nem reabrir o status.
                </p>
              ) : (
                <form className="space-y-3 border-t border-border pt-4" onSubmit={submitComment}>
                  <label
                    htmlFor="ticket-comment-body"
                    className="text-sm font-medium text-foreground"
                  >
                    Novo comentário
                  </label>
                  <textarea
                    id="ticket-comment-body"
                    required
                    rows={4}
                    className="w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted"
                    placeholder="Escreva o comentário..."
                    value={commentBody}
                    onChange={(e) => setCommentBody(e.target.value)}
                  />
                  <fieldset className="space-y-2 text-sm text-foreground/80">
                    <legend className="text-xs text-muted">Quem pode ver?</legend>
                    <label className="flex cursor-pointer items-start gap-2">
                      <input
                        type="radio"
                        name="vis"
                        checked={!internalOnly}
                        onChange={() => setInternalOnly(false)}
                        className="mt-1"
                      />
                      <span>
                        <span className="font-medium text-foreground">Cliente e analistas</span>
                        <span className="block text-xs text-muted">
                          Visível para a empresa (cliente) e para a equipe interna.
                        </span>
                      </span>
                    </label>
                    <label className="flex cursor-pointer items-start gap-2">
                      <input
                        type="radio"
                        name="vis"
                        checked={internalOnly}
                        onChange={() => setInternalOnly(true)}
                        className="mt-1"
                      />
                      <span>
                        <span className="font-medium text-foreground">Somente analistas</span>
                        <span className="block text-xs text-muted">
                          Nota interna; o cliente não vê este comentário.
                        </span>
                      </span>
                    </label>
                  </fieldset>
                  <button
                    type="submit"
                    disabled={submitting}
                    className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover disabled:opacity-50"
                  >
                    {submitting ? "Enviando…" : "Publicar comentário"}
                  </button>
                </form>
              )}
            </div>
          )}
        </div>

        <footer className="flex shrink-0 flex-wrap items-center justify-between gap-2 border-t border-border px-5 py-3">
          <button
            type="button"
            onClick={() => setConfirmDelete(true)}
            disabled={deleting || !detail}
            className="rounded-lg border border-danger/50 bg-danger/10 px-4 py-2 text-sm font-medium text-danger hover:bg-danger/15 disabled:cursor-not-allowed disabled:opacity-50"
          >
            <Trash2 className="h-4 w-4" aria-hidden />
            Excluir chamado
          </button>
          <button
            type="button"
            onClick={onClose}
            className="min-h-10 rounded-lg border border-border px-4 py-2 text-sm text-foreground/80 hover:bg-background"
          >
            Fechar
          </button>
        </footer>
      </div>
      <ConfirmDialog
        open={confirmDelete}
        title="Excluir este chamado?"
        description="O chamado, os comentários e o histórico serão apagados permanentemente. Essa ação não pode ser desfeita."
        confirmLabel="Excluir chamado"
        busy={deleting}
        onConfirm={() => void deleteTicket()}
        onCancel={() => setConfirmDelete(false)}
      />
    </div>
  );
}

"use client";

import { apiFetch, readApiErrorMessage } from "@/lib/client-api";
import { ticketProtocol, type WithProtocol } from "@/lib/ticket-protocol";
import { unwrapItems } from "@/lib/pagination";
import { showToast } from "@/lib/toast";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { X } from "lucide-react";
import { useModalA11y } from "@/components/ui/useModalA11y";

type DeviceOption = {
  id: string;
  hostname: string;
  clientName: string;
  clientId: string | null;
};

type AnalystOption = { id: string; name: string };

type ClientOption = {
  id: string;
  name: string;
};

type Props = {
  open: boolean;
  onClose: () => void;
};

export function NewTicketModal({ open, onClose }: Props) {
  const router = useRouter();
  const dialogRef = useModalA11y<HTMLDivElement>(open, onClose);
  const [title, setTitle] = useState("");
  const [clientMessage, setClientMessage] = useState("");
  const [internalNotes, setInternalNotes] = useState("");
  const [priority, setPriority] = useState("medium");
  const [deviceId, setDeviceId] = useState("");
  const [requesterClientId, setRequesterClientId] = useState("");
  const [devices, setDevices] = useState<DeviceOption[]>([]);
  const [clients, setClients] = useState<ClientOption[]>([]);
  const [analysts, setAnalysts] = useState<AnalystOption[]>([]);
  const [assigneeId, setAssigneeId] = useState("");
  const [requesterName, setRequesterName] = useState("");
  const [requesterEmail, setRequesterEmail] = useState("");
  const [requesterPhone, setRequesterPhone] = useState("");
  const [requesterDepartment, setRequesterDepartment] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    (async () => {
      try {
        const [dRes, cRes, aRes] = await Promise.all([
          apiFetch("/api/v1/devices"),
          apiFetch("/api/v1/clients"),
          apiFetch("/api/v1/analysts"),
        ]);
        if (!cancelled && (!dRes.ok || !cRes.ok || !aRes.ok)) {
          setError(
            "Não foi possível carregar empresas, dispositivos ou analistas. Feche e abra de novo.",
          );
        }
        if (aRes.ok && !cancelled) {
          const data = unwrapItems<{ id: string; name: string }>(await aRes.json());
          setAnalysts(data.map((x) => ({ id: x.id, name: x.name })));
        }
        if (cancelled) return;
        if (dRes.ok) {
          const data = unwrapItems<{
            id: string;
            hostname: string;
            clientName: string;
            clientId?: string | null;
          }>(await dRes.json());
          setDevices(
            data.map((x) => ({
              id: x.id,
              hostname: x.hostname,
              clientName: x.clientName,
              clientId: x.clientId ?? null,
            })),
          );
        }
        if (cRes.ok) {
          const data = unwrapItems<{
            id: string;
            name: string;
          }>(await cRes.json());
          setClients(data.map((x) => ({ id: x.id, name: x.name })));
        }
      } catch {
        if (!cancelled)
          setError("Não foi possível carregar as listas. Confira a conexão.");
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [open]);

  useEffect(() => {
    if (!open) {
      setTitle("");
      setClientMessage("");
      setInternalNotes("");
      setPriority("medium");
      setDeviceId("");
      setRequesterClientId("");
      setAssigneeId("");
      setRequesterName("");
      setRequesterEmail("");
      setRequesterPhone("");
      setRequesterDepartment("");
      setError(null);
      setLoading(false);
    }
  }, [open]);

  if (!open) return null;

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    setLoading(true);
    if (!requesterClientId) {
      setError("Selecione a empresa cliente.");
      setLoading(false);
      return;
    }
    if (requesterEmail.trim() && !requesterEmail.includes("@")) {
      setError("E-mail do solicitante inválido.");
      setLoading(false);
      return;
    }
    try {
      const body: Record<string, unknown> = {
        title: title.trim(),
        clientMessage: clientMessage.trim() || null,
        internalNotes: internalNotes.trim() || null,
        priority,
        clientId: requesterClientId,
        // Pessoa solicitante + responsável já na criação (contrato em
        // docs/frontend-contratos-api.md). O responsável também é
        // aplicado via PATCH logo abaixo, que o backend já aceita.
        requesterName: requesterName.trim() || null,
        requesterEmail: requesterEmail.trim() || null,
        requesterPhone: requesterPhone.trim() || null,
        requesterDepartment: requesterDepartment.trim() || null,
        assigneeAnalystId: assigneeId || null,
      };
      if (deviceId) body.deviceId = deviceId;
      const res = await apiFetch("/api/v1/tickets", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(body),
      });
      if (!res.ok) {
        const message = await readApiErrorMessage(res, "Falha ao criar chamado.");
        setError(message);
        showToast({ title: "Erro ao abrir chamado", description: message, variant: "error" });
        return;
      }
      const created = (await res.json().catch(() => null)) as
        | ({ id?: string } & Record<string, unknown>)
        | null;
      const createdId = typeof created?.id === "string" ? created.id : null;
      // Responsável na criação: PATCH que o backend atual já aceita.
      if (createdId && assigneeId) {
        await apiFetch(`/api/v1/tickets/${createdId}`, {
          method: "PATCH",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ updateAssignee: true, assigneeAnalystId: assigneeId }),
        }).catch(() => null);
      }
      // Pessoa solicitante nova entra no cadastro da empresa (funcionários),
      // para aparecer na lista do portal e receber os avisos.
      if (requesterName.trim()) {
        await apiFetch(`/api/v1/clients/${requesterClientId}/employees`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            name: requesterName.trim(),
            email: requesterEmail.trim() || null,
            phone: requesterPhone.trim() || null,
            department: requesterDepartment.trim() || null,
            role: null,
            isPrimary: false,
          }),
        }).catch(() => null);
      }
      const protocol = ticketProtocol(created as WithProtocol | null);
      onClose();
      showToast({
        title: protocol ? `Chamado ${protocol} aberto` : "Chamado aberto",
        description: "Chamado criado com sucesso.",
        variant: "success",
      });
      // Abre o chamado novo (sem sumir atrás de filtro ativo).
      if (createdId) router.push(`/tickets?ticket=${createdId}`);
      router.refresh();
    } catch {
      setError("Não foi possível conectar. Confira sua conexão e tente de novo.");
      showToast({
        title: "Erro ao abrir chamado",
        description: "Não foi possível conectar. Confira sua conexão e tente de novo.",
        variant: "error",
      });
    } finally {
      setLoading(false);
    }
  }

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-foreground/35 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="new-ticket-title"
    >
      <div ref={dialogRef} tabIndex={-1} className="relative flex max-h-[90vh] w-full max-w-5xl flex-col overflow-hidden rounded-xl border border-border bg-surface shadow-2xl">
        <div className="flex items-start justify-between border-b border-border px-5 py-4">
          <div>
            <h2
              id="new-ticket-title"
              className="text-lg font-semibold text-foreground"
            >
              Novo chamado
            </h2>
            <p className="mt-0.5 text-sm text-muted">
              Registre um chamado para a empresa cliente, já com a pessoa solicitante e o responsável.
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="flex min-h-10 min-w-10 items-center justify-center rounded-lg text-muted hover:bg-background hover:text-foreground"
            aria-label="Fechar"
          >
            <X className="h-5 w-5" aria-hidden />
          </button>
        </div>

        <form
          onSubmit={onSubmit}
          className="flex min-h-0 flex-1 flex-col overflow-y-auto"
        >
          <div className="grid flex-1 gap-0 md:grid-cols-2">
            <div className="space-y-4 border-b border-border p-5 md:border-b-0 md:border-r">
              <div>
                <label
                  className="text-xs font-medium uppercase tracking-wide text-muted"
                  htmlFor="nt-requester"
                >
                  Empresa cliente
                </label>
                <select
                  id="nt-requester"
                  required
                  className="mt-1.5 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                  value={requesterClientId}
                  onChange={(e) => {
                    setRequesterClientId(e.target.value);
                    setDeviceId("");
                  }}
                >
                  <option value="">Selecione a empresa</option>
                  {clients.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.name}
                    </option>
                  ))}
                </select>
              </div>
              <fieldset className="space-y-3 rounded-xl border border-border bg-background/50 p-3">
                <legend className="px-1 text-xs font-medium uppercase tracking-wide text-muted">
                  Pessoa solicitante
                </legend>
                <div>
                  <label className="text-xs text-muted" htmlFor="nt-req-name">Nome</label>
                  <input
                    id="nt-req-name"
                    maxLength={200}
                    autoComplete="name"
                    className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted"
                    value={requesterName}
                    onChange={(e) => setRequesterName(e.target.value)}
                    placeholder="Quem pediu (ex.: Maria do financeiro)"
                  />
                </div>
                <div>
                  <label className="text-xs text-muted" htmlFor="nt-req-email">
                    E-mail (recebe os avisos do chamado)
                  </label>
                  <input
                    id="nt-req-email"
                    type="email"
                    maxLength={200}
                    autoComplete="email"
                    className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted"
                    value={requesterEmail}
                    onChange={(e) => setRequesterEmail(e.target.value)}
                    placeholder="maria@empresa.com.br"
                  />
                </div>
                <div className="grid gap-3 sm:grid-cols-2">
                  <div>
                    <label className="text-xs text-muted" htmlFor="nt-req-phone">Telefone</label>
                    <input
                      id="nt-req-phone"
                      type="tel"
                      maxLength={50}
                      className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted"
                      value={requesterPhone}
                      onChange={(e) => setRequesterPhone(e.target.value)}
                      placeholder="Opcional"
                    />
                  </div>
                  <div>
                    <label className="text-xs text-muted" htmlFor="nt-req-dept">Setor</label>
                    <input
                      id="nt-req-dept"
                      maxLength={120}
                      className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted"
                      value={requesterDepartment}
                      onChange={(e) => setRequesterDepartment(e.target.value)}
                      placeholder="Opcional"
                    />
                  </div>
                </div>
              </fieldset>
              <div>
                <label
                  className="text-xs font-medium uppercase tracking-wide text-muted"
                  htmlFor="nt-title"
                >
                  Assunto
                </label>
                <input
                  id="nt-title"
                  required
                  className="mt-1.5 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted"
                  value={title}
                  maxLength={200}
                  onChange={(e) => setTitle(e.target.value)}
                  placeholder="Ex.: VPN caiu na unidade central"
                />
              </div>
              <div>
                <label
                  className="text-xs font-medium uppercase tracking-wide text-muted"
                  htmlFor="nt-client-msg"
                >
                  Relato do solicitante
                </label>
                <p className="mt-0.5 text-xs text-muted">
                  Texto informado pelo cliente; não pode ser alterado depois.
                </p>
                <textarea
                  id="nt-client-msg"
                  rows={4}
                  className="mt-1.5 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted"
                  value={clientMessage}
                  maxLength={4000}
                  onChange={(e) => setClientMessage(e.target.value)}
                  placeholder="O que o cliente relatou..."
                />
              </div>
              <div>
                <label
                  className="text-xs font-medium uppercase tracking-wide text-muted"
                  htmlFor="nt-internal"
                >
                  Observações internas (opcional)
                </label>
                <textarea
                  id="nt-internal"
                  rows={3}
                  className="mt-1.5 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground placeholder:text-muted"
                  value={internalNotes}
                  maxLength={4000}
                  onChange={(e) => setInternalNotes(e.target.value)}
                  placeholder="Notas da equipe..."
                />
              </div>
            </div>

            <div className="space-y-4 p-5">
              <div>
                <label
                  className="text-xs font-medium uppercase tracking-wide text-muted"
                  htmlFor="nt-priority"
                >
                  Prioridade
                </label>
                <select
                  id="nt-priority"
                  className="mt-1.5 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                  value={priority}
                  onChange={(e) => setPriority(e.target.value)}
                >
                  <option value="low">Baixa</option>
                  <option value="medium">Média</option>
                  <option value="high">Alta</option>
                  <option value="critical">Crítica</option>
                </select>
              </div>
              <div>
                <label
                  className="text-xs font-medium uppercase tracking-wide text-muted"
                  htmlFor="nt-assignee"
                >
                  Responsável (analista)
                </label>
                <select
                  id="nt-assignee"
                  className="mt-1.5 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                  value={assigneeId}
                  onChange={(e) => setAssigneeId(e.target.value)}
                >
                  <option value="">Sem responsável por enquanto</option>
                  {analysts.map((a) => (
                    <option key={a.id} value={a.id}>
                      {a.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label
                  className="text-xs font-medium uppercase tracking-wide text-muted"
                  htmlFor="nt-device"
                >
                  Dispositivo
                </label>
                <select
                  id="nt-device"
                  className="mt-1.5 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground"
                  value={deviceId}
                  onChange={(e) => setDeviceId(e.target.value)}
                >
                  <option value="">Nenhum</option>
                  {devices
                    .filter((d) => !requesterClientId || d.clientId === requesterClientId)
                    .map((d) => (
                      <option key={d.id} value={d.id}>
                        {d.hostname}
                      </option>
                    ))}
                </select>
              </div>
            </div>
          </div>

          {error ? (
            <p className="px-5 text-sm text-danger">{error}</p>
          ) : null}

          <div className="flex flex-wrap justify-end gap-2 border-t border-border bg-background/60 px-5 py-4">
            <button
              type="button"
              onClick={onClose}
              className="rounded-lg border border-border px-4 py-2 text-sm font-medium text-foreground/80 hover:bg-background"
            >
              Cancelar
            </button>
            <button
              type="submit"
              disabled={loading}
              className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover disabled:opacity-50"
            >
              {loading ? "Enviando…" : "Abrir chamado"}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

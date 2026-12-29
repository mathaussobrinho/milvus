export const priorityLabel: Record<string, string> = {
  low: "Baixa",
  medium: "Média",
  high: "Alta",
  critical: "Crítica",
};

export const statusLabel: Record<string, string> = {
  open: "Aberto",
  in_progress: "Em andamento",
  waiting: "Aguardando",
  resolved: "Resolvido",
  closed: "Fechado",
};

export type TicketRow = {
  id: string;
  title: string;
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
  // Campos opcionais: aparecem na tela só se a API entregar (defensivo).
  requesterName?: string | null;
  slaDueAt?: string | null;
  dueAt?: string | null;
  slaDeadlineAt?: string | null;
  slaStatus?: string | null;
  slaBreached?: boolean | null;
};

export type SlaInfo = {
  label: string;
  tone: "danger" | "warning" | "success" | "muted";
};

/**
 * Indicador de SLA defensivo: usa slaDueAt/dueAt/slaDeadlineAt,
 * slaBreached ou slaStatus quando a API entregar; sem campo, sem selo.
 */
export function slaInfo(
  ticket: Pick<
    TicketRow,
    "status" | "slaDueAt" | "dueAt" | "slaDeadlineAt" | "slaStatus" | "slaBreached"
  >,
  now: Date = new Date(),
): SlaInfo | null {
  if (isTerminalStatus(ticket.status)) return null;
  const status = ticket.slaStatus?.trim().toLowerCase();
  if (ticket.slaBreached || status === "breached" || status === "overdue") {
    return { label: "SLA vencido", tone: "danger" };
  }
  const dueRaw = ticket.slaDueAt ?? ticket.dueAt ?? ticket.slaDeadlineAt;
  if (dueRaw) {
    const due = new Date(dueRaw);
    if (!Number.isNaN(due.getTime())) {
      const diffMs = due.getTime() - now.getTime();
      const absH = Math.abs(diffMs) / 3_600_000;
      const amount =
        absH < 1
          ? `${Math.max(1, Math.round(absH * 60))} min`
          : absH < 48
            ? `${Math.round(absH)} h`
            : `${Math.round(absH / 24)} d`;
      if (diffMs < 0) return { label: `SLA vencido há ${amount}`, tone: "danger" };
      if (absH <= 4) return { label: `SLA vence em ${amount}`, tone: "warning" };
      return { label: `SLA até ${due.toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" })}`, tone: "muted" };
    }
  }
  if (status === "at_risk" || status === "warning") {
    return { label: "SLA em risco", tone: "warning" };
  }
  if (status === "ok" || status === "on_track") {
    return { label: "SLA em dia", tone: "success" };
  }
  return null;
}

export const VIEW_STORAGE_KEY = "visohelp:tickets:view";

export type TicketsViewMode = "list" | "kanban" | "grid";

export const KANBAN_COLUMNS = [
  { id: "open", title: "A fazer", status: "open" as const },
  { id: "in_progress", title: "Atendendo", status: "in_progress" as const },
  { id: "waiting", title: "Pausado / Aguardando", status: "waiting" as const },
  { id: "done", title: "Finalizado", status: "done" as const },
] as const;

/** Coluna Kanban de destino -> status na API (null = sem alteração). */
export function apiStatusFromDropColumn(
  columnId: string,
  currentStatus: string,
): string | null {
  if (columnId === "done") {
    if (currentStatus === "resolved" || currentStatus === "closed") return null;
    return "resolved";
  }
  if (columnId === currentStatus) return null;
  return columnId;
}

export function columnForStatus(status: string): string {
  if (status === "resolved" || status === "closed") return "done";
  if (status === "open") return "open";
  if (status === "in_progress") return "in_progress";
  if (status === "waiting") return "waiting";
  return "open";
}

/** Chamado encerrado: nao reabre nem aceita comentarios do cliente. */
export function isTerminalStatus(status: string): boolean {
  const s = status.trim().toLowerCase();
  return s === "resolved" || s === "closed";
}

/** Primeiros 8 caracteres do GUID, para exibir como numero do chamado. */
export function shortTicketId(id: string): string {
  return id.slice(0, 8).toUpperCase();
}

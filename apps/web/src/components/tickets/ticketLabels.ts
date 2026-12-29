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

/**
 * TicketListItemDto do backend (fase1-2). A listagem NAO traz solicitante
 * (requesterName so existe no TicketDetailDto), entao o card nao mostra
 * solicitante ate o backend incluir na lista.
 */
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
  firstResponseAt: string | null;
  resolvedAt: string | null;
  slaFirstResponseDueAt: string | null;
  slaResolutionDueAt: string | null;
  slaBreached: boolean;
  slaAtRisk: boolean;
};

export type SlaFields = Pick<
  TicketRow,
  | "status"
  | "firstResponseAt"
  | "resolvedAt"
  | "slaFirstResponseDueAt"
  | "slaResolutionDueAt"
  | "slaBreached"
  | "slaAtRisk"
>;

export type SlaInfo = {
  label: string;
  tone: "danger" | "warning" | "success" | "muted";
};

function formatDuration(absMs: number): string {
  const absH = absMs / 3_600_000;
  if (absH < 1) return `${Math.max(1, Math.round(absH * 60))} min`;
  if (absH < 48) return `${Math.round(absH)} h`;
  return `${Math.round(absH / 24)} d`;
}

/**
 * Indicador de SLA a partir dos campos reais do DTO.
 * Obs.: na listagem o backend sempre manda slaAtRisk=false, entao o risco
 * tambem e calculado aqui (prazo nas proximas 2h, mesma janela do backend).
 */
export function slaInfo(
  ticket: SlaFields,
  now: Date = new Date(),
): SlaInfo | null {
  if (isTerminalStatus(ticket.status)) return null;

  const deadlines: { label: string; due: Date }[] = [];
  if (!ticket.firstResponseAt && ticket.slaFirstResponseDueAt) {
    deadlines.push({
      label: "1ª resposta",
      due: new Date(ticket.slaFirstResponseDueAt),
    });
  }
  if (!ticket.resolvedAt && ticket.slaResolutionDueAt) {
    deadlines.push({
      label: "resolução",
      due: new Date(ticket.slaResolutionDueAt),
    });
  }
  const valid = deadlines.filter((d) => !Number.isNaN(d.due.getTime()));
  if (valid.length === 0) {
    return ticket.slaBreached
      ? { label: "SLA vencido", tone: "danger" }
      : null;
  }
  valid.sort((a, b) => a.due.getTime() - b.due.getTime());
  const next = valid[0];
  const diffMs = next.due.getTime() - now.getTime();

  if (ticket.slaBreached || diffMs < 0) {
    return {
      label:
        diffMs < 0
          ? `SLA ${next.label} vencido há ${formatDuration(-diffMs)}`
          : "SLA vencido",
      tone: "danger",
    };
  }
  if (ticket.slaAtRisk || diffMs <= 2 * 3_600_000) {
    return {
      label: `SLA ${next.label} vence em ${formatDuration(diffMs)}`,
      tone: "warning",
    };
  }
  return {
    label: `SLA ${next.label} até ${next.due.toLocaleString("pt-BR", {
      day: "2-digit",
      month: "2-digit",
      hour: "2-digit",
      minute: "2-digit",
    })}`,
    tone: "muted",
  };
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

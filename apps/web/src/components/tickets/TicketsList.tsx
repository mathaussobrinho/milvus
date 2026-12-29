"use client";

import { TicketStatusSelect } from "@/components/tickets/TicketStatusSelect";
import { ticketProtocol } from "@/lib/ticket-protocol";
import type { TicketRow } from "./ticketLabels";
import { priorityLabel, shortTicketId, statusLabel } from "./ticketLabels";
import { SlaBadge } from "./SlaBadge";

function ticketLabel(ticket: TicketRow) {
  return ticketProtocol(ticket) ?? `#${shortTicketId(ticket.id)}`;
}

function priorityBadgeClass(p: string) {
  if (p === "high" || p === "critical")
    return "bg-danger/15 text-danger ring-1 ring-danger/30";
  return "bg-primary/10 text-primary ring-1 ring-primary/25";
}

type Props = {
  tickets: TicketRow[];
  onTicketOpen?: (ticket: TicketRow) => void;
};

export function TicketsList({ tickets, onTicketOpen }: Props) {
  return (
    <div className="overflow-x-auto rounded-xl border border-border bg-surface shadow-sm">
      <table className="min-w-full text-left text-xs">
        <thead className="border-b border-border bg-background uppercase tracking-wide text-muted">
          <tr>
            <th className="whitespace-nowrap px-3 py-2 font-medium">Protocolo</th>
            <th className="min-w-[200px] px-3 py-2 font-medium">Título</th>
            <th className="min-w-[120px] px-3 py-2 font-medium">Cliente</th>
            <th className="min-w-[100px] px-3 py-2 font-medium">Analista</th>
            <th className="whitespace-nowrap px-3 py-2 font-medium">Prioridade</th>
            <th className="whitespace-nowrap px-3 py-2 font-medium">Status</th>
            <th className="whitespace-nowrap px-3 py-2 font-medium">Criado</th>
            <th className="whitespace-nowrap px-3 py-2 font-medium">Atualizado</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border text-foreground">
          {tickets.map((t) => (
            <tr
              key={t.id}
              className="cursor-pointer hover:bg-background/80 focus-visible:bg-background focus-visible:outline-2 focus-visible:outline-primary"
              onClick={() => onTicketOpen?.(t)}
              onKeyDown={(e) => {
                if (e.key === "Enter" || e.key === " ") {
                  e.preventDefault();
                  onTicketOpen?.(t);
                }
              }}
              tabIndex={onTicketOpen ? 0 : undefined}
              aria-label={`Abrir chamado ${t.title}`}
            >
              <td className="whitespace-nowrap px-3 py-2 font-mono text-xs text-muted">
                {ticketLabel(t)}
              </td>
              <td className="px-3 py-2">
                <p className="max-w-md truncate text-sm font-medium">{t.title}</p>
                {t.description ? (
                  <p className="mt-0.5 line-clamp-1 text-xs text-muted">
                    {t.description}
                  </p>
                ) : null}
                <span className="mt-1 flex">
                  <SlaBadge ticket={t} />
                </span>
              </td>
              <td className="max-w-[160px] px-3 py-2 text-muted">
                <span className="line-clamp-2 text-xs">
                  {t.clientName ?? "—"}
                </span>
              </td>
              <td className="max-w-[140px] px-3 py-2 text-muted">
                <span className="line-clamp-2 text-xs">
                  {t.assigneeName ?? "—"}
                </span>
              </td>
              <td className="whitespace-nowrap px-3 py-2">
                <span
                  className={`inline-flex rounded-full px-2 py-0.5 text-xs font-semibold ${priorityBadgeClass(t.priority)}`}
                >
                  {priorityLabel[t.priority] ?? t.priority}
                </span>
              </td>
              <td
                className="whitespace-nowrap px-3 py-2"
                onClick={(e) => e.stopPropagation()}
                onKeyDown={(e) => e.stopPropagation()}
              >
                <TicketStatusSelect
                  ticketId={t.id}
                  current={t.status}
                  label={statusLabel[t.status] ?? t.status}
                />
              </td>
              <td className="whitespace-nowrap px-3 py-2 text-muted">
                {new Date(t.createdAt).toLocaleString("pt-BR", {
                  day: "2-digit",
                  month: "2-digit",
                  year: "2-digit",
                  hour: "2-digit",
                  minute: "2-digit",
                })}
              </td>
              <td className="whitespace-nowrap px-3 py-2 text-muted">
                {new Date(t.updatedAt).toLocaleString("pt-BR", {
                  day: "2-digit",
                  month: "2-digit",
                  year: "2-digit",
                  hour: "2-digit",
                  minute: "2-digit",
                })}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

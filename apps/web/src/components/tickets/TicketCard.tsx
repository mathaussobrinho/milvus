"use client";

import type {
  DraggableAttributes,
  DraggableSyntheticListeners,
} from "@dnd-kit/core";
import type { CSSProperties } from "react";
import type { TicketRow } from "./ticketLabels";
import { GripVertical } from "lucide-react";
import { priorityLabel, shortTicketId, statusLabel } from "./ticketLabels";
import { SlaBadge } from "./SlaBadge";

function priorityClass(p: string) {
  if (p === "high" || p === "critical")
    return "border-danger/40 bg-danger/15 text-danger";
  if (p === "medium") return "border-primary/40 bg-primary/15 text-primary";
  return "border-border bg-background text-foreground/80";
}

type DragProps = {
  nodeRef: (node: HTMLElement | null) => void;
  style?: CSSProperties;
  listeners?: DraggableSyntheticListeners;
  attributes?: DraggableAttributes;
  isDragging?: boolean;
};

type Props = {
  ticket: TicketRow;
  dragProps?: DragProps;
  onOpen?: () => void;
};

function CardInner({ ticket }: { ticket: TicketRow }) {
  const dt = (s: string) =>
    new Date(s).toLocaleString("pt-BR", {
      day: "2-digit",
      month: "2-digit",
      hour: "2-digit",
      minute: "2-digit",
    });

  return (
    <>
        <p className="font-mono text-xs text-muted">#{shortTicketId(ticket.id)}</p>
      <p className="mt-1 line-clamp-2 font-medium leading-snug">{ticket.title}</p>
      {ticket.clientName ? (
        <p className="mt-1 truncate text-xs text-muted">{ticket.clientName}</p>
      ) : null}
      {ticket.assigneeName ? (
        <p className="mt-0.5 truncate text-xs text-muted">
          Analista: {ticket.assigneeName}
        </p>
      ) : null}
      {ticket.requesterName ? (
        <p className="mt-0.5 truncate text-xs text-muted">
          Solicitante: {ticket.requesterName}
        </p>
      ) : null}
      <div className="mt-2 flex flex-wrap gap-1.5">
        <span
          className={`rounded border px-1.5 py-0.5 text-xs font-semibold uppercase ${priorityClass(ticket.priority)}`}
        >
          {priorityLabel[ticket.priority] ?? ticket.priority}
        </span>
        <span className="rounded border border-border bg-background px-1.5 py-0.5 text-xs text-foreground/75">
          {statusLabel[ticket.status] ?? ticket.status}
        </span>
        <SlaBadge ticket={ticket} />
      </div>
      <p className="mt-2 text-xs text-muted">
        {dt(ticket.createdAt)} · {dt(ticket.updatedAt)}
      </p>
    </>
  );
}

export function TicketCard({ ticket, dragProps, onOpen }: Props) {
  const shellClass = `rounded-lg border border-border bg-surface text-left text-sm text-foreground shadow-sm ${
    dragProps?.isDragging ? "opacity-60 ring-2 ring-primary/50" : ""
  }`;

  if (dragProps?.listeners) {
    const { nodeRef, style, listeners, attributes } = dragProps;
    return (
      <div
        ref={nodeRef}
        style={style}
        className={`flex gap-1.5 p-2 ${shellClass}`}
      >
        <button
          type="button"
          className="mt-0.5 flex min-h-10 min-w-10 shrink-0 cursor-grab touch-none items-center justify-center rounded border border-border bg-background text-muted hover:bg-primary/5 hover:text-foreground active:cursor-grabbing"
          {...listeners}
          {...attributes}
          aria-label="Arrastar chamado"
        >
          <GripVertical className="h-4 w-4" aria-hidden />
        </button>
        <div
          className="min-w-0 flex-1 cursor-pointer rounded-md py-1 pl-0.5 pr-1 outline-none hover:bg-primary/[0.06] focus-visible:ring-2 focus-visible:ring-primary/50"
          onClick={onOpen}
          onKeyDown={(e) => {
            if (e.key === "Enter" || e.key === " ") {
              e.preventDefault();
              onOpen?.();
            }
          }}
          role={onOpen ? "button" : undefined}
          tabIndex={onOpen ? 0 : undefined}
        >
          <CardInner ticket={ticket} />
        </div>
      </div>
    );
  }

  return (
    <article
      className={`cursor-pointer p-3 transition-colors hover:bg-primary/[0.04] ${shellClass}`}
      onClick={onOpen}
      onKeyDown={(e) => {
        if (e.key === "Enter" || e.key === " ") {
          e.preventDefault();
          onOpen?.();
        }
      }}
      role={onOpen ? "button" : undefined}
      tabIndex={onOpen ? 0 : undefined}
    >
      <CardInner ticket={ticket} />
    </article>
  );
}

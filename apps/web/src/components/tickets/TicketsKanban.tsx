"use client";

import {
  DndContext,
  type DragEndEvent,
  PointerSensor,
  useDraggable,
  useDroppable,
  useSensor,
  useSensors,
} from "@dnd-kit/core";
import { CSS } from "@dnd-kit/utilities";
import { useRouter } from "next/navigation";
import { useMemo } from "react";
import { apiFetch } from "@/lib/client-api";
import { showToast } from "@/lib/toast";
import { TicketCard } from "./TicketCard";
import {
  KANBAN_COLUMNS,
  apiStatusFromDropColumn,
  columnForStatus,
  isTerminalStatus,
  type TicketRow,
} from "./ticketLabels";

function colDroppableId(columnId: string) {
  return `col:${columnId}`;
}

function resolveDropColumn(
  overId: string | number | null | undefined,
  tickets: TicketRow[],
): string | null {
  if (overId == null) return null;
  const s = String(overId);
  if (s.startsWith("col:")) return s.slice(4);
  const t = tickets.find((x) => x.id === s);
  return t ? columnForStatus(t.status) : null;
}

function KanbanColumn({
  columnId,
  title,
  tickets,
  onTicketOpen,
}: {
  columnId: string;
  title: string;
  tickets: TicketRow[];
  onTicketOpen?: (ticket: TicketRow) => void;
}) {
  const { setNodeRef, isOver } = useDroppable({
    id: colDroppableId(columnId),
  });

  const headerAccent =
    columnId === "done"
      ? "border-l-success"
      : columnId === "in_progress"
        ? "border-l-primary"
        : columnId === "waiting"
          ? "border-l-warning"
          : "border-l-info";

  return (
    <div
      ref={setNodeRef}
      className={`flex min-h-[320px] min-w-[270px] flex-1 flex-col rounded-3xl border border-border bg-surface/70 p-3 shadow-[var(--shadow-card)] backdrop-blur transition-all duration-200 ${
        isOver ? "scale-[1.01] bg-primary/8 ring-2 ring-primary/50" : ""
      }`}
    >
      <div
        className={`mb-3 flex items-center justify-between gap-2 rounded-2xl border-l-4 ${headerAccent} bg-background/90 px-3 py-2.5 shadow-sm`}
      >
        <h3 className="text-sm font-bold tracking-tight text-foreground">{title}</h3>
        <span className="rounded-full bg-primary/12 px-2.5 py-0.5 text-xs font-bold text-primary">
          {tickets.length}
        </span>
      </div>
      <div className="flex flex-1 flex-col gap-2">
        {tickets.length === 0 ? (
          <p className="flex flex-1 items-center justify-center rounded-2xl border border-dashed border-border px-4 py-8 text-center text-xs text-muted">
            Nenhum chamado aqui. Arraste um card pra esta coluna.
          </p>
        ) : null}
        {tickets.map((t) => (
          <DraggableTicket
            key={t.id}
            ticket={t}
            onOpen={onTicketOpen ? () => onTicketOpen(t) : undefined}
          />
        ))}
      </div>
    </div>
  );
}

function DraggableTicket({
  ticket,
  onOpen,
}: {
  ticket: TicketRow;
  onOpen?: () => void;
}) {
  const { attributes, listeners, setNodeRef, transform, isDragging } =
    useDraggable({ id: ticket.id });

  const style = transform
    ? { transform: CSS.Translate.toString(transform) }
    : undefined;

  return (
    <TicketCard
      ticket={ticket}
      onOpen={onOpen}
      dragProps={{
        nodeRef: setNodeRef,
        style: style ?? {},
        listeners,
        attributes,
        isDragging,
      }}
    />
  );
}

type Props = {
  tickets: TicketRow[];
  onTicketsChange: (next: TicketRow[]) => void;
  onTicketOpen?: (ticket: TicketRow) => void;
};

export function TicketsKanban({
  tickets,
  onTicketsChange,
  onTicketOpen,
}: Props) {
  const router = useRouter();
  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: 6 } }),
  );

  const byColumn = useMemo(() => {
    const map: Record<string, TicketRow[]> = {
      open: [],
      in_progress: [],
      waiting: [],
      done: [],
    };
    for (const t of tickets) {
      const c = columnForStatus(t.status);
      map[c]?.push(t);
    }
    return map;
  }, [tickets]);

  async function handleDragEnd(event: DragEndEvent) {
    const { active, over } = event;
    const ticketId = String(active.id);
    const ticket = tickets.find((x) => x.id === ticketId);
    if (!ticket) return;

    const targetCol = resolveDropColumn(over?.id, tickets);
    if (!targetCol) return;

    if (isTerminalStatus(ticket.status) && targetCol !== "done") {
      showToast({
        title: "Chamado encerrado não pode ser reaberto.",
        variant: "error",
      });
      return;
    }

    const nextStatus = apiStatusFromDropColumn(targetCol, ticket.status);
    if (!nextStatus || nextStatus === ticket.status) return;

    const prev = tickets;
    const optimistic = tickets.map((x) =>
      x.id === ticketId
        ? { ...x, status: nextStatus, updatedAt: new Date().toISOString() }
        : x,
    );
    onTicketsChange(optimistic);

    try {
      const res = await apiFetch(`/api/v1/tickets/${ticketId}`, {
        method: "PATCH",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ status: nextStatus }),
      });
      if (!res.ok) {
        const j = (await res.json().catch(() => null)) as { error?: string } | null;
        showToast({
          title: j?.error ?? "Não foi possível alterar o status.",
          variant: "error",
        });
        onTicketsChange(prev);
        return;
      }
      router.refresh();
    } catch {
      onTicketsChange(prev);
      showToast({ title: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
    }
  }

  return (
    <DndContext sensors={sensors} onDragEnd={handleDragEnd}>
      <div className="flex flex-col gap-4 lg:flex-row lg:items-start lg:overflow-x-auto">
        {KANBAN_COLUMNS.map((col) => (
          <KanbanColumn
            key={col.id}
            columnId={col.id}
            title={col.title}
            tickets={byColumn[col.id] ?? []}
            onTicketOpen={onTicketOpen}
          />
        ))}
      </div>
    </DndContext>
  );
}

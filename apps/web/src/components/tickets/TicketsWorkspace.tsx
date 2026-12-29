"use client";

import { useState, useSyncExternalStore } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { useTicketsUi } from "@/components/tickets/TicketsUiContext";
import { TicketDetailModal } from "./TicketDetailModal";
import { TicketsGrid } from "./TicketsGrid";
import { TicketsKanban } from "./TicketsKanban";
import { TicketsList } from "./TicketsList";
import { ViewToggle } from "./ViewToggle";
import {
  TICKET_FILTER_ASSIGNEE_NONE,
  TicketsFiltersStrip,
} from "./TicketsFiltersStrip";
import { Plus, RefreshCw, SearchX } from "lucide-react";
import { matchesSearch } from "@/lib/text-search";
import { ticketProtocol } from "@/lib/ticket-protocol";
import { EmptyState, ErrorState } from "@/components/ui/States";
import { Pagination, paginate } from "@/components/ui/Pagination";
import {
  VIEW_STORAGE_KEY,
  type TicketRow,
  type TicketsViewMode,
} from "./ticketLabels";

type Props = {
  initialTickets: TicketRow[] | null;
  initialClients: { id: string; name: string }[];
  initialAnalysts: { id: string; name: string }[];
};

function readStoredView(): TicketsViewMode {
  if (typeof window === "undefined") return "list";
  try {
    const v = localStorage.getItem(VIEW_STORAGE_KEY);
    if (v === "kanban" || v === "grid" || v === "list") return v;
  } catch {
    /* ignore */
  }
  return "list";
}

const uuidRe =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[1-5][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;

export function TicketsWorkspace({
  initialTickets,
  initialClients,
  initialAnalysts,
}: Props) {
  const { openNewTicket } = useTicketsUi();
  const router = useRouter();
  const searchParams = useSearchParams();
  const storedView = useSyncExternalStore(
    () => () => {},
    readStoredView,
    () => "list" as TicketsViewMode,
  );
  const [viewOverride, setViewOverride] = useState<TicketsViewMode | null>(null);
  const view = viewOverride ?? storedView;
  const setView = setViewOverride;

  // Atualizações otimistas do kanban por cima da lista do servidor.
  const [overrides, setOverrides] = useState<Record<string, TicketRow>>({});
  const [prevInitial, setPrevInitial] = useState(initialTickets);
  if (prevInitial !== initialTickets) {
    setPrevInitial(initialTickets);
    setOverrides({});
  }
  const tickets = (initialTickets ?? []).map((t) => overrides[t.id] ?? t);

  const [detailOverride, setDetailOverride] = useState<{
    id: string | null;
  } | null>(null);
  const paramTicketId = searchParams.get("ticket");
  const detailTicketId =
    detailOverride !== null
      ? detailOverride.id
      : paramTicketId && uuidRe.test(paramTicketId)
        ? paramTicketId
        : null;
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const clientParam = searchParams.get("client");
  const filterClientId =
    clientParam && uuidRe.test(clientParam) ? clientParam : null;

  const assigneeParam = searchParams.get("assignee");
  const filterAssignee =
    assigneeParam === "none"
      ? TICKET_FILTER_ASSIGNEE_NONE
      : assigneeParam && uuidRe.test(assigneeParam)
        ? assigneeParam
        : null;

  const statusParam = searchParams.get("status");
  const filterStatus = (
    ["open", "in_progress", "waiting", "resolved", "closed"] as const
  ).includes(statusParam as never)
    ? statusParam
    : null;

  const filterSearchRaw = searchParams.get("q") ?? "";

  // Filtro/busca novos voltam para a primeira página.
  const filterKey = `${filterClientId ?? ""}|${filterAssignee ?? ""}|${filterStatus ?? ""}|${filterSearchRaw}`;
  const [prevFilterKey, setPrevFilterKey] = useState(filterKey);
  if (prevFilterKey !== filterKey) {
    setPrevFilterKey(filterKey);
    setPage(1);
  }

  function mergeVisibleTicketUpdates(partial: TicketRow[]) {
    setOverrides((prev) => {
      const next = { ...prev };
      for (const t of partial) next[t.id] = t;
      return next;
    });
  }

  const filteredTickets = tickets.filter((t) => {
      if (filterClientId && t.clientId !== filterClientId) return false;
      if (filterAssignee === TICKET_FILTER_ASSIGNEE_NONE) {
        if (t.assigneeAnalystId) return false;
      } else if (filterAssignee && t.assigneeAnalystId !== filterAssignee) {
        return false;
      }
      if (filterStatus && t.status !== filterStatus) return false;
      if (filterSearchRaw.trim()) {
        const idCompact = t.id.replace(/-/g, "");
        if (
          !matchesSearch(
            filterSearchRaw,
            t.title,
            t.description,
            t.clientName,
            t.assigneeName,
            ticketProtocol(t),
            idCompact.slice(0, 8),
            idCompact,
            t.id,
          )
        )
          return false;
      }
      return true;
    });

  const effectivePage = Math.min(
    page,
    Math.max(1, Math.ceil(filteredTickets.length / pageSize)),
  );

  const hasActiveFilters = Boolean(
    filterClientId ||
      filterAssignee ||
      filterStatus ||
      filterSearchRaw.trim(),
  );

  function navigateWithTicketQuery(next: URLSearchParams) {
    const s = next.toString();
    router.replace(s ? `/tickets?${s}` : "/tickets", { scroll: false });
  }

  function setFilterClient(clientId: string | null) {
    const q = new URLSearchParams(searchParams.toString());
    if (clientId) q.set("client", clientId);
    else q.delete("client");
    navigateWithTicketQuery(q);
  }

  function setFilterAssignee(value: string | null) {
    const q = new URLSearchParams(searchParams.toString());
    if (value === TICKET_FILTER_ASSIGNEE_NONE) q.set("assignee", "none");
    else if (value) q.set("assignee", value);
    else q.delete("assignee");
    navigateWithTicketQuery(q);
  }

  function setFilterStatus(status: string | null) {
    const q = new URLSearchParams(searchParams.toString());
    if (status) q.set("status", status);
    else q.delete("status");
    navigateWithTicketQuery(q);
  }

  function clearAllFilters() {
    const q = new URLSearchParams(searchParams.toString());
    q.delete("client");
    q.delete("assignee");
    q.delete("status");
    q.delete("q");
    navigateWithTicketQuery(q);
  }

  function setFilterSearch(value: string) {
    const q = new URLSearchParams(searchParams.toString());
    // Sem trim ao gravar: o espaço entre palavras faz parte da busca.
    if (value.trim()) q.set("q", value);
    else q.delete("q");
    navigateWithTicketQuery(q);
  }

  function persistView(mode: TicketsViewMode) {
    setView(mode);
    try {
      localStorage.setItem(VIEW_STORAGE_KEY, mode);
    } catch {
      /* ignore */
    }
  }

  function closeDetail() {
    setDetailOverride({ id: null });
    const q = new URLSearchParams(searchParams.toString());
    q.delete("ticket");
    navigateWithTicketQuery(q);
  }

  function openDetail(id: string) {
    setDetailOverride({ id });
    const q = new URLSearchParams(searchParams.toString());
    q.set("ticket", id);
    navigateWithTicketQuery(q);
  }

  if (!initialTickets) {
    return (
      <div className="flex-1 p-4 sm:p-6">
        <ErrorState
          title="Não foi possível carregar os chamados."
          action={
            <button
              type="button"
              onClick={() => router.refresh()}
              className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
            >
              <RefreshCw className="h-4 w-4" aria-hidden />
              Tentar de novo
            </button>
          }
        />
      </div>
    );
  }

  if (tickets.length === 0) {
    return (
      <div className="flex-1 p-4 sm:p-6">
        <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
          <ViewToggle value={view} onChange={persistView} />
        </div>
        <EmptyState
          title="Nenhum chamado ainda"
          description="Quando um cliente pedir ajuda pelo portal, o chamado aparece aqui. Você também pode abrir o primeiro agora."
          action={
            <button
              type="button"
              onClick={openNewTicket}
              className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
            >
              <Plus className="h-4 w-4" aria-hidden />
              Abrir o primeiro chamado
            </button>
          }
        />
      </div>
    );
  }

  const countLabel =
    filteredTickets.length === tickets.length
      ? `${tickets.length} ${tickets.length === 1 ? "chamado" : "chamados"}`
      : `${filteredTickets.length} de ${tickets.length} chamados`;

  return (
    <div className="flex-1 p-4 sm:p-6">
      <TicketsFiltersStrip
        clients={initialClients}
        analysts={initialAnalysts}
        filterClientId={filterClientId}
        filterAssignee={filterAssignee}
        filterStatus={filterStatus}
        searchQuery={filterSearchRaw}
        onClientChange={setFilterClient}
        onAssigneeChange={setFilterAssignee}
        onStatusChange={setFilterStatus}
        onSearchChange={setFilterSearch}
        onClearAll={clearAllFilters}
        hasActiveFilters={hasActiveFilters}
      />

      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <ViewToggle value={view} onChange={persistView} />
        <p className="text-xs text-muted">
          {countLabel}
        </p>
      </div>

      {filteredTickets.length === 0 ? (
        <EmptyState
          title="Nenhum chamado com esses filtros"
          description="Ajuste a busca ou limpe os filtros para ver a fila completa."
          action={
            hasActiveFilters ? (
              <button
                type="button"
                onClick={clearAllFilters}
                className="inline-flex min-h-10 items-center gap-2 rounded-lg border border-border bg-surface px-4 py-2 text-sm font-semibold text-foreground hover:bg-background"
              >
                <SearchX className="h-4 w-4" aria-hidden />
                Limpar filtros
              </button>
            ) : undefined
          }
        />
      ) : null}

      {filteredTickets.length > 0 && view === "list" ? (
        <>
          <TicketsList
            tickets={paginate(filteredTickets, effectivePage, pageSize)}
            onTicketOpen={(t) => openDetail(t.id)}
          />
          <Pagination
            page={effectivePage}
            pageSize={pageSize}
            total={filteredTickets.length}
            onPageChange={setPage}
            itemLabel="chamados"
          />
        </>
      ) : null}
      {filteredTickets.length > 0 && view === "kanban" ? (
        <TicketsKanban
          tickets={filteredTickets}
          onTicketsChange={mergeVisibleTicketUpdates}
          onTicketOpen={(t) => openDetail(t.id)}
        />
      ) : null}
      {filteredTickets.length > 0 && view === "grid" ? (
        <>
          <TicketsGrid
            tickets={paginate(filteredTickets, effectivePage, pageSize)}
            onTicketOpen={(t) => openDetail(t.id)}
          />
          <Pagination
            page={effectivePage}
            pageSize={pageSize}
            total={filteredTickets.length}
            onPageChange={setPage}
            itemLabel="chamados"
          />
        </>
      ) : null}

      <TicketDetailModal ticketId={detailTicketId} onClose={closeDetail} />
    </div>
  );
}

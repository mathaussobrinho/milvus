"use client";

import { ChevronDown, ChevronUp, Search } from "lucide-react";

import { useEffect, useMemo, useRef, useState } from "react";
import { statusLabel } from "@/components/tickets/ticketLabels";
import { matchesSearch } from "@/lib/text-search";

export const TICKET_FILTER_ASSIGNEE_NONE = "__none__";

type ClientOpt = { id: string; name: string };
type AnalystOpt = { id: string; name: string };

type Props = {
  clients: ClientOpt[];
  analysts: AnalystOpt[];
  filterClientId: string | null;
  filterAssignee: string | null;
  filterStatus: string | null;
  searchQuery: string;
  onClientChange: (clientId: string | null) => void;
  onAssigneeChange: (value: string | null) => void;
  onStatusChange: (status: string | null) => void;
  onSearchChange: (q: string) => void;
  onClearAll: () => void;
  hasActiveFilters: boolean;
};

const STATUS_KEYS = Object.keys(statusLabel) as (keyof typeof statusLabel)[];


type DropdownId = "client" | "analyst" | "status" | null;

export function TicketsFiltersStrip({
  clients,
  analysts,
  filterClientId,
  filterAssignee,
  filterStatus,
  searchQuery,
  onClientChange,
  onAssigneeChange,
  onStatusChange,
  onSearchChange,
  onClearAll,
  hasActiveFilters,
}: Props) {
  const barRef = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState<DropdownId>(null);
  const [clientSearch, setClientSearch] = useState("");
  const [analystSearch, setAnalystSearch] = useState("");
  // Busca com estado local: digitar "vpn cliente" não pode perder o
  // espaço (antes o input era controlado pela URL com trim a cada tecla).
  const [localSearch, setLocalSearch] = useState(searchQuery);
  const [prevSearchQuery, setPrevSearchQuery] = useState(searchQuery);
  if (prevSearchQuery !== searchQuery) {
    setPrevSearchQuery(searchQuery);
    // Só sincroniza de fora (limpar filtros/link) se não for o eco da digitação.
    if (searchQuery.trim() !== localSearch.trim()) setLocalSearch(searchQuery);
  }
  useEffect(() => {
    const t = window.setTimeout(() => {
      if (localSearch.trim() !== searchQuery.trim()) onSearchChange(localSearch);
    }, 300);
    return () => window.clearTimeout(t);
    // onSearchChange muda a cada render do pai; o debounce é do texto local.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [localSearch]);

  useEffect(() => {
    function onDocDown(e: MouseEvent) {
      if (!barRef.current?.contains(e.target as Node)) setOpen(null);
    }
    function onKey(e: KeyboardEvent) {
      if (e.key === "Escape") setOpen(null);
    }
    document.addEventListener("mousedown", onDocDown);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("mousedown", onDocDown);
      document.removeEventListener("keydown", onKey);
    };
  }, []);


  const sortedClients = useMemo(
    () => [...clients].sort((a, b) => a.name.localeCompare(b.name, "pt-BR")),
    [clients],
  );
  const sortedAnalysts = useMemo(
    () => [...analysts].sort((a, b) => a.name.localeCompare(b.name, "pt-BR")),
    [analysts],
  );

  const filteredClients = useMemo(
    () => sortedClients.filter((c) => matchesSearch(clientSearch, c.name)),
    [sortedClients, clientSearch],
  );

  const filteredAnalysts = useMemo(
    () => sortedAnalysts.filter((a) => matchesSearch(analystSearch, a.name)),
    [sortedAnalysts, analystSearch],
  );

  const clientLabel = useMemo(() => {
    if (!filterClientId) return "Clientes";
    const c = clients.find((x) => x.id === filterClientId);
    if (!c) return "Clientes";
    const short =
      c.name.length > 18 ? `${c.name.slice(0, 16)}…` : c.name;
    return short;
  }, [clients, filterClientId]);

  const analystLabel = useMemo(() => {
    if (!filterAssignee) return "Analista";
    if (filterAssignee === TICKET_FILTER_ASSIGNEE_NONE) return "Sem responsável";
    const a = analysts.find((x) => x.id === filterAssignee);
    if (!a) return "Analista";
    const short =
      a.name.length > 16 ? `${a.name.slice(0, 14)}…` : a.name;
    return short;
  }, [analysts, filterAssignee]);

  const statusLabelShort = useMemo(() => {
    if (!filterStatus) return "Status";
    return statusLabel[filterStatus] ?? filterStatus;
  }, [filterStatus]);

  function toggle(next: Exclude<DropdownId, null>) {
    setClientSearch("");
    setAnalystSearch("");
    setOpen((o) => (o === next ? null : next));
  }

  function selectClient(id: string | null) {
    onClientChange(id);
    setOpen(null);
  }

  function selectAssignee(value: string | null) {
    onAssigneeChange(value);
    setOpen(null);
  }

  function selectStatus(s: string | null) {
    onStatusChange(s);
    setOpen(null);
  }

  const triggerClass =
    "flex min-h-10 shrink-0 items-center gap-1 rounded-md px-2.5 py-2 text-sm font-medium text-foreground transition-colors hover:bg-background";

  const itemClass = (active: boolean) =>
    `block min-h-10 w-full px-3 py-2 text-left text-sm ${
      active
        ? "bg-primary/10 font-medium text-primary"
        : "text-foreground/90 hover:bg-background"
    }`;

  return (
    <div ref={barRef} className="relative mb-4">
      <div className="flex flex-wrap items-center gap-2 rounded-xl border border-border bg-surface px-3 py-2 shadow-sm">
        <div className="flex min-h-10 w-38 max-w-[min(100%,11rem)] shrink-0 items-center gap-1.5 rounded-full border border-border bg-background px-2.5 py-0.5 sm:w-44">
          <Search className="h-4 w-4 shrink-0 text-muted" aria-hidden />
          <input
            type="search"
            value={localSearch}
            onChange={(e) => setLocalSearch(e.target.value)}
            placeholder="Buscar"
            aria-label="Buscar chamados (aceita várias palavras, com ou sem acento)"
            className="min-w-0 w-full bg-transparent text-xs text-foreground placeholder:text-muted outline-none"
            autoComplete="off"
          />
        </div>

        <div className="flex min-w-0 flex-wrap items-center gap-0.5 sm:gap-1">
          <div className="relative">
            <button
              type="button"
              className={triggerClass}
              aria-expanded={open === "client"}
              aria-haspopup="listbox"
              onClick={() => toggle("client")}
            >
              <span
                className={
                  filterClientId ? "text-foreground" : "text-muted"
                }
              >
                {clientLabel}
              </span>
              <span className="text-primary" aria-hidden>
                {open === "client" ? <ChevronUp className="h-4 w-4" aria-hidden /> : <ChevronDown className="h-4 w-4" aria-hidden />}
              </span>
            </button>
            {open === "client" ? (
              <div
                className="absolute left-0 z-50 mt-1 max-h-72 w-[min(240px,calc(100vw-2rem))] overflow-hidden rounded-lg border border-border bg-surface py-1 shadow-lg"
                role="listbox"
              >
                <div className="border-b border-border bg-background/60 p-2">
                  <input
                    type="search"
                    value={clientSearch}
                    onChange={(e) => setClientSearch(e.target.value)}
                    placeholder="Pesquisar"
                      aria-label="Pesquisar na lista"
                    className="w-full rounded-md border border-border bg-background px-2 py-1.5 text-sm text-foreground placeholder:text-muted outline-none focus:border-primary focus:ring-1 focus:ring-primary"
                    autoFocus
                  />
                </div>
                <div className="max-h-52 overflow-y-auto py-1">
                  <button
                    type="button"
                    role="option"
                    aria-selected={!filterClientId}
                    className={itemClass(!filterClientId)}
                    onClick={() => selectClient(null)}
                  >
                    Todos os clientes
                  </button>
                  {filteredClients.map((c) => (
                    <button
                      key={c.id}
                      type="button"
                      role="option"
                      aria-selected={filterClientId === c.id}
                      className={itemClass(filterClientId === c.id)}
                      onClick={() => selectClient(c.id)}
                    >
                      {c.name}
                    </button>
                  ))}
                  {filteredClients.length === 0 ? (
                    <p className="px-3 py-2 text-xs text-muted">
                      Nenhum resultado
                    </p>
                  ) : null}
                </div>
              </div>
            ) : null}
          </div>

          <div className="relative">
            <button
              type="button"
              className={triggerClass}
              aria-expanded={open === "analyst"}
              aria-haspopup="listbox"
              onClick={() => toggle("analyst")}
            >
              <span
                className={
                  filterAssignee ? "text-foreground" : "text-muted"
                }
              >
                {analystLabel}
              </span>
              <span className="text-primary" aria-hidden>
                {open === "analyst" ? <ChevronUp className="h-4 w-4" aria-hidden /> : <ChevronDown className="h-4 w-4" aria-hidden />}
              </span>
            </button>
            {open === "analyst" ? (
              <div
                className="absolute left-0 z-50 mt-1 max-h-80 w-[min(260px,calc(100vw-2rem))] overflow-hidden rounded-lg border border-border bg-surface py-1 shadow-lg"
                role="listbox"
              >
                <div className="border-b border-border bg-background/60 p-2">
                  <input
                    type="search"
                    value={analystSearch}
                    onChange={(e) => setAnalystSearch(e.target.value)}
                    placeholder="Pesquisar"
                      aria-label="Pesquisar na lista"
                    className="w-full rounded-md border border-border bg-background px-2 py-1.5 text-sm text-foreground placeholder:text-muted outline-none focus:border-primary focus:ring-1 focus:ring-primary"
                    autoFocus
                  />
                </div>
                <div className="max-h-52 overflow-y-auto py-1">
                  <button
                    type="button"
                    role="option"
                    aria-selected={!filterAssignee}
                    className={itemClass(!filterAssignee)}
                    onClick={() => selectAssignee(null)}
                  >
                    Todos os analistas
                  </button>
                  <button
                    type="button"
                    role="option"
                    aria-selected={
                      filterAssignee === TICKET_FILTER_ASSIGNEE_NONE
                    }
                    className={itemClass(
                      filterAssignee === TICKET_FILTER_ASSIGNEE_NONE,
                    )}
                    onClick={() =>
                      selectAssignee(TICKET_FILTER_ASSIGNEE_NONE)
                    }
                  >
                    Sem responsável
                  </button>
                  {filteredAnalysts.map((a) => (
                    <button
                      key={a.id}
                      type="button"
                      role="option"
                      aria-selected={filterAssignee === a.id}
                      className={itemClass(filterAssignee === a.id)}
                      onClick={() => selectAssignee(a.id)}
                    >
                      {a.name}
                    </button>
                  ))}
                  {filteredAnalysts.length === 0 ? (
                    <p className="px-3 py-2 text-xs text-muted">
                      Nenhum resultado
                    </p>
                  ) : null}
                </div>
              </div>
            ) : null}
          </div>

          <div className="relative">
            <button
              type="button"
              className={triggerClass}
              aria-expanded={open === "status"}
              aria-haspopup="listbox"
              onClick={() => toggle("status")}
            >
              <span
                className={filterStatus ? "text-foreground" : "text-muted"}
              >
                {statusLabelShort}
              </span>
              <span className="text-primary" aria-hidden>
                {open === "status" ? <ChevronUp className="h-4 w-4" aria-hidden /> : <ChevronDown className="h-4 w-4" aria-hidden />}
              </span>
            </button>
            {open === "status" ? (
              <div
                className="absolute right-0 z-50 mt-1 min-w-[200px] overflow-hidden rounded-lg border border-border bg-surface py-1 shadow-lg sm:left-0 sm:right-auto"
                role="listbox"
              >
                <div className="max-h-64 overflow-y-auto py-1">
                  <button
                    type="button"
                    role="option"
                    aria-selected={!filterStatus}
                    className={itemClass(!filterStatus)}
                    onClick={() => selectStatus(null)}
                  >
                    Todos os status
                  </button>
                  {STATUS_KEYS.map((key) => (
                    <button
                      key={key}
                      type="button"
                      role="option"
                      aria-selected={filterStatus === key}
                      className={itemClass(filterStatus === key)}
                      onClick={() => selectStatus(key)}
                    >
                      {statusLabel[key]}
                    </button>
                  ))}
                </div>
              </div>
            ) : null}
          </div>
        </div>

        {hasActiveFilters ? (
          <button
            type="button"
            onClick={onClearAll}
            className="ml-auto shrink-0 rounded-md px-2 py-2 text-xs font-medium text-primary hover:bg-primary/10"
          >
            Limpar
          </button>
        ) : null}
      </div>
    </div>
  );
}

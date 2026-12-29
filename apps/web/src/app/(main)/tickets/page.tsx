import { Suspense } from "react";
import { fetchJson } from "@/lib/api";
import { TicketsWorkspace } from "@/components/tickets/TicketsWorkspace";
import type { TicketRow } from "@/components/tickets/ticketLabels";

function normalizeTicketRow(r: TicketRow): TicketRow {
  return {
    ...r,
    assigneeAnalystId: r.assigneeAnalystId ?? null,
    assigneeName: r.assigneeName ?? null,
    firstResponseAt: r.firstResponseAt ?? null,
    resolvedAt: r.resolvedAt ?? null,
    slaFirstResponseDueAt: r.slaFirstResponseDueAt ?? null,
    slaResolutionDueAt: r.slaResolutionDueAt ?? null,
    slaBreached: r.slaBreached ?? false,
    slaAtRisk: r.slaAtRisk ?? false,
  };
}

export default async function TicketsPage() {
  const [rows, clientsRaw, analystsRaw] = await Promise.all([
    fetchJson<TicketRow[]>("/api/v1/tickets"),
    fetchJson<{ id: string; name: string }[]>("/api/v1/clients"),
    fetchJson<{ id: string; name: string }[]>("/api/v1/analysts"),
  ]);

  const initialTickets = rows?.map(normalizeTicketRow) ?? null;
  const initialClients = (clientsRaw ?? []).map((c) => ({
    id: c.id,
    name: c.name,
  }));
  const initialAnalysts = (analystsRaw ?? []).map((a) => ({
    id: a.id,
    name: a.name,
  }));

  return (
    <Suspense
      fallback={
        <div className="flex-1 p-4 sm:p-6 text-sm text-muted">Carregando chamados…</div>
      }
    >
      <TicketsWorkspace
        initialTickets={initialTickets}
        initialClients={initialClients}
        initialAnalysts={initialAnalysts}
      />
    </Suspense>
  );
}

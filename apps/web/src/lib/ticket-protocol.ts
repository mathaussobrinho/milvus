/**
 * Protocolo humano do chamado (ex.: #1042).
 *
 * A API envia `protocol` (`#1042`). Os outros campos cobrem respostas
 * antigas. Sem número, quem chama decide o fallback (referência curta do
 * GUID, nunca rotulada como protocolo).
 * Contrato esperado: docs/frontend-contratos-api.md.
 */
export type WithProtocol = {
  protocol?: string | number | null;
  ticketNumber?: string | number | null;
  number?: string | number | null;
  humanId?: string | number | null;
  displayId?: string | number | null;
};

export function ticketProtocol(ticket: WithProtocol | null | undefined): string | null {
  if (!ticket) return null;
  const raw =
    ticket.protocol ?? ticket.ticketNumber ?? ticket.number ?? ticket.humanId ?? ticket.displayId;
  if (raw === null || raw === undefined) return null;
  const value = String(raw).trim();
  if (!value) return null;
  return value.startsWith("#") ? value : `#${value}`;
}

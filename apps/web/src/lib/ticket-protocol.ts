/**
 * Protocolo humano do chamado (ex.: #1042).
 *
 * O backend ainda não expõe um número sequencial — hoje o chamado só tem
 * o GUID. A UI já lê os campos prováveis da resposta
 * (`protocol`, `ticketNumber`, `number`, `humanId`, `displayId`) para
 * mostrar o protocolo assim que o backend passar a enviá-lo, sem nova
 * alteração de front. Enquanto não vier, quem chama decide o fallback
 * (referência curta do GUID, nunca rotulada como protocolo).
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

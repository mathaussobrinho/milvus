import { Timer } from "lucide-react";
import { slaInfo, type SlaFields } from "./ticketLabels";

const toneClass = {
  danger: "border-danger/40 bg-danger/12 text-danger",
  warning: "border-warning/40 bg-warning/12 text-warning",
  success: "border-success/40 bg-success/12 text-success",
  muted: "border-border bg-background text-muted",
} as const;

/** Selo de SLA a partir dos prazos reais do DTO (1ª resposta/resolução). */
export function SlaBadge({ ticket }: { ticket: SlaFields }) {
  const info = slaInfo(ticket);
  if (!info) return null;
  return (
    <span
      className={`inline-flex items-center gap-1 rounded border px-1.5 py-0.5 text-xs font-semibold ${toneClass[info.tone]}`}
    >
      <Timer className="h-3.5 w-3.5" aria-hidden />
      {info.label}
    </span>
  );
}

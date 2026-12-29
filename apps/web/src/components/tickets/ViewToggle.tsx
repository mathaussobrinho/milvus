"use client";

import { Columns3, LayoutGrid, List, type LucideIcon } from "lucide-react";
import type { TicketsViewMode } from "./ticketLabels";

type Props = {
  value: TicketsViewMode;
  onChange: (mode: TicketsViewMode) => void;
};

const modes: { id: TicketsViewMode; label: string; icon: LucideIcon }[] = [
  { id: "list", label: "Lista", icon: List },
  { id: "kanban", label: "Kanban", icon: Columns3 },
  { id: "grid", label: "Grade", icon: LayoutGrid },
];

export function ViewToggle({ value, onChange }: Props) {
  return (
    <div
      className="inline-flex rounded-lg border border-border bg-surface p-0.5 shadow-sm"
      role="group"
      aria-label="Modo de visualização"
    >
      {modes.map((m) => {
        const Icon = m.icon;
        return (
          <button
            key={m.id}
            type="button"
            onClick={() => onChange(m.id)}
            title={m.label}
            aria-pressed={value === m.id}
            className={`flex min-h-10 min-w-10 items-center justify-center gap-1.5 rounded-md px-2.5 py-1.5 text-sm font-medium transition-colors ${
              value === m.id
                ? "bg-primary text-on-primary"
                : "text-foreground/70 hover:bg-background hover:text-foreground"
            }`}
          >
            <Icon className="h-4.5 w-4.5" aria-hidden />
            <span className="hidden sm:inline">{m.label}</span>
          </button>
        );
      })}
    </div>
  );
}

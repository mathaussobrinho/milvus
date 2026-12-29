"use client";

import { Check, Copy, Eye, EyeOff } from "lucide-react";
import { useState } from "react";
import { showToast } from "@/lib/toast";

/** Segredo mascarado por padrão; revelar e copiar são ações explícitas. */
export function MaskedSecret({
  value,
  label,
  initiallyRevealed = false,
}: {
  value: string;
  label: string;
  initiallyRevealed?: boolean;
}) {
  const [revealed, setRevealed] = useState(initiallyRevealed);
  const [copied, setCopied] = useState(false);
  const masked = value
    ? `••••••••${value.slice(-4)}`
    : "—";

  async function copy() {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 2000);
    } catch {
      showToast({ title: "Não foi possível copiar.", variant: "error" });
    }
  }

  const btn =
    "inline-flex min-h-10 min-w-10 items-center justify-center rounded-lg border border-border bg-background px-2 text-muted hover:text-foreground";
  return (
    <span className="inline-flex flex-wrap items-center gap-2">
      <code className="break-all font-mono text-xs text-foreground">
        {revealed ? value : masked}
      </code>
      <button
        type="button"
        className={btn}
        onClick={() => setRevealed((r) => !r)}
        aria-label={revealed ? `Ocultar ${label}` : `Revelar ${label}`}
        aria-pressed={revealed}
      >
        {revealed ? (
          <EyeOff className="h-4 w-4" aria-hidden />
        ) : (
          <Eye className="h-4 w-4" aria-hidden />
        )}
      </button>
      <button
        type="button"
        className={btn}
        onClick={copy}
        aria-label={`Copiar ${label}`}
      >
        {copied ? (
          <Check className="h-4 w-4 text-success" aria-hidden />
        ) : (
          <Copy className="h-4 w-4" aria-hidden />
        )}
      </button>
    </span>
  );
}

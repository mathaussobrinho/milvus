"use client";

import { getToastEventName, type ToastPayload } from "@/lib/toast";
import { useEffect, useMemo, useState } from "react";
import { CircleCheck, CircleX, Info, X } from "lucide-react";

type ToastItem = ToastPayload & { id: string };

function variantClasses(variant: ToastPayload["variant"]) {
  if (variant === "success") return "border-success/40 bg-surface";
  if (variant === "error") return "border-danger/40 bg-surface";
  return "border-border bg-surface";
}

function VariantIcon({ variant }: { variant: ToastPayload["variant"] }) {
  if (variant === "success")
    return <CircleCheck className="h-5 w-5 shrink-0 text-success" aria-hidden />;
  if (variant === "error")
    return <CircleX className="h-5 w-5 shrink-0 text-danger" aria-hidden />;
  return <Info className="h-5 w-5 shrink-0 text-info" aria-hidden />;
}

export function ToastViewport() {
  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const eventName = useMemo(() => getToastEventName(), []);

  useEffect(() => {
    const handler = (event: Event) => {
      const customEvent = event as CustomEvent<ToastPayload>;
      const payload = customEvent.detail;
      if (!payload?.title) return;

      const id = `${Date.now()}-${Math.random().toString(16).slice(2)}`;
      const item: ToastItem = {
        id,
        durationMs: payload.variant === "error" ? 7000 : 3600,
        variant: "info",
        ...payload,
      };

      setToasts((prev) => [...prev.slice(-3), item]);
      window.setTimeout(() => {
        setToasts((prev) => prev.filter((x) => x.id !== id));
      }, item.durationMs);
    };

    window.addEventListener(eventName, handler as EventListener);
    return () => window.removeEventListener(eventName, handler as EventListener);
  }, [eventName]);

  if (toasts.length === 0) return null;

  return (
    <div className="pointer-events-none fixed right-4 top-4 z-200 flex w-[min(92vw,24rem)] flex-col gap-2">
      {toasts.map((t) => (
        <div
          key={t.id}
          role={t.variant === "error" ? "alert" : "status"}
          className={`vh-toast pointer-events-auto flex items-start gap-2.5 rounded-2xl border px-3 py-2 ${variantClasses(t.variant)}`}
        >
          <VariantIcon variant={t.variant} />
          <div className="min-w-0 flex-1">
            <p className="text-sm font-semibold text-foreground">{t.title}</p>
            {t.description ? (
              <p className="mt-0.5 text-xs text-muted">{t.description}</p>
            ) : null}
          </div>
          <button
            type="button"
            aria-label="Fechar aviso"
            onClick={() =>
              setToasts((prev) => prev.filter((x) => x.id !== t.id))
            }
            className="flex min-h-10 min-w-10 shrink-0 items-center justify-center rounded-lg text-muted hover:bg-background hover:text-foreground"
          >
            <X className="h-4 w-4" aria-hidden />
          </button>
        </div>
      ))}
    </div>
  );
}

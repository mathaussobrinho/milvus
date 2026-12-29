"use client";

import { AppHeader } from "@/components/shell/AppHeader";
import { NewTicketModal } from "@/components/tickets/NewTicketModal";
import { TicketsUiContext } from "@/components/tickets/TicketsUiContext";
import { useCallback, useMemo, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";

export function TicketsModuleShell({ children }: { children: React.ReactNode }) {
  const router = useRouter();
  const searchParams = useSearchParams();
  const [newOpenOverride, setNewOpenOverride] = useState<boolean | null>(null);
  const newOpen = newOpenOverride ?? searchParams.get("novo") === "1";

  const openNewTicket = useCallback(() => {
    setNewOpenOverride(true);
    const q = new URLSearchParams(searchParams.toString());
    q.set("novo", "1");
    router.replace(`/tickets?${q.toString()}`, { scroll: false });
  }, [router, searchParams]);

  const closeNewTicket = useCallback(() => {
    setNewOpenOverride(false);
    const q = new URLSearchParams(searchParams.toString());
    q.delete("novo");
    const s = q.toString();
    router.replace(s ? `/tickets?${s}` : "/tickets", { scroll: false });
  }, [router, searchParams]);

  const value = useMemo(() => ({ openNewTicket }), [openNewTicket]);

  return (
    <TicketsUiContext.Provider value={value}>
      <AppHeader
        title="Chamados"
        subtitle="Chamados registrados no VisoHelp."
        action={
          <button
            type="button"
            onClick={openNewTicket}
            className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary shadow-sm hover:bg-primary-hover"
          >
            Novo chamado
          </button>
        }
      />
      {children}
      <NewTicketModal open={newOpen} onClose={closeNewTicket} />
    </TicketsUiContext.Provider>
  );
}

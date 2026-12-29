import { Suspense } from "react";
import { VisoHelpLogo } from "@/components/brand/Logo";
import { ThemeToggle } from "@/components/theme/ThemeToggle";
import { AbrirChamadoClient } from "./AbrirChamadoClient";

export default function AbrirChamadoPage() {
  return (
    <div className="min-h-screen bg-background text-foreground">
      <header className="flex items-center justify-between gap-3 border-b border-border bg-surface px-4 py-3">
        <VisoHelpLogo subtitle="Portal do cliente" />
        <ThemeToggle />
      </header>
      <Suspense
        fallback={
          <p className="p-8 text-center text-sm text-muted">Carregando…</p>
        }
      >
        <AbrirChamadoClient />
      </Suspense>
    </div>
  );
}

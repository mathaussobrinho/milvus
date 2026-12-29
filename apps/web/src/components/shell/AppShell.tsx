"use client";

import { useEffect, useState } from "react";
import { Menu } from "lucide-react";
import { VisoHelpLogo } from "@/components/brand/Logo";
import { AppSidebar } from "@/components/shell/AppSidebar";
import { ThemeToggle } from "@/components/theme/ThemeToggle";

/** Shell responsivo: sidebar fixa no desktop, gaveta com hambúrguer no celular. */
export function AppShell({ children }: { children: React.ReactNode }) {
  const [mobileOpen, setMobileOpen] = useState(false);

  useEffect(() => {
    if (!mobileOpen) return;
    function onKeyDown(e: KeyboardEvent) {
      if (e.key === "Escape") setMobileOpen(false);
    }
    document.addEventListener("keydown", onKeyDown);
    document.body.style.overflow = "hidden";
    return () => {
      document.removeEventListener("keydown", onKeyDown);
      document.body.style.overflow = "";
    };
  }, [mobileOpen]);

  return (
    <div className="flex min-h-screen bg-background">
      {mobileOpen ? (
        <button
          type="button"
          aria-label="Fechar menu"
          onClick={() => setMobileOpen(false)}
          className="fixed inset-0 z-30 bg-foreground/40 lg:hidden"
        />
      ) : null}
      <AppSidebar
        mobileOpen={mobileOpen}
        onCloseMobile={() => setMobileOpen(false)}
      />
      <div className="flex min-h-screen min-w-0 flex-1 flex-col">
        <div className="flex items-center gap-3 border-b border-border bg-surface px-4 py-2 lg:hidden">
          <button
            type="button"
            onClick={() => setMobileOpen(true)}
            aria-label="Abrir menu"
            aria-expanded={mobileOpen}
            className="flex min-h-10 min-w-10 items-center justify-center rounded-lg border border-border text-foreground hover:bg-background"
          >
            <Menu className="h-5 w-5" aria-hidden />
          </button>
          <VisoHelpLogo subtitle={null} />
          <span className="ml-auto">
            <ThemeToggle />
          </span>
        </div>
        {children}
      </div>
    </div>
  );
}

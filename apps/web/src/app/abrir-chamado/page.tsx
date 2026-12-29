import { Suspense } from "react";
import { VisoHelpLogo } from "@/components/brand/Logo";
import { ProductScene } from "@/components/brand/ProductScene";
import { ThemeToggle } from "@/components/theme/ThemeToggle";
import { AbrirChamadoClient } from "./AbrirChamadoClient";

export default function AbrirChamadoPage() {
  return (
    <div className="min-h-screen bg-background text-foreground">
      <header className="sticky top-0 z-20 flex items-center justify-between gap-3 border-b border-border bg-surface/85 px-4 py-3 backdrop-blur sm:px-6">
        <VisoHelpLogo subtitle="Portal do cliente" />
        <ThemeToggle />
      </header>

      <section className="relative overflow-hidden bg-gradient-to-br from-[#0b1f1c] via-[#0f2e2a] to-[#134e4a] text-white">
        <div
          aria-hidden
          className="pointer-events-none absolute -right-20 -top-24 h-72 w-72 rounded-full bg-teal-400/20 blur-3xl"
        />
        <div className="relative mx-auto grid max-w-6xl items-center gap-8 px-4 py-10 sm:px-6 lg:grid-cols-2 lg:py-14">
          <div>
            <h1 className="vh-display text-3xl leading-tight sm:text-4xl">
              Precisa de ajuda?{" "}
              <span className="bg-gradient-to-r from-teal-300 to-teal-500 bg-clip-text text-transparent">
                Abra seu chamado em minutos.
              </span>
            </h1>
            <p className="mt-3 max-w-md text-sm text-teal-50/85 sm:text-base">
              Descreva o problema, acompanhe pelo código de acesso e receba
              as respostas da equipe de suporte — sem fila de e-mail, sem
              chamado perdido.
            </p>
          </div>
          <div className="hidden text-foreground md:block">
            <ProductScene compact />
          </div>
        </div>
      </section>

      <Suspense
        fallback={
          <div className="mx-auto max-w-3xl space-y-3 p-8" aria-busy="true" aria-label="Carregando">
            <div className="vh-skeleton h-10 rounded-xl" />
            <div className="vh-skeleton h-40 rounded-xl" />
            <div className="vh-skeleton h-10 w-1/2 rounded-xl" />
          </div>
        }
      >
        <AbrirChamadoClient />
      </Suspense>
    </div>
  );
}

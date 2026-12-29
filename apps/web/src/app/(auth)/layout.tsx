import { VisoHelpLogo } from "@/components/brand/Logo";
import { ProductScene } from "@/components/brand/ProductScene";
import { ThemeToggle } from "@/components/theme/ThemeToggle";

/**
 * Entrada em tela dividida: à esquerda a cena do produto funcionando
 * (identidade teal+grafite), à direita o formulário. No celular, só o
 * formulário com a marca — sem card perdido no vazio.
 */
export default function AuthLayout({
  children,
}: {
  children: React.ReactNode;
}) {
  return (
    <div className="relative grid min-h-screen bg-background text-foreground lg:grid-cols-[1.1fr_1fr]">
      <div className="absolute right-4 top-4 z-20">
        <ThemeToggle />
      </div>

      <section className="relative hidden overflow-hidden bg-gradient-to-br from-[#0b1f1c] via-[#0f2e2a] to-[#134e4a] px-10 py-12 text-white lg:flex lg:flex-col">
        <div
          aria-hidden
          className="pointer-events-none absolute -left-24 -top-24 h-80 w-80 rounded-full bg-teal-400/20 blur-3xl"
        />
        <div
          aria-hidden
          className="pointer-events-none absolute -bottom-32 -right-16 h-96 w-96 rounded-full bg-teal-300/10 blur-3xl"
        />
        <div className="relative">
          <VisoHelpLogo onDark />
        </div>
        <div className="relative my-auto max-w-xl">
          <h2 className="vh-display text-4xl leading-[1.08] xl:text-5xl">
            Sua equipe de TI no controle,{" "}
            <span className="bg-gradient-to-r from-teal-300 to-teal-500 bg-clip-text text-transparent">
              sem chamado perdido.
            </span>
          </h2>
          <p className="mt-4 max-w-md text-base text-teal-50/80">
            Fila organizada, SLA acompanhado em tempo real, inventário dos
            dispositivos e portal pro cliente abrir chamado sozinho.
          </p>
          <div className="mt-10 max-w-lg text-foreground">
            <ProductScene />
          </div>
        </div>
        <p className="relative text-xs text-teal-50/60">
          VisoHelp — service desk para empresas, feito pela SYSMATH.
        </p>
      </section>

      <section className="vh-page flex flex-col items-center justify-center px-4 py-14 sm:px-8">
        <div className="mb-8 lg:hidden">
          <VisoHelpLogo />
        </div>
        <div className="w-full max-w-md">{children}</div>
      </section>
    </div>
  );
}

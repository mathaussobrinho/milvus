"use client";

export default function ErrorPage({
  reset,
}: {
  error: Error & { digest?: string };
  reset: () => void;
}) {
  return (
    <main className="flex min-h-screen flex-col items-center justify-center gap-3 px-4 text-center">
      <h1 className="text-xl font-semibold text-foreground">
        Algo deu errado por aqui
      </h1>
      <p className="max-w-md text-sm text-muted">
        Tente de novo. Se continuar, fale com o suporte e conte o que você
        estava fazendo.
      </p>
      <button
        type="button"
        onClick={reset}
        className="mt-2 inline-flex min-h-11 items-center rounded-xl bg-primary px-5 py-2.5 text-sm font-bold text-on-primary hover:bg-primary-hover"
      >
        Tentar de novo
      </button>
    </main>
  );
}

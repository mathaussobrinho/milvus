import Link from "next/link";

export default function NotFound() {
  return (
    <main className="flex min-h-screen flex-col items-center justify-center gap-3 px-4 text-center">
      <p className="vh-display text-5xl text-primary">404</p>
      <h1 className="text-xl font-semibold text-foreground">
        Página não encontrada
      </h1>
      <p className="max-w-md text-sm text-muted">
        O endereço pode ter mudado ou o registro não existe mais.
      </p>
      <Link
        href="/dashboard"
        className="mt-2 inline-flex min-h-11 items-center rounded-xl bg-primary px-5 py-2.5 text-sm font-bold text-on-primary hover:bg-primary-hover"
      >
        Voltar ao painel
      </Link>
    </main>
  );
}

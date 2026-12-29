import Link from "next/link";
import { fetchJson } from "@/lib/api";
import { RefreshCw } from "lucide-react";
import { ErrorState } from "@/components/ui/States";
import { ClientesManager, type ClientRow } from "./ClientesManager";

export default async function ClientesPage() {
  const rows = await fetchJson<ClientRow[]>("/api/v1/clients");

  if (!rows) {
    return (
      <div className="p-4 sm:p-6">
        <ErrorState
          title="Não foi possível carregar os clientes."
          action={
            <Link
              href="/cadastros/clientes"
              className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
            >
              <RefreshCw className="h-4 w-4" aria-hidden />
              Tentar de novo
            </Link>
          }
        />
      </div>
    );
  }

  return <ClientesManager initial={rows} />;
}

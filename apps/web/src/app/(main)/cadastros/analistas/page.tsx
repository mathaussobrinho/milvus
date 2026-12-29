import Link from "next/link";
import { fetchJson } from "@/lib/api";
import { RefreshCw } from "lucide-react";
import { ErrorState } from "@/components/ui/States";
import { AnalystsManager, type AnalystRow } from "./AnalystsManager";

export default async function AnalistasPage() {
  const rows = await fetchJson<AnalystRow[]>("/api/v1/analysts");

  if (!rows) {
    return (
      <div className="p-4 sm:p-6">
        <ErrorState
          title="Não foi possível carregar os analistas."
          action={
            <Link
              href="/cadastros/analistas"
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

  return <AnalystsManager initial={rows} />;
}

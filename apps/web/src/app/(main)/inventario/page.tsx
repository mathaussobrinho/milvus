import Link from "next/link";
import { Suspense } from "react";
import { AppHeader } from "@/components/shell/AppHeader";
import { InventarioWorkspace } from "@/components/inventario/InventarioWorkspace";
import { RefreshCw } from "lucide-react";
import { ErrorState } from "@/components/ui/States";
import { fetchJson } from "@/lib/api";

export default async function InventarioPage() {
  const [rows, clientsRaw] = await Promise.all([
    fetchJson<
      {
        id: string;
        clientId: string | null;
        clientName: string;
        hostname: string;
        ipAddress: string;
        macAddress: string;
        username: string;
        operatingSystem: string;
        isOnline: boolean;
        openAlertCount: number;
        openTicketCount: number;
        lastSeenAt: string;
        totalRamMb: number | null;
        totalDiskGb: number | null;
        antivirusSummary: string | null;
        cpuSummary: string | null;
        gpuSummary: string | null;
        lastOsBootAt: string | null;
        cpuTempC: number | null;
        agentVersion: string | null;
        freeDiskGb: number | null;
        diskSummary: string | null;
        adoptionStatus: string;
        possibleDuplicateOfDeviceId: string | null;
      }[]
    >("/api/v1/devices"),
    fetchJson<{ id: string; name: string }[]>("/api/v1/clients"),
  ]);

  const initialClients = (clientsRaw ?? []).map((c) => ({
    id: c.id,
    name: c.name,
  }));

  return (
    <>
      <AppHeader
        title="Inventário"
        subtitle="Dispositivos reportados pelo agente Windows."
      />
      {!rows ? (
        <div className="flex-1 p-4 sm:p-6">
<ErrorState
          title="Não foi possível carregar os dispositivos."
          action={
            <Link
              href="/inventario"
              className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
            >
              <RefreshCw className="h-4 w-4" aria-hidden />
              Tentar de novo
            </Link>
          }
        />
        </div>
      ) : (
        <Suspense
          fallback={
            <div className="flex-1 p-4 sm:p-6 text-sm text-muted">Carregando inventário…</div>
          }
        >
          <InventarioWorkspace initialDevices={rows} initialClients={initialClients} />
        </Suspense>
      )}
    </>
  );
}

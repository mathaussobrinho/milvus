"use client";

import { useCallback, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { InventarioFiltersStrip } from "@/components/inventario/InventarioFiltersStrip";
import { DeviceDetailModal } from "@/components/inventario/DeviceDetailModal";
import Link from "next/link";
import { Download, SearchX } from "lucide-react";
import { EmptyState } from "@/components/ui/States";
import { Pagination, paginate } from "@/components/ui/Pagination";
import {
  formatAntivirusSummary,
  formatHardwareSummaryLine,
} from "@/components/inventario/hardwareSummary";

const uuidRe =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[1-5][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;

export type DeviceRow = {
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
};

type ClientOpt = { id: string; name: string };

type Props = {
  initialDevices: DeviceRow[];
  initialClients: ClientOpt[];
};

export function InventarioWorkspace({ initialDevices, initialClients }: Props) {
  const router = useRouter();
  const searchParams = useSearchParams();
  const devices = initialDevices;
  const [detailId, setDetailId] = useState<string | null>(null);
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const clientParam = searchParams.get("client");
  const filterClientId =
    clientParam && uuidRe.test(clientParam) ? clientParam : null;

  const onlineParam = searchParams.get("online");
  const filterOnline: "all" | "online" | "offline" =
    onlineParam === "online" || onlineParam === "offline"
      ? onlineParam
      : "all";

  const filterSearchRaw = searchParams.get("q") ?? "";
  const filterSearch = filterSearchRaw.trim().toLowerCase();

  const filtered = devices.filter((d) => {
      if (filterClientId && d.clientId !== filterClientId) return false;
      if (filterOnline === "online" && !d.isOnline) return false;
      if (filterOnline === "offline" && d.isOnline) return false;
      if (filterSearch) {
        const hay = [
          d.clientName,
          d.hostname,
          d.ipAddress,
          d.macAddress,
          d.username,
          d.operatingSystem,
          d.antivirusSummary ?? "",
          d.cpuSummary ?? "",
          d.gpuSummary ?? "",
          d.cpuTempC != null ? String(d.cpuTempC) : "",
        ]
          .join(" ")
          .toLowerCase();
        if (!hay.includes(filterSearch)) return false;
      }
      return true;
    });

  const effectivePage = Math.min(
    page,
    Math.max(1, Math.ceil(filtered.length / pageSize)),
  );

  const hasActiveFilters = Boolean(
    filterClientId || filterOnline !== "all" || filterSearchRaw.trim(),
  );

  const navigateWithQuery = useCallback(
    (next: URLSearchParams) => {
      const s = next.toString();
      router.replace(s ? `/inventario?${s}` : "/inventario", {
        scroll: false,
      });
    },
    [router],
  );

  const setFilterClient = useCallback(
    (clientId: string | null) => {
      const q = new URLSearchParams(searchParams.toString());
      if (clientId) q.set("client", clientId);
      else q.delete("client");
      navigateWithQuery(q);
    },
    [searchParams, navigateWithQuery],
  );

  const setFilterOnline = useCallback(
    (value: "all" | "online" | "offline") => {
      const q = new URLSearchParams(searchParams.toString());
      if (value === "all") q.delete("online");
      else q.set("online", value);
      navigateWithQuery(q);
    },
    [searchParams, navigateWithQuery],
  );

  const setSearch = useCallback(
    (q: string) => {
      const p = new URLSearchParams(searchParams.toString());
      if (q.trim()) p.set("q", q);
      else p.delete("q");
      navigateWithQuery(p);
    },
    [searchParams, navigateWithQuery],
  );

  const clearAll = useCallback(() => {
    navigateWithQuery(new URLSearchParams());
  }, [navigateWithQuery]);

  function refreshList() {
    router.refresh();
  }

  return (
    <div className="flex-1 p-4 sm:p-6">
      <InventarioFiltersStrip
        clients={initialClients}
        filterClientId={filterClientId}
        filterOnline={filterOnline}
        searchQuery={filterSearchRaw}
        onClientChange={setFilterClient}
        onOnlineChange={setFilterOnline}
        onSearchChange={setSearch}
        onClearAll={clearAll}
        hasActiveFilters={hasActiveFilters}
      />

      {devices.length === 0 ? (
        <EmptyState
          title="Nenhum dispositivo no inventário"
          description="Instale o agente Windows nas máquinas dos clientes e elas aparecem aqui automaticamente."
          action={
            <Link
              href="/configuracoes/agente"
              className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
            >
              <Download className="h-4 w-4" aria-hidden />
              Baixar o agente
            </Link>
          }
        />
      ) : filtered.length === 0 ? (
        <EmptyState
          title="Nenhum dispositivo com esses filtros"
          description="Ajuste a busca ou limpe os filtros para ver o inventário completo."
          action={
            hasActiveFilters ? (
              <button
                type="button"
                onClick={clearAll}
                className="inline-flex min-h-10 items-center gap-2 rounded-lg border border-border bg-surface px-4 py-2 text-sm font-semibold text-foreground hover:bg-background"
              >
                <SearchX className="h-4 w-4" aria-hidden />
                Limpar filtros
              </button>
            ) : undefined
          }
        />
      ) : (
        <>
        <div className="overflow-x-auto rounded-xl border border-border bg-surface shadow-sm">
          <table className="min-w-full text-left text-sm">
            <thead className="border-b border-border bg-background text-xs uppercase text-muted">
              <tr>
                <th className="px-4 py-3 font-medium">Status</th>
                <th className="px-4 py-3 font-medium">Cliente</th>
                <th className="px-4 py-3 font-medium">Dispositivo</th>
                <th className="px-4 py-3 font-medium">Último boot SO</th>
                <th className="px-4 py-3 font-medium">Alertas</th>
                <th className="px-4 py-3 font-medium">Chamados</th>
                <th className="px-4 py-3 font-medium">Última sync</th>
                <th className="min-w-[220px] max-w-md px-4 py-3 font-medium">
                  RAM · Disco · CPU · GPU
                </th>
                <th className="min-w-[140px] max-w-xs px-4 py-3 font-medium">
                  Antivírus
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border">
              {paginate(filtered, effectivePage, pageSize).map((d) => (
                <tr
                  key={d.id}
                  className="cursor-pointer hover:bg-background/80"
                  onClick={() => setDetailId(d.id)}
                  onKeyDown={(e) => {
                    if (e.key === "Enter" || e.key === " ") {
                      e.preventDefault();
                      setDetailId(d.id);
                    }
                  }}
                  tabIndex={0}
                  role="button"
                >
                  <td className="px-4 py-3">
                    <span
                      className={`inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-xs font-semibold ${
                        d.isOnline
                          ? "bg-success/12 text-success"
                          : "bg-muted/15 text-muted"
                      }`}
                    >
                      <span
                        className={`h-1.5 w-1.5 rounded-full ${
                          d.isOnline ? "bg-success" : "bg-muted"
                        }`}
                      />
                      {d.adoptionStatus === "pending"
                        ? "Aguardando aprovação"
                        : d.isOnline
                          ? "Online"
                          : "Offline"}
                    </span>
                  </td>
                  <td className="px-4 py-3 font-medium">{d.clientName}</td>
                  <td className="px-4 py-3">
                    <p className="font-medium text-primary">{d.hostname}</p>
                    <p className="text-xs text-muted">
                      {d.ipAddress} · {d.macAddress || "—"}
                    </p>
                    <p className="text-xs text-muted">
                      {d.username} · {d.operatingSystem}
                    </p>
                    {d.cpuTempC != null ? (
                      <p className="mt-1 text-xs text-muted">
                        CPU ~{d.cpuTempC}°C
                      </p>
                    ) : null}
                    {!d.agentVersion ? (
                      <p className="mt-1 text-xs font-medium text-warning">
                        Agente antigo — atualize nesta máquina
                      </p>
                    ) : (
                      <p className="mt-1 text-xs text-muted">
                        Agente v{d.agentVersion}
                      </p>
                    )}
                  </td>
                  <td className="px-4 py-3 text-xs text-muted">
                    {d.lastOsBootAt
                      ? new Date(d.lastOsBootAt).toLocaleString("pt-BR")
                      : "—"}
                  </td>
                  <td className="px-4 py-3">
                    {d.openAlertCount > 0 ? (
                      <span className="font-semibold text-danger">{d.openAlertCount}</span>
                    ) : (
                      <span className="text-muted">0</span>
                    )}
                  </td>
                  <td className="px-4 py-3">{d.openTicketCount}</td>
                  <td className="px-4 py-3 text-muted">
                    {new Date(d.lastSeenAt).toLocaleString("pt-BR")}
                  </td>
                  <td
                    className="max-w-md px-4 py-3 text-xs text-muted"
                    title={formatHardwareSummaryLine(d)}
                  >
                    {formatHardwareSummaryLine(d)}
                  </td>
                  <td
                    className="max-w-xs px-4 py-3 text-xs text-muted"
                    title={formatAntivirusSummary(d)}
                  >
                    {formatAntivirusSummary(d)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <Pagination
          page={effectivePage}
          pageSize={pageSize}
          total={filtered.length}
          onPageChange={setPage}
          itemLabel="dispositivos"
        />
        </>
      )}

      {detailId ? (
        <DeviceDetailModal
          deviceId={detailId}
          clients={initialClients}
          onClose={() => setDetailId(null)}
          onSaved={refreshList}
        />
      ) : null}
    </div>
  );
}

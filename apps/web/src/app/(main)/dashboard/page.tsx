import Link from "next/link";
import {
  BellRing,
  Building2,
  LifeBuoy,
  MonitorSmartphone,
  RefreshCw,
  Timer,
  TimerOff,
  Wifi,
  type LucideIcon,
} from "lucide-react";
import { AppHeader } from "@/components/shell/AppHeader";
import {
  DashboardReport,
  type TicketsAnalytics,
} from "@/components/dashboard/DashboardReport";
import { ErrorState } from "@/components/ui/States";
import { fetchJson } from "@/lib/api";

type Overview = {
  devices: number;
  onlineDevices: number;
  activeAlerts: number;
  openTickets: number;
  slaBreached: number;
  slaAtRisk: number;
};

function MetricCard({
  title,
  value,
  tone,
  icon: Icon,
}: {
  title: string;
  value: string;
  tone: "primary" | "danger" | "warning" | "neutral";
  icon: LucideIcon;
}) {
  const toneClass =
    tone === "primary"
      ? "border-primary/40 bg-primary/10 text-primary"
      : tone === "danger"
        ? "border-danger/40 bg-danger/10 text-danger"
        : tone === "warning"
          ? "border-warning/40 bg-warning/10 text-warning"
          : "border-border bg-surface text-foreground";

  return (
    <article className={`rounded-xl border p-4 ${toneClass}`}>
      <p className="flex items-center gap-2 text-sm">
        <Icon className="h-4.5 w-4.5" aria-hidden />
        {title}
      </p>
      <p className="mt-2 text-3xl font-semibold tracking-tight">{value}</p>
    </article>
  );
}

const shortcuts = [
  { href: "/tickets", label: "Ver fila de chamados", icon: LifeBuoy },
  { href: "/inventario", label: "Inventário de dispositivos", icon: MonitorSmartphone },
  { href: "/cadastros/clientes", label: "Clientes", icon: Building2 },
];

export default async function DashboardPage() {
  const [data, analytics] = await Promise.all([
    fetchJson<Overview>("/api/v1/dashboard/overview"),
    fetchJson<TicketsAnalytics>("/api/v1/dashboard/tickets-analytics"),
  ]);

  return (
    <>
      <AppHeader
        title="Painel inicial"
        subtitle="Visão operacional de chamados, inventário e alertas."
      />
      <div className="flex-1 space-y-6 p-4 sm:p-6">
        {!data ? (
          <ErrorState
            title="Não foi possível carregar o painel."
            action={
              <Link
                href="/dashboard"
                className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
              >
                <RefreshCw className="h-4 w-4" aria-hidden />
                Tentar de novo
              </Link>
            }
          />
        ) : null}

        <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
          <MetricCard
            title="Chamados abertos"
            value={data ? String(data.openTickets) : "—"}
            tone="primary"
            icon={LifeBuoy}
          />
          <MetricCard
            title="Dispositivos online"
            value={data ? String(data.onlineDevices) : "—"}
            tone="neutral"
            icon={Wifi}
          />
          <MetricCard
            title="Alertas ativos"
            value={data ? String(data.activeAlerts) : "—"}
            tone="danger"
            icon={BellRing}
          />
          <MetricCard
            title="SLA vencido"
            value={data ? String(data.slaBreached ?? 0) : "—"}
            tone="danger"
            icon={TimerOff}
          />
          <MetricCard
            title="SLA em risco (2h)"
            value={data ? String(data.slaAtRisk ?? 0) : "—"}
            tone="warning"
            icon={Timer}
          />
          <MetricCard
            title="Total de dispositivos"
            value={data ? String(data.devices) : "—"}
            tone="neutral"
            icon={MonitorSmartphone}
          />
        </div>

        {analytics ? (
          <div className="rounded-xl border border-border bg-surface p-4 shadow-sm sm:p-6">
            <DashboardReport data={analytics} />
          </div>
        ) : data ? (
          <ErrorState
            title="Não foi possível carregar a visão dos chamados."
            action={
              <Link
                href="/dashboard"
                className="inline-flex min-h-10 items-center gap-2 rounded-lg border border-border bg-surface px-4 py-2 text-sm font-semibold text-foreground hover:bg-background"
              >
                <RefreshCw className="h-4 w-4" aria-hidden />
                Tentar de novo
              </Link>
            }
          />
        ) : null}

        <section className="rounded-xl border border-border bg-surface p-4 shadow-sm sm:p-6">
          <h2 className="text-lg font-semibold">Atalhos</h2>
          <ul className="mt-4 grid gap-2 text-sm sm:grid-cols-3">
            {shortcuts.map((s) => {
              const Icon = s.icon;
              return (
                <li key={s.href}>
                  <Link
                    className="flex min-h-10 items-center gap-2 rounded-lg border border-border px-3 py-2 font-medium text-foreground hover:border-primary/50 hover:text-primary"
                    href={s.href}
                  >
                    <Icon className="h-4.5 w-4.5 text-primary" aria-hidden />
                    {s.label}
                  </Link>
                </li>
              );
            })}
          </ul>
        </section>
      </div>
    </>
  );
}

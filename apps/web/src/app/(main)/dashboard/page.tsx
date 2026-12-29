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
  ArrowRight,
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
    <article className={`vh-card-hover rounded-2xl border p-5 shadow-[var(--shadow-card)] ${toneClass}`}>
      <p className="flex items-center gap-2 text-sm">
        <Icon className="h-4.5 w-4.5" aria-hidden />
        {title}
      </p>
      <p className="vh-display mt-2 text-4xl">{value}</p>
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

  const slaHealthyPct = data
    ? data.openTickets > 0
      ? Math.max(0, Math.min(100, Math.round((1 - data.slaBreached / data.openTickets) * 100)))
      : 100
    : 100;
  const urgentCount = data
    ? data.slaBreached + (data.slaAtRisk ?? 0) + data.activeAlerts
    : 0;
  const sparkDays = (analytics?.byDay ?? []).slice(-14);
  const sparkMax = Math.max(1, ...sparkDays.map((d) => d.count));
  const sparkPoints =
    sparkDays.length > 1
      ? sparkDays
          .map((d, i) => `${(i / (sparkDays.length - 1)) * 100},${26 - (d.count / sparkMax) * 22}`)
          .join(" ")
      : null;

  return (
    <>
      <AppHeader
        title="Painel inicial"
        subtitle="Visão operacional de chamados, inventário e alertas."
      />
      <div className="vh-page flex-1 space-y-6 p-4 sm:p-6">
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


        {data ? (
          <section className="grid gap-4 xl:grid-cols-[1.5fr_1fr]">
            <article className="relative overflow-hidden rounded-3xl bg-gradient-to-br from-[#0b1f1c] via-[#0f766e] to-[#14b8a6] p-6 text-white shadow-[var(--shadow-lift)] sm:p-8">
              <div aria-hidden className="pointer-events-none absolute -right-16 -top-20 h-56 w-56 rounded-full bg-white/15 blur-3xl" />
              <p className="relative flex items-center gap-2 text-sm font-semibold uppercase tracking-wide text-teal-50/85">
                <LifeBuoy className="h-4.5 w-4.5" aria-hidden /> Chamados abertos agora
              </p>
              <div className="relative mt-2 flex flex-wrap items-end gap-x-6 gap-y-2">
                <p className="vh-display text-7xl leading-none">{data.openTickets}</p>
                <p className="max-w-xs pb-1 text-sm text-teal-50/85">
                  {data.slaBreached > 0
                    ? `${data.slaBreached} com SLA vencido pedem atenção imediata.`
                    : "Nenhum SLA vencido. Operação sob controle."}
                </p>
              </div>
              {sparkPoints ? (
                <div className="relative mt-5">
                  <svg viewBox="0 0 100 28" preserveAspectRatio="none" className="h-14 w-full" aria-hidden>
                    <polyline points={sparkPoints} fill="none" stroke="#99f6e4" strokeWidth="2" strokeLinejoin="round" strokeLinecap="round" vectorEffect="non-scaling-stroke" />
                  </svg>
                  <p className="mt-1 text-xs text-teal-50/75">Chamados criados por dia (tendência recente)</p>
                </div>
              ) : null}
              <Link href="/tickets" className="relative mt-5 inline-flex min-h-10 items-center gap-2 rounded-full bg-white px-4 py-2 text-sm font-bold text-teal-900 shadow transition hover:-translate-y-px">
                Abrir a fila <ArrowRight className="h-4 w-4" aria-hidden />
              </Link>
            </article>

            <article className="vh-card vh-card-hover flex flex-col p-6">
              <p className="flex items-center gap-2 text-sm font-semibold uppercase tracking-wide text-muted">
                <Timer className="h-4.5 w-4.5 text-primary" aria-hidden /> SLA no prazo
              </p>
              <div className="mt-3 flex items-center gap-5">
                <svg viewBox="0 0 80 80" className="h-24 w-24 shrink-0 -rotate-90" role="img" aria-label={`SLA no prazo: ${slaHealthyPct}%`}>
                  <circle cx="40" cy="40" r="34" fill="none" stroke="var(--border)" strokeWidth="9" />
                  <circle cx="40" cy="40" r="34" fill="none" stroke="var(--primary)" strokeWidth="9" strokeLinecap="round" strokeDasharray={`${(slaHealthyPct / 100) * 213.6} 213.6`} />
                </svg>
                <div>
                  <p className="vh-display text-5xl">{slaHealthyPct}%</p>
                  <p className="mt-1 text-sm text-muted">
                    {data.slaBreached} vencido(s) · {data.slaAtRisk ?? 0} em risco nas próximas 2h
                  </p>
                </div>
              </div>
              <div className="mt-4 rounded-2xl border border-danger/30 bg-danger/8 p-4">
                <p className="flex items-center gap-2 text-sm font-bold text-danger">
                  <BellRing className="h-4.5 w-4.5" aria-hidden /> Fila urgente
                </p>
                <p className="mt-1 text-sm text-foreground/85">
                  {urgentCount > 0
                    ? `${urgentCount} item(ns) entre SLA vencido, em risco e alertas ativos.`
                    : "Nada urgente agora. Bom momento pra zerar a fila."}
                </p>
                <Link href="/tickets" className="mt-2 inline-flex items-center gap-1 text-sm font-semibold text-primary hover:underline">
                  Ver chamados <ArrowRight className="h-4 w-4" aria-hidden />
                </Link>
              </div>
            </article>
          </section>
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
          <div className="vh-card p-4 sm:p-6">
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

        <section className="vh-card p-4 sm:p-6">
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

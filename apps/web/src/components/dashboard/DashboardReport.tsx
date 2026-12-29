"use client";

import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { priorityLabel, statusLabel } from "@/components/tickets/ticketLabels";

export type TicketsAnalytics = {
  byStatus: { key: string; count: number }[];
  byPriority: { key: string; count: number }[];
  byClient: { key: string; count: number }[];
  byDay: { date: string; count: number }[];
  byAssignee: { key: string; count: number }[];
  avgResolutionMinutes: number | null;
  timeZone: string;
};

function formatAvgResolution(minutes: number | null): string {
  if (minutes === null || !Number.isFinite(minutes)) return "—";
  if (minutes < 60) return `${Math.round(minutes)} min`;
  const hours = minutes / 60;
  if (hours < 48) return `${hours.toFixed(1).replace(".", ",")} h`;
  return `${(hours / 24).toFixed(1).replace(".", ",")} dias`;
}

/** Paleta de gráficos da identidade: teal, grafite e tons de apoio. */
const COLORS = [
  "#0f766e",
  "#14b8a6",
  "#5eead4",
  "#0369a1",
  "#b45309",
  "#52615d",
];

function labelStatus(k: string) {
  return statusLabel[k] ?? k;
}

function labelPriority(k: string) {
  return priorityLabel[k] ?? k;
}

const tooltipStyle = {
  backgroundColor: "var(--surface)",
  border: "1px solid var(--border)",
  borderRadius: 8,
  fontSize: 12,
  color: "var(--foreground)",
};

function DonutCard({
  title,
  data,
  nameFn,
}: {
  title: string;
  data: { key: string; count: number }[];
  nameFn: (k: string) => string;
}) {
  const chartData = data.map((d) => ({
    name: nameFn(d.key),
    value: d.count,
    rawKey: d.key,
  }));

  return (
    <div className="vh-card-hover flex h-full min-h-[260px] flex-col rounded-2xl border border-border bg-background/60 p-5 shadow-[var(--shadow-card)]">
      <h3 className="text-sm font-semibold text-foreground">{title}</h3>
      <div className="mt-2 flex flex-1 flex-col sm:flex-row sm:items-center">
        <div className="h-[200px] w-full sm:w-1/2">
          {chartData.length === 0 ? (
            <p className="flex h-full items-center justify-center text-xs text-muted">
              Sem dados
            </p>
          ) : (
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                <Pie
                  data={chartData}
                  dataKey="value"
                  nameKey="name"
                  cx="50%"
                  cy="50%"
                  innerRadius={52}
                  outerRadius={72}
                  paddingAngle={2}
                >
                  {chartData.map((_, i) => (
                    <Cell
                      key={i}
                      fill={COLORS[i % COLORS.length]}
                      stroke="var(--surface)"
                      strokeWidth={1}
                    />
                  ))}
                </Pie>
                <Tooltip
                  contentStyle={tooltipStyle}
                  labelStyle={{ color: "var(--foreground)" }}
                />
              </PieChart>
            </ResponsiveContainer>
          )}
        </div>
        <ul className="mt-2 max-h-[180px] flex-1 space-y-1.5 overflow-y-auto text-xs sm:mt-0 sm:pl-2">
          {chartData.map((d, i) => (
            <li
              key={d.rawKey}
              className="flex items-center justify-between gap-2 text-foreground/90"
            >
              <span className="flex min-w-0 items-center gap-2">
                <span
                  className="h-2 w-2 shrink-0 rounded-full"
                  style={{ backgroundColor: COLORS[i % COLORS.length] }}
                />
                <span className="truncate">{d.name}</span>
              </span>
              <span className="shrink-0 font-mono text-muted">({d.value})</span>
            </li>
          ))}
        </ul>
      </div>
    </div>
  );
}

export function DashboardReport({ data }: { data: TicketsAnalytics }) {
  return (
    <section className="space-y-4">
      <div>
        <h2 className="vh-display text-2xl text-foreground">
          Visão dos chamados
        </h2>
        <p className="mt-1 text-sm text-muted">
          Distribuição dos chamados agora. Atualize a página para ver os
          números mais recentes.
        </p>
      </div>

      <div className="grid gap-4 lg:grid-cols-2">
        <DonutCard
          title="Total de chamados por status"
          data={data.byStatus}
          nameFn={labelStatus}
        />
        <DonutCard
          title="Chamados por prioridade"
          data={data.byPriority}
          nameFn={labelPriority}
        />
        <DonutCard
          title="Chamados por cliente"
          data={data.byClient}
          nameFn={(k) => k}
        />
        <DonutCard
          title="Chamados abertos por analista"
          data={data.byAssignee ?? []}
          nameFn={(k) => k}
        />
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <div className="vh-card-hover rounded-2xl border border-border bg-background/60 p-5 shadow-[var(--shadow-card)]">
          <h3 className="text-sm font-semibold text-foreground">
            Tempo médio de resolução
          </h3>
          <p className="vh-display mt-2 text-5xl text-primary">
            {formatAvgResolution(data.avgResolutionMinutes)}
          </p>
          <p className="mt-1 text-xs text-muted">
            Da abertura até a resolução, nos chamados já resolvidos.
          </p>
        </div>
        <div className="vh-card-hover rounded-2xl border border-border bg-background/60 p-5 shadow-[var(--shadow-card)]">
          <h3 className="text-sm font-semibold text-foreground">
            Fuso dos relatórios
          </h3>
          <p className="mt-2 text-lg font-semibold text-foreground">
            {data.timeZone ?? "—"}
          </p>
          <p className="mt-1 text-xs text-muted">
            Os chamados por dia seguem o fuso da empresa.
          </p>
        </div>
      </div>

      <div className="vh-card-hover rounded-2xl border border-border bg-background/60 p-5 shadow-[var(--shadow-card)]">
        <h3 className="text-sm font-semibold text-foreground">Chamados por dia</h3>
        <div className="mt-4 h-[240px] w-full">
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={data.byDay} margin={{ top: 8, right: 8, left: 0, bottom: 0 }}>
              <CartesianGrid strokeDasharray="3 3" stroke="var(--border)" />
              <XAxis
                dataKey="date"
                tick={{ fill: "var(--muted)", fontSize: 11 }}
                tickLine={false}
              />
              <YAxis
                tick={{ fill: "var(--muted)", fontSize: 11 }}
                tickLine={false}
                allowDecimals={false}
              />
              <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: "var(--foreground)" }} />
              <Bar
                dataKey="count"
                fill="var(--primary)"
                fillOpacity={0.75}
                radius={[4, 4, 0, 0]}
                name="Criados"
              />
            </BarChart>
          </ResponsiveContainer>
        </div>
      </div>
    </section>
  );
}

"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { Crown, Medal, RefreshCw, Timer, Trophy } from "lucide-react";
import { apiFetch, readApiErrorMessage } from "@/lib/client-api";
import { initialsOf } from "@/components/tickets/ticketLabels";
import { EmptyState, ErrorState, LoadingSkeleton } from "@/components/ui/States";

/**
 * Ranqueamento gamificado de analistas.
 *
 * Contrato esperado do backend (docs/frontend-contratos-api.md):
 *   GET /api/v1/reports/analyst-ranking?period=7d|30d|90d
 *   -> { period, from, to, items: [{ analystId, analystName, resolvedCount,
 *        avgResolutionMinutes, slaCompliancePercent, firstResponseCount? }] }
 * Aceita também lista pura e nomes alternativos de campo. Enquanto o
 * endpoint não existir (404), mostra estado vazio honesto — nenhum
 * número inventado é apresentado como real.
 */
export type RankingPeriod = "7d" | "30d" | "90d";

type RankingEntry = {
  analystId: string;
  analystName: string;
  resolvedCount: number;
  avgResolutionMinutes: number | null;
  slaCompliancePercent: number | null;
};

const PERIODS: { id: RankingPeriod; label: string }[] = [
  { id: "7d", label: "7 dias" },
  { id: "30d", label: "30 dias" },
  { id: "90d", label: "90 dias" },
];

function num(value: unknown): number | null {
  return typeof value === "number" && Number.isFinite(value) ? value : null;
}

function normalizeEntry(raw: Record<string, unknown>, index: number): RankingEntry | null {
  const name =
    (typeof raw.analystName === "string" && raw.analystName) ||
    (typeof raw.name === "string" && raw.name) ||
    "";
  if (!name) return null;
  const resolved =
    num(raw.resolvedCount) ?? num(raw.resolved) ?? num(raw.resolvedTickets) ?? 0;
  return {
    analystId:
      (typeof raw.analystId === "string" && raw.analystId) ||
      (typeof raw.id === "string" && raw.id) ||
      `analista-${index}`,
    analystName: name,
    resolvedCount: resolved,
    avgResolutionMinutes:
      num(raw.avgResolutionMinutes) ?? num(raw.averageResolutionMinutes),
    slaCompliancePercent:
      num(raw.slaCompliancePercent) ?? num(raw.slaPercent) ?? num(raw.slaCompliance),
  };
}

function formatAvg(minutes: number | null): string {
  if (minutes === null) return "—";
  if (minutes < 60) return `${Math.round(minutes)} min`;
  const hours = minutes / 60;
  if (hours < 48) return `${hours.toFixed(hours < 10 ? 1 : 0).replace(".", ",")} h`;
  return `${(hours / 24).toFixed(1).replace(".", ",")} d`;
}

const PODIUM_STYLES = [
  {
    ring: "border-amber-400/70",
    chip: "bg-amber-400 text-amber-950",
    bar: "from-amber-300 to-amber-500",
    height: "h-28",
    label: "1º lugar",
  },
  {
    ring: "border-slate-300/80",
    chip: "bg-slate-200 text-slate-800",
    bar: "from-slate-200 to-slate-400",
    height: "h-20",
    label: "2º lugar",
  },
  {
    ring: "border-orange-400/60",
    chip: "bg-orange-300 text-orange-950",
    bar: "from-orange-300 to-orange-500",
    height: "h-14",
    label: "3º lugar",
  },
] as const;

export function AnalystRanking() {
  const [period, setPeriod] = useState<RankingPeriod>("30d");
  const [entries, setEntries] = useState<RankingEntry[] | null>(null);
  const [unavailable, setUnavailable] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  const load = useCallback(async (p: RankingPeriod) => {
    setLoading(true);
    setError(null);
    setUnavailable(false);
    try {
      const res = await apiFetch(`/api/v1/reports/analyst-ranking?period=${p}`);
      if (res.status === 404) {
        setEntries([]);
        setUnavailable(true);
        return;
      }
      if (!res.ok) {
        setError(await readApiErrorMessage(res, "Não foi possível carregar o ranking."));
        setEntries(null);
        return;
      }
      const data = (await res.json()) as unknown;
      const list = Array.isArray(data)
        ? data
        : data && typeof data === "object" && Array.isArray((data as { items?: unknown }).items)
          ? ((data as { items: unknown[] }).items)
          : [];
      const normalized = list
        .map((item, i) =>
          item && typeof item === "object"
            ? normalizeEntry(item as Record<string, unknown>, i)
            : null,
        )
        .filter((e): e is RankingEntry => e !== null)
        .sort((a, b) => b.resolvedCount - a.resolvedCount);
      setEntries(normalized);
    } catch {
      setError("Não foi possível conectar. Confira sua conexão e tente de novo.");
      setEntries(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load(period);
  }, [period, load]);

  const maxResolved = useMemo(
    () => Math.max(1, ...(entries ?? []).map((e) => e.resolvedCount)),
    [entries],
  );
  const podium = (entries ?? []).slice(0, 3);
  // Ordem visual do pódio: 2º, 1º, 3º.
  const podiumOrder = [podium[1], podium[0], podium[2]].filter(Boolean) as RankingEntry[];
  const totalResolved = (entries ?? []).reduce((acc, e) => acc + e.resolvedCount, 0);

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div
          className="inline-flex rounded-full border border-border bg-surface p-1 shadow-sm"
          role="tablist"
          aria-label="Período do ranking"
        >
          {PERIODS.map((p) => (
            <button
              key={p.id}
              type="button"
              role="tab"
              aria-selected={period === p.id}
              onClick={() => setPeriod(p.id)}
              className={`min-h-10 rounded-full px-4 py-2 text-sm font-semibold transition ${
                period === p.id
                  ? "bg-primary text-on-primary shadow-sm"
                  : "text-muted hover:text-foreground"
              }`}
            >
              {p.label}
            </button>
          ))}
        </div>
        {entries && entries.length > 0 ? (
          <p className="text-sm text-muted">
            <strong className="text-foreground">{totalResolved}</strong>{" "}
            {totalResolved === 1 ? "chamado resolvido" : "chamados resolvidos"} no período
          </p>
        ) : null}
      </div>

      {loading && entries === null ? <LoadingSkeleton rows={5} /> : null}

      {error ? (
        <ErrorState
          title={error}
          action={
            <button
              type="button"
              onClick={() => void load(period)}
              className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
            >
              <RefreshCw className="h-4 w-4" aria-hidden />
              Tentar de novo
            </button>
          }
        />
      ) : null}

      {!loading && !error && entries !== null && entries.length === 0 ? (
        <EmptyState
          title={
            unavailable
              ? "Ranking ainda não disponível nesta instalação"
              : "Nenhum chamado resolvido neste período"
          }
          description={
            unavailable
              ? "Assim que o relatório de analistas for ativado, o pódio aparece aqui com resolvidos, tempo médio e SLA de cada analista. Nenhum número é inventado enquanto isso."
              : "Quando a equipe resolver chamados neste período, o pódio e o gráfico aparecem aqui."
          }
        />
      ) : null}

      {entries && entries.length > 0 ? (
        <div className="grid gap-5 xl:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]">
          {/* Pódio */}
          <section
            aria-label="Pódio dos analistas"
            className="vh-card relative overflow-hidden rounded-3xl p-5"
          >
            <div
              aria-hidden
              className="pointer-events-none absolute -right-16 -top-16 h-48 w-48 rounded-full bg-teal-400/15 blur-3xl"
            />
            <h2 className="relative flex items-center gap-2 text-sm font-bold uppercase tracking-wide text-muted">
              <Trophy className="h-4 w-4 text-primary" aria-hidden />
              Pódio do período
            </h2>
            <div className="relative mt-6 flex items-end justify-center gap-3 sm:gap-5">
              {podiumOrder.map((entry) => {
                const place = podium.indexOf(entry);
                const style = PODIUM_STYLES[place];
                return (
                  <div
                    key={entry.analystId}
                    className="flex w-24 flex-col items-center text-center sm:w-28"
                  >
                    {place === 0 ? (
                      <Crown className="mb-1 h-6 w-6 text-amber-500" aria-hidden />
                    ) : (
                      <Medal className="mb-1 h-5 w-5 text-muted" aria-hidden />
                    )}
                    <span
                      className={`flex h-16 w-16 items-center justify-center rounded-full border-4 bg-gradient-to-br from-teal-600 to-teal-800 text-lg font-extrabold text-white shadow-lg ${style.ring}`}
                      aria-hidden
                    >
                      {initialsOf(entry.analystName)}
                    </span>
                    <p className="mt-2 w-full truncate text-sm font-bold text-foreground" title={entry.analystName}>
                      {entry.analystName}
                    </p>
                    <p className="text-xs text-muted">
                      {entry.resolvedCount}{" "}
                      {entry.resolvedCount === 1 ? "resolvido" : "resolvidos"}
                    </p>
                    <div
                      className={`mt-3 flex w-full items-start justify-center rounded-t-2xl bg-gradient-to-b pt-2 ${style.bar} ${style.height}`}
                    >
                      <span className={`rounded-full px-2.5 py-0.5 text-xs font-extrabold ${style.chip}`}>
                        {style.label}
                      </span>
                    </div>
                  </div>
                );
              })}
            </div>
            <dl className="relative mt-5 grid grid-cols-3 gap-2 text-center">
              {podium.map((entry) => (
                <div key={entry.analystId} className="rounded-xl bg-background/70 px-2 py-2">
                  <dt className="truncate text-[11px] font-semibold uppercase tracking-wide text-muted">
                    {entry.analystName.split(" ")[0]}
                  </dt>
                  <dd className="mt-0.5 text-xs text-foreground">
                    <Timer className="mr-1 inline h-3.5 w-3.5 text-primary" aria-hidden />
                    {formatAvg(entry.avgResolutionMinutes)}
                    {entry.slaCompliancePercent !== null
                      ? ` · SLA ${Math.round(entry.slaCompliancePercent)}%`
                      : ""}
                  </dd>
                </div>
              ))}
            </dl>
          </section>

          {/* Ranking lado a lado com gráfico de barras */}
          <section
            aria-label="Ranking completo de analistas"
            className="vh-card overflow-hidden rounded-3xl"
          >
            <h2 className="border-b border-border px-5 py-4 text-sm font-bold uppercase tracking-wide text-muted">
              Resolvidos por analista
            </h2>
            <ol className="divide-y divide-border">
              {entries.map((entry, index) => (
                <li key={entry.analystId} className="px-5 py-3.5">
                  <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
                    <span
                      className={`flex h-8 w-8 shrink-0 items-center justify-center rounded-full text-xs font-extrabold ${
                        index === 0
                          ? "bg-amber-400 text-amber-950"
                          : index === 1
                            ? "bg-slate-200 text-slate-800"
                            : index === 2
                              ? "bg-orange-300 text-orange-950"
                              : "bg-primary/12 text-primary"
                      }`}
                      aria-label={`${index + 1}º lugar`}
                    >
                      {index + 1}º
                    </span>
                    <span
                      className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-gradient-to-br from-teal-600 to-teal-800 text-xs font-bold text-white"
                      aria-hidden
                    >
                      {initialsOf(entry.analystName)}
                    </span>
                    <span className="min-w-0 flex-1 truncate font-semibold text-foreground">
                      {entry.analystName}
                    </span>
                    <span className="text-sm text-muted">
                      tempo médio{" "}
                      <strong className="text-foreground">
                        {formatAvg(entry.avgResolutionMinutes)}
                      </strong>
                    </span>
                    <span className="text-sm text-muted">
                      SLA{" "}
                      <strong className="text-foreground">
                        {entry.slaCompliancePercent !== null
                          ? `${Math.round(entry.slaCompliancePercent)}%`
                          : "—"}
                      </strong>
                    </span>
                    <span className="min-w-16 text-right text-lg font-extrabold text-primary">
                      {entry.resolvedCount}
                    </span>
                  </div>
                  <div
                    className="mt-2 h-2.5 overflow-hidden rounded-full bg-muted/20"
                    role="img"
                    aria-label={`${entry.analystName}: ${entry.resolvedCount} chamados resolvidos`}
                  >
                    <div
                      className="h-full rounded-full bg-gradient-to-r from-teal-700 via-teal-500 to-teal-300 transition-all duration-500"
                      style={{
                        width: `${Math.max(3, Math.round((entry.resolvedCount / maxResolved) * 100))}%`,
                      }}
                    />
                  </div>
                </li>
              ))}
            </ol>
          </section>
        </div>
      ) : null}
    </div>
  );
}

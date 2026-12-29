import { BellRing, CircleCheck, LifeBuoy, Timer, Wifi } from "lucide-react";
import { LogoMark } from "./Logo";

/**
 * Cena do produto funcionando (arte em código, sem imagem gerada):
 * mini painel com fila, SLA e inventário — usada no login e no portal
 * pra mostrar o VisoHelp em uso, não um card no vazio.
 * Decorativa: aria-hidden, nenhum dado real.
 */
const queue = [
  { id: "#A41F", title: "Impressora do financeiro não responde", who: "MR", sla: "SLA 42 min", tone: "text-warning", bar: "72%", barClass: "bg-warning" },
  { id: "#A41E", title: "Acesso ao ERP para novo colaborador", who: "JS", sla: "SLA 3 h", tone: "text-primary", bar: "38%", barClass: "bg-primary" },
  { id: "#A41D", title: "Notebook lento após atualização", who: "AL", sla: "Resolvido", tone: "text-success", bar: "100%", barClass: "bg-success" },
];

export function ProductScene({ compact = false }: { compact?: boolean }) {
  return (
    <div aria-hidden className="relative select-none">
      <div className="absolute -inset-6 rounded-[2rem] bg-gradient-to-br from-teal-400/25 via-transparent to-teal-900/30 blur-2xl" />
      <div className="vh-card relative overflow-hidden">
        <div className="flex items-center gap-2 border-b border-border bg-background/70 px-4 py-3">
          <LogoMark className="h-6 w-6" />
          <span className="text-sm font-bold tracking-tight">
            Viso<span className="text-primary">Help</span>
          </span>
          <span className="ml-auto inline-flex items-center gap-1.5 rounded-full bg-success/15 px-2.5 py-1 text-[11px] font-semibold text-success">
            <span className="h-1.5 w-1.5 animate-pulse rounded-full bg-success" />
            Operação ao vivo
          </span>
        </div>

        <div className="grid grid-cols-3 gap-3 p-4">
          <div className="rounded-xl bg-gradient-to-br from-teal-500 to-teal-800 p-3 text-white shadow-lg">
            <p className="flex items-center gap-1 text-[11px] font-semibold uppercase tracking-wide opacity-90">
              <LifeBuoy className="h-3.5 w-3.5" /> Abertos
            </p>
            <p className="mt-1 text-3xl font-extrabold tracking-tight">18</p>
            <svg viewBox="0 0 100 24" className="mt-1 h-5 w-full" fill="none">
              <polyline points="0,18 16,14 32,16 48,9 64,11 80,5 100,7" stroke="#99f6e4" strokeWidth="2.5" strokeLinecap="round" />
            </svg>
          </div>
          <div className="rounded-xl border border-border bg-background/70 p-3">
            <p className="flex items-center gap-1 text-[11px] font-semibold uppercase tracking-wide text-muted">
              <Timer className="h-3.5 w-3.5" /> SLA no prazo
            </p>
            <p className="mt-1 text-3xl font-extrabold tracking-tight text-primary">94%</p>
            <div className="mt-2 h-1.5 overflow-hidden rounded-full bg-muted/25">
              <div className="h-full w-[94%] rounded-full bg-gradient-to-r from-teal-400 to-teal-600" />
            </div>
          </div>
          <div className="rounded-xl border border-border bg-background/70 p-3">
            <p className="flex items-center gap-1 text-[11px] font-semibold uppercase tracking-wide text-muted">
              <Wifi className="h-3.5 w-3.5" /> Online
            </p>
            <p className="mt-1 text-3xl font-extrabold tracking-tight">132</p>
            <p className="mt-1 text-[11px] text-muted">dispositivos monitorados</p>
          </div>
        </div>

        {!compact ? (
          <ul className="space-y-2 px-4 pb-4">
            {queue.map((t) => (
              <li key={t.id} className="flex items-center gap-3 rounded-xl border border-border bg-surface px-3 py-2.5 shadow-sm">
                <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-gradient-to-br from-teal-400 to-teal-700 text-[11px] font-bold text-white">
                  {t.who}
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block truncate text-sm font-medium">{t.title}</span>
                  <span className="mt-1 block h-1 overflow-hidden rounded-full bg-muted/25">
                    <span className={`block h-full rounded-full ${t.barClass}`} style={{ width: t.bar }} />
                  </span>
                </span>
                <span className="shrink-0 text-right">
                  <span className="block font-mono text-[11px] text-muted">{t.id}</span>
                  <span className={`block text-[11px] font-semibold ${t.tone}`}>{t.sla}</span>
                </span>
              </li>
            ))}
          </ul>
        ) : null}
      </div>

      <div className="vh-float vh-card absolute -right-3 -top-5 flex items-center gap-2 px-3 py-2 text-xs font-semibold">
        <CircleCheck className="h-4 w-4 text-success" /> Chamado resolvido
      </div>
      {!compact ? (
        <div className="vh-float vh-card absolute -bottom-5 -left-3 flex items-center gap-2 px-3 py-2 text-xs font-semibold" style={{ animationDelay: "1.4s" }}>
          <BellRing className="h-4 w-4 text-warning" /> SLA em risco: 2 chamados
        </div>
      ) : null}
    </div>
  );
}

import { Download, LifeBuoy, MonitorSmartphone, Trash2 } from "lucide-react";
import { AppHeader } from "@/components/shell/AppHeader";

function getDownloadHref(): string {
  const override = process.env.NEXT_PUBLIC_AGENT_DOWNLOAD_URL?.trim();
  if (override) return override.replace(/\/$/, "");
  return "/downloads/VisoHelp.Agent.zip";
}

function getUninstallHref(): string {
  const override = process.env.NEXT_PUBLIC_AGENT_UNINSTALL_URL?.trim();
  if (override) return override.replace(/\/$/, "");
  return "/downloads/Desinstalar-VisoHelp-Agent.cmd";
}

export default function AgentePage() {
  const href = getDownloadHref();
  const uninstallHref = getUninstallHref();

  return (
    <>
      <AppHeader
        title="Agente Windows"
        subtitle="Instale o agente nas máquinas dos clientes para inventário e atalho para abrir chamado."
      />
      <div className="flex-1 space-y-6 p-4 sm:p-6">
        <div className="max-w-2xl rounded-xl border border-border bg-surface p-4 shadow-sm sm:p-6">
          <div className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
            <div>
              <h2 className="flex items-center gap-2 text-sm font-semibold text-foreground">
                <MonitorSmartphone className="h-4.5 w-4.5 text-primary" aria-hidden />
                Pacote do agente
              </h2>
              <p className="mt-2 text-sm text-muted">
                Na primeira execução, o assistente pede apenas o{" "}
                <strong className="text-foreground">código da empresa</strong>{" "}
                (o mesmo exibido na lista de clientes).
              </p>
              <ul className="mt-3 list-inside list-disc text-sm text-muted">
                <li>Sincroniza o inventário (RAM, disco, antivírus).</li>
                <li>Ícone na bandeja: abrir chamado, sincronizar, sair.</li>
                <li>Atalho na área de trabalho para abrir chamado.</li>
              </ul>
            </div>
            <a
              href={href}
              download={href.startsWith("/") ? "VisoHelp.Agent.zip" : undefined}
              className="inline-flex min-h-10 shrink-0 items-center justify-center gap-2 rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-on-primary shadow-sm transition hover:bg-primary-hover"
            >
              <Download className="h-4 w-4" aria-hidden />
              Baixar o agente
            </a>
          </div>
          <p className="mt-4 flex items-start gap-2 border-t border-border pt-4 text-sm text-muted">
            <LifeBuoy className="mt-0.5 h-4 w-4 shrink-0 text-primary" aria-hidden />
            Se o download não começar, fale com o suporte do VisoHelp.
          </p>
        </div>

        <div className="max-w-2xl rounded-xl border border-border bg-surface p-4 shadow-sm sm:p-6">
          <div className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
            <div>
              <h2 className="flex items-center gap-2 text-sm font-semibold text-foreground">
                <Trash2 className="h-4.5 w-4.5 text-danger" aria-hidden />
                Desinstalar o agente
              </h2>
              <p className="mt-2 text-sm text-muted">
                Remove o VisoHelp Agent da máquina do cliente, incluindo a
                inicialização automática e o atalho na área de trabalho.
              </p>
              <p className="mt-2 text-sm text-muted">
                Execute o arquivo baixado com clique duplo no PC do cliente.
                Não é necessário ser administrador.
              </p>
            </div>
            <a
              href={uninstallHref}
              download={
                uninstallHref.startsWith("/")
                  ? "Desinstalar-VisoHelp-Agent.cmd"
                  : undefined
              }
              className="inline-flex min-h-10 shrink-0 items-center justify-center gap-2 rounded-lg border border-border bg-background px-4 py-2.5 text-sm font-semibold text-foreground shadow-sm transition hover:bg-surface"
            >
              <Download className="h-4 w-4" aria-hidden />
              Baixar desinstalador
            </a>
          </div>
        </div>
      </div>
    </>
  );
}

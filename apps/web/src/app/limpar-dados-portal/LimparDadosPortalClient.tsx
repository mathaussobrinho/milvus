"use client";

import { useEffect, useSyncExternalStore } from "react";
import { clearVisoHelpPortalAgentBrowserData } from "@/lib/visohelp-portal-storage";

export function LimparDadosPortalClient() {
  const done = useSyncExternalStore(
    () => () => {},
    () => true,
    () => false,
  );

  useEffect(() => {
    clearVisoHelpPortalAgentBrowserData();
  }, []);

  return (
    <div className="mx-auto flex min-h-[60vh] max-w-lg flex-col justify-center px-4 py-12 text-center">
      <h1 className="text-xl font-semibold text-foreground">
        Dados locais do portal removidos
      </h1>
      <p className="mt-3 text-sm text-muted">
        Os dados do <strong>VisoHelp Abrir chamado</strong> (perfil, código do
        agente neste navegador, e-mail de acompanhamento) foram apagados deste
        site. Na próxima vez que abrir o chamado, será preciso preencher nome,
        cargo, setor, e-mail e telefone de novo.
      </p>
      <p className="mt-4 text-xs text-muted">
        {done
          ? "Pode fechar esta janela."
          : "Limpando os dados do navegador neste site…"}
      </p>
    </div>
  );
}

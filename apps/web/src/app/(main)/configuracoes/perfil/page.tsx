import { Suspense } from "react";
import { AppHeader } from "@/components/shell/AppHeader";
import { PerfilForm } from "./PerfilForm";

export default function PerfilPage() {
  return (
    <>
      <AppHeader
        title="Perfil"
        subtitle="Seus dados, senha e grupos vinculados no VisoHelp."
      />
      <div className="flex-1 p-4 sm:p-6">
        <Suspense fallback={<p className="text-sm text-muted">Carregando perfil…</p>}>
          <PerfilForm />
        </Suspense>
      </div>
    </>
  );
}

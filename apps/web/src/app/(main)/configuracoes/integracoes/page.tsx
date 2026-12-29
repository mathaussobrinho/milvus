import { AppHeader } from "@/components/shell/AppHeader";
import { IntegracaoManager } from "./IntegracaoManager";

export default function IntegracaoPage() {
  return (
    <>
      <AppHeader
        title="Integração"
        subtitle="Chaves de API para conectar outras ferramentas ao VisoHelp."
      />
      <div className="flex-1 p-4 sm:p-6">
        <IntegracaoManager />
      </div>
    </>
  );
}

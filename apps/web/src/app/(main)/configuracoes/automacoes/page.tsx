import { redirect } from "next/navigation";

// Sem tela vazia: Configurações abre no que existe (Perfil).
export default function Page() {
  redirect("/configuracoes/perfil");
}

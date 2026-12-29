import { redirect } from "next/navigation";

// Rota antiga de cadastro ainda não existente: não promete o que não entrega.
export default function Page() {
  redirect("/cadastros/clientes");
}

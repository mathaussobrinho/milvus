import { AppHeader } from "@/components/shell/AppHeader";

export default function CadastrosLayout({
  children,
}: {
  children: React.ReactNode;
}) {
  return (
    <>
      <AppHeader
        title="Cadastros"
        subtitle="Clientes e analistas da sua operação."
      />
      <div className="flex-1">{children}</div>
    </>
  );
}

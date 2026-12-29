// Cada tela de Configurações renderiza o próprio AppHeader (título,
// subtítulo e o toggle de modo claro/escuro). O layout não adiciona
// outro cabeçalho para não duplicar o toggle na tela.
export default function ConfiguracoesLayout({
  children,
}: {
  children: React.ReactNode;
}) {
  return <>{children}</>;
}

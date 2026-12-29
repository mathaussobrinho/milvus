import { EmptyState } from "@/components/ui/States";

type Props = {
  titulo: string;
};

export function PlaceholderCadastro({ titulo }: Props) {
  return (
    <div className="p-4 sm:p-6">
      <EmptyState
        title={titulo}
        description="Nada por aqui ainda."
      />
    </div>
  );
}

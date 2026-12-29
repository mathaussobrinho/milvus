import { ThemeToggle } from "@/components/theme/ThemeToggle";

type Props = {
  title: string;
  subtitle?: string;
  action?: React.ReactNode;
};

export function AppHeader({ title, subtitle, action }: Props) {
  return (
    <header className="flex flex-wrap items-center justify-between gap-4 border-b border-border bg-surface/85 px-4 py-5 backdrop-blur sm:px-6">
      <div className="min-w-0">
        <h1 className="vh-display text-3xl sm:text-4xl">{title}</h1>
        {subtitle ? (
          <p className="mt-1 text-sm text-muted">{subtitle}</p>
        ) : null}
      </div>
      <div className="flex flex-wrap items-center justify-end gap-3">
        <span className="hidden lg:inline-flex">
          <ThemeToggle />
        </span>
        {action}
      </div>
    </header>
  );
}

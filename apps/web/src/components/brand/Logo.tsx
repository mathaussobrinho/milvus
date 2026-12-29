import { useId } from "react";

/**
 * Marca do VisoHelp: um "V" cujo braço direito sobe como um check
 * (chamado resolvido), dentro de um quadrado arredondado teal.
 * Desenhado em SVG no código — sem imagem gerada.
 */
export function LogoMark({ className = "h-9 w-9" }: { className?: string }) {
  const gradientId = useId();
  return (
    <svg
      viewBox="0 0 64 64"
      className={className}
      role="img"
      aria-label="VisoHelp"
    >
      <defs>
        <linearGradient id={gradientId} x1="0" y1="0" x2="1" y2="1">
          <stop offset="0%" stopColor="#14b8a6" />
          <stop offset="100%" stopColor="#0f766e" />
        </linearGradient>
      </defs>
      <rect width="64" height="64" rx="15" fill={`url(#${gradientId})`} />
      <path
        d="M17 19 L30.5 46 L39 29.5 L47.5 19"
        fill="none"
        stroke="#ffffff"
        strokeWidth="6.5"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <circle cx="47.5" cy="13.5" r="3.2" fill="#99f6e4" />
    </svg>
  );
}

export function VisoHelpLogo({
  subtitle = "Service Desk",
  className = "",
  onDark = false,
}: {
  subtitle?: string | null;
  className?: string;
  /** Sobre fundo grafite/teal escuro (login, portal): texto branco. */
  onDark?: boolean;
}) {
  return (
    <span className={`inline-flex items-center gap-2.5 ${className}`}>
      <LogoMark />
      <span className="leading-tight">
        <span className={`block text-lg font-bold tracking-tight ${onDark ? "text-white" : "text-foreground"}`}>
          Viso<span className="text-primary">Help</span>
        </span>
        {subtitle ? (
          <span className={`block text-xs font-medium ${onDark ? "text-teal-50/70" : "text-muted"}`}>
            {subtitle}
          </span>
        ) : null}
      </span>
    </span>
  );
}

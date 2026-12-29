"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useEffect, useState } from "react";
import {
  Bot,
  Building2,
  ChevronDown,
  ChevronRight,
  CircleUserRound,
  FolderKanban,
  KeyRound,
  LayoutDashboard,
  LifeBuoy,
  MonitorSmartphone,
  Settings,
  UserCog,
  X,
  type LucideIcon,
} from "lucide-react";
import { VisoHelpLogo } from "@/components/brand/Logo";
import { SidebarProfile } from "@/components/shell/SidebarProfile";
import { apiFetch } from "@/lib/client-api";

type NavItem = { href: string; label: string; icon: LucideIcon };

const mainNav: NavItem[] = [
  { href: "/dashboard", label: "Painel", icon: LayoutDashboard },
  { href: "/tickets", label: "Chamados", icon: LifeBuoy },
  { href: "/inventario", label: "Inventário", icon: MonitorSmartphone },
];

// Só entra no menu o que existe de verdade (sem placeholder).
const cadastrosSub: NavItem[] = [
  { href: "/cadastros/clientes", label: "Clientes", icon: Building2 },
  { href: "/cadastros/analistas", label: "Analistas", icon: UserCog },
];

const configSub: NavItem[] = [
  { href: "/configuracoes/perfil", label: "Perfil", icon: CircleUserRound },
  { href: "/configuracoes/agente", label: "Agente Windows", icon: Bot },
];

// Chaves de API: só administrador vê (o backend também exige Admin).
const configSubAdmin: NavItem[] = [
  { href: "/configuracoes/integracoes", label: "Integração", icon: KeyRound },
];

function NavLink({
  item,
  active,
  onNavigate,
  sub = false,
}: {
  item: NavItem;
  active: boolean;
  onNavigate?: () => void;
  sub?: boolean;
}) {
  const Icon = item.icon;
  return (
    <Link
      href={item.href}
      onClick={onNavigate}
      aria-current={active ? "page" : undefined}
      className={`flex min-h-10 items-center gap-2.5 rounded-xl px-3 py-2 font-medium transition-all hover:translate-x-0.5 ${
        sub ? "text-sm" : "text-sm"
      } ${
        active
          ? "bg-gradient-to-r from-teal-600 to-teal-500 text-white shadow-md shadow-teal-600/25"
          : "text-foreground/80 hover:bg-background hover:text-foreground"
      }`}
    >
      <Icon className="h-4.5 w-4.5 shrink-0" aria-hidden />
      {item.label}
    </Link>
  );
}

function Submenu({
  label,
  icon: Icon,
  open,
  active,
  onToggle,
  children,
}: {
  label: string;
  icon: LucideIcon;
  open: boolean;
  active: boolean;
  onToggle: () => void;
  children: React.ReactNode;
}) {
  return (
    <>
      <button
        type="button"
        onClick={onToggle}
        aria-expanded={open}
        className={`flex min-h-10 w-full items-center justify-between rounded-lg px-3 py-2 text-left text-sm font-medium transition-colors ${
          active
            ? "bg-primary/12 text-foreground"
            : "text-foreground/80 hover:bg-background"
        }`}
      >
        <span className="flex items-center gap-2.5">
          <Icon className="h-4.5 w-4.5 shrink-0" aria-hidden />
          {label}
        </span>
        {open ? (
          <ChevronDown className="h-4 w-4 text-muted" aria-hidden />
        ) : (
          <ChevronRight className="h-4 w-4 text-muted" aria-hidden />
        )}
      </button>
      {open ? (
        <div className="ml-3 flex flex-col gap-0.5 border-l border-primary/30 pl-2">
          {children}
        </div>
      ) : null}
    </>
  );
}

export function AppSidebar({
  mobileOpen = false,
  onCloseMobile,
}: {
  mobileOpen?: boolean;
  onCloseMobile?: () => void;
}) {
  const pathname = usePathname();
  const cadastrosActive = pathname.startsWith("/cadastros");
  const configActive = pathname.startsWith("/configuracoes");
  const [cadastrosOverride, setCadastrosOverride] = useState<boolean | null>(
    null,
  );
  const [configOverride, setConfigOverride] = useState<boolean | null>(null);
  const [isAdmin, setIsAdmin] = useState(false);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const res = await apiFetch("/api/v1/account/profile");
        if (!res.ok || cancelled) return;
        const data = (await res.json()) as {
          isMaster?: boolean;
          role?: string;
        };
        if (!cancelled) {
          setIsAdmin(
            Boolean(data.isMaster) ||
              (data.role ?? "").toLowerCase() === "admin",
          );
        }
      } catch {
        /* sem perfil, o item de Integração fica oculto */
      }
    })();
    return () => {
      cancelled = true;
    };
  }, []);
  const cadastrosOpen = cadastrosOverride ?? cadastrosActive;
  const configOpen = configOverride ?? configActive;

  const isActive = (href: string) =>
    pathname === href || pathname.startsWith(`${href}/`);

  return (
    <aside
      aria-label="Navegação principal"
      className={`fixed inset-y-0 left-0 z-40 flex w-64 shrink-0 flex-col border-r border-border bg-surface text-foreground shadow-xl transition-transform duration-200 lg:sticky lg:top-0 lg:h-screen lg:w-60 lg:translate-x-0 lg:shadow-none ${
        mobileOpen ? "translate-x-0" : "-translate-x-full"
      }`}
    >
      <div className="flex shrink-0 items-center justify-between border-b border-border px-4 py-4">
        <VisoHelpLogo />
        <button
          type="button"
          onClick={onCloseMobile}
          aria-label="Fechar menu"
          className="flex min-h-10 min-w-10 items-center justify-center rounded-lg text-muted hover:bg-background hover:text-foreground lg:hidden"
        >
          <X className="h-5 w-5" aria-hidden />
        </button>
      </div>

      <nav className="min-h-0 flex-1 overflow-y-auto p-3">
        <div className="flex flex-col gap-1">
          {mainNav.map((item) => (
            <NavLink
              key={item.href}
              item={item}
              active={isActive(item.href)}
              onNavigate={onCloseMobile}
            />
          ))}

          <Submenu
            label="Cadastros"
            icon={FolderKanban}
            open={cadastrosOpen}
            active={cadastrosActive}
            onToggle={() => setCadastrosOverride(!cadastrosOpen)}
          >
            {cadastrosSub.map((item) => (
              <NavLink
                key={item.href}
                item={item}
                sub
                active={isActive(item.href)}
                onNavigate={onCloseMobile}
              />
            ))}
          </Submenu>

          <Submenu
            label="Configurações"
            icon={Settings}
            open={configOpen}
            active={configActive}
            onToggle={() => setConfigOverride(!configOpen)}
          >
            {[...configSub, ...(isAdmin ? configSubAdmin : [])].map((item) => (
              <NavLink
                key={item.href}
                item={item}
                sub
                active={isActive(item.href)}
                onNavigate={onCloseMobile}
              />
            ))}
          </Submenu>
        </div>
      </nav>

      <div className="shrink-0 border-t border-border bg-background/40 p-3">
        <SidebarProfile />
      </div>
    </aside>
  );
}

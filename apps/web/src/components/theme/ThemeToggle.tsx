"use client";

import { useCallback, useSyncExternalStore } from "react";
import { Moon, Sun } from "lucide-react";

const STORAGE_KEY = "visohelp-theme";
const THEME_EVENT = "visohelp-theme-changed";

/**
 * Tema efetivo: escolha salva do usuário; sem escolha, a preferência
 * do sistema (prefers-color-scheme). O script de init no layout raiz
 * aplica a mesma regra antes da pintura, sem flash.
 */
function readEffectiveDark(): boolean {
  if (typeof window === "undefined") return false;
  try {
    const v = localStorage.getItem(STORAGE_KEY);
    if (v === "dark") return true;
    if (v === "light") return false;
  } catch {
    /* ignore */
  }
  return window.matchMedia("(prefers-color-scheme: dark)").matches;
}

function subscribeTheme(onChange: () => void) {
  const mq = window.matchMedia("(prefers-color-scheme: dark)");
  window.addEventListener(THEME_EVENT, onChange);
  window.addEventListener("storage", onChange);
  mq.addEventListener("change", onChange);
  return () => {
    window.removeEventListener(THEME_EVENT, onChange);
    window.removeEventListener("storage", onChange);
    mq.removeEventListener("change", onChange);
  };
}

/** Botão de tema só com ícone (sol/lua), sem texto escrito; persistido no navegador. */
export function ThemeToggle() {
  const dark = useSyncExternalStore(subscribeTheme, readEffectiveDark, () => false);

  const toggle = useCallback(() => {
    const next = !readEffectiveDark();
    document.documentElement.classList.toggle("dark", next);
    try {
      localStorage.setItem(STORAGE_KEY, next ? "dark" : "light");
    } catch {
      /* ignore */
    }
    window.dispatchEvent(new Event(THEME_EVENT));
  }, []);

  return (
    <button
      type="button"
      onClick={toggle}
      className="inline-flex min-h-10 min-w-10 items-center justify-center rounded-full border border-border bg-surface p-2 text-foreground shadow-sm transition-all hover:-translate-y-px hover:border-primary/50 hover:text-primary"
      aria-pressed={dark}
      aria-label={dark ? "Ativar modo claro" : "Ativar modo escuro"}
    >
      <span
        className="flex h-6 w-6 items-center justify-center rounded-full bg-primary/15 text-primary transition-transform duration-300"
        style={{ transform: dark ? "rotate(360deg)" : "rotate(0deg)" }}
        aria-hidden
      >
        {dark ? <Moon className="h-4 w-4" /> : <Sun className="h-4 w-4" />}
      </span>
    </button>
  );
}

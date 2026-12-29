"use client";

import { useCallback, useSyncExternalStore } from "react";
import { Moon, Sun } from "lucide-react";

const STORAGE_KEY = "visohelp-theme";

function readStoredTheme(): boolean {
  if (typeof window === "undefined") return false;
  try {
    const v = localStorage.getItem(STORAGE_KEY);
    if (v === "dark") return true;
    if (v === "light") return false;
  } catch {
    /* ignore */
  }
  return false;
}

function applyDark(dark: boolean) {
  document.documentElement.classList.toggle("dark", dark);
}

const THEME_EVENT = "visohelp-theme-changed";

function subscribeTheme(onChange: () => void) {
  window.addEventListener(THEME_EVENT, onChange);
  window.addEventListener("storage", onChange);
  return () => {
    window.removeEventListener(THEME_EVENT, onChange);
    window.removeEventListener("storage", onChange);
  };
}

export function ThemeToggle() {
  const dark = useSyncExternalStore(
    subscribeTheme,
    readStoredTheme,
    () => false,
  );

  const toggle = useCallback(() => {
    const next = !readStoredTheme();
    applyDark(next);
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
      className="inline-flex min-h-10 items-center gap-2 rounded-lg border border-border bg-background px-3 py-2 text-sm font-medium text-foreground shadow-sm transition-colors hover:bg-surface"
      title={dark ? "Modo claro" : "Modo escuro"}
      aria-pressed={dark}
      aria-label={dark ? "Ativar modo claro" : "Ativar modo escuro"}
    >
      {dark ? (
        <Sun className="h-4.5 w-4.5" aria-hidden />
      ) : (
        <Moon className="h-4.5 w-4.5" aria-hidden />
      )}
      <span className="hidden sm:inline">
        {dark ? "Modo claro" : "Modo escuro"}
      </span>
    </button>
  );
}

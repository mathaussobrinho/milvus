export const AUTH_COOKIE = "visohelp_token";
export const AUTH_STORAGE_KEY = "visohelp_token";
/** Slug da última empresa usada neste navegador (login multi-tenant). */
export const TENANT_SLUG_STORAGE_KEY = "visohelp_tenant_slug";

export function persistTenantSlug(slug: string | null | undefined) {
  if (typeof window === "undefined" || !slug?.trim()) return;
  try {
    localStorage.setItem(TENANT_SLUG_STORAGE_KEY, slug.trim().toLowerCase());
  } catch {
    /* ignore */
  }
}

export function getStoredTenantSlug(): string {
  if (typeof window === "undefined") return "";
  try {
    return localStorage.getItem(TENANT_SLUG_STORAGE_KEY) ?? "";
  } catch {
    return "";
  }
}

export function persistAuthToken(token: string, maxAgeSeconds: number) {
  if (typeof window === "undefined") return;
  localStorage.setItem(AUTH_STORAGE_KEY, token);
  const maxAge = Math.max(60, maxAgeSeconds);
  const secure = window.location.protocol === "https:" ? "; Secure" : "";
  document.cookie = `${AUTH_COOKIE}=${encodeURIComponent(token)}; path=/; max-age=${maxAge}; SameSite=Lax${secure}`;
}

export function clearStoredTenantSlug() {
  if (typeof window === "undefined") return;
  try {
    localStorage.removeItem(TENANT_SLUG_STORAGE_KEY);
  } catch {
    /* ignore */
  }
}

export function clearAuthToken() {
  if (typeof window === "undefined") return;
  localStorage.removeItem(AUTH_STORAGE_KEY);
  document.cookie = `${AUTH_COOKIE}=; path=/; max-age=0; SameSite=Lax`;
}

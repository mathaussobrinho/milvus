import { getApiBase } from "./api-base";
import { AUTH_STORAGE_KEY, clearAuthToken } from "./auth-token";

export function getStoredToken(): string | null {
  if (typeof window === "undefined") return null;
  return localStorage.getItem(AUTH_STORAGE_KEY);
}

let redirectingToLogin = false;

/**
 * Sessão expirada no meio do uso: limpa o token e volta ao login
 * (preservando a tela atual em `next`), em vez de deixar telas
 * vazias/"..." sem saída. Uma vez só, mesmo com várias chamadas 401.
 */
function handleUnauthorized() {
  if (typeof window === "undefined" || redirectingToLogin) return;
  if (window.location.pathname === "/login") return;
  redirectingToLogin = true;
  clearAuthToken();
  const next = `${window.location.pathname}${window.location.search}`;
  window.location.assign(
    `/login?sessao=expirada&next=${encodeURIComponent(next)}`,
  );
}

export async function apiFetch(path: string, init?: RequestInit): Promise<Response> {
  const headers = new Headers(init?.headers);
  const t = getStoredToken();
  if (t) headers.set("Authorization", `Bearer ${t}`);
  const res = await fetch(`${getApiBase()}${path}`, { ...init, headers });
  if (res.status === 401 && t) handleUnauthorized();
  return res;
}

/** Mensagem de erro do backend ({ error }) com fallback amigável. */
export async function readApiErrorMessage(
  res: Response,
  fallback: string,
): Promise<string> {
  if (res.status === 429)
    return "Muitas tentativas em pouco tempo. Aguarde um pouco e tente de novo.";
  const data = (await res.clone().json().catch(() => null)) as {
    error?: unknown;
  } | null;
  return typeof data?.error === "string" && data.error.trim()
    ? data.error
    : fallback;
}

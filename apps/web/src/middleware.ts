import { NextResponse } from "next/server";
import type { NextRequest } from "next/server";
import { AUTH_COOKIE } from "@/lib/auth-token";

/**
 * Telas de autenticação: acessíveis deslogado.
 * `/reset-password` é o link do e-mail do backend (redireciona para
 * `/redefinir-senha` preservando e-mail/token) — precisa ser público,
 * senão quem esqueceu a senha cai no login e perde o token.
 */
const PUBLIC_PATHS = new Set([
  "/login",
  "/esqueci-senha",
  "/redefinir-senha",
  "/reset-password",
  "/cadastro-empresa",
]);

/** Portal público (clientes) — sem cookie de analista. */
const ANONYMOUS_PORTAL_PATHS = new Set(["/abrir-chamado", "/limpar-dados-portal"]);

/**
 * Sessão expirada: cookie presente não é sessão válida. Lê o `exp` do
 * JWT (sem verificar assinatura — quem valida é a API) só para não
 * prender o usuário em telas vazias nem bloquear o /login com um token
 * vencido. Token malformado/sem exp é tratado como expirado.
 */
function isTokenExpired(token: string): boolean {
  try {
    const payload = token.split(".")[1];
    if (!payload) return true;
    const json = atob(payload.replace(/-/g, "+").replace(/_/g, "/"));
    const claims = JSON.parse(json) as { exp?: unknown };
    if (typeof claims.exp !== "number") return true;
    return claims.exp * 1000 <= Date.now();
  } catch {
    return true;
  }
}

export function middleware(request: NextRequest) {
  const { pathname, search } = request.nextUrl;
  const token = request.cookies.get(AUTH_COOKIE)?.value;
  const hasValidSession = Boolean(token) && !isTokenExpired(token as string);

  if (ANONYMOUS_PORTAL_PATHS.has(pathname)) {
    return NextResponse.next();
  }

  if (PUBLIC_PATHS.has(pathname)) {
    // Quem já está logado não precisa do login — exceto nos fluxos de
    // senha, que também servem para quem está logado.
    if (hasValidSession && pathname === "/login") {
      return NextResponse.redirect(new URL("/dashboard", request.url));
    }
    const response = NextResponse.next();
    if (token && !hasValidSession) response.cookies.delete(AUTH_COOKIE);
    return response;
  }

  if (!hasValidSession) {
    const url = request.nextUrl.clone();
    url.pathname = "/login";
    url.search = "";
    // Preserva caminho + query para voltar ao lugar certo após o login.
    url.searchParams.set("next", `${pathname}${search}`);
    if (token) url.searchParams.set("sessao", "expirada");
    const response = NextResponse.redirect(url);
    if (token) response.cookies.delete(AUTH_COOKIE);
    return response;
  }

  return NextResponse.next();
}

export const config = {
  matcher: ["/((?!_next/static|_next/image|favicon.ico|.*\\..*).*)"],
};

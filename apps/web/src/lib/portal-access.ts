import { getApiBase } from "./api-base";

/**
 * Contrato real do portal público (backend fase1-2):
 *
 * POST /api/v1/public/requester-access  { publicCode, email }
 *   -> 200 { message } sempre genérico (não revela se o e-mail existe);
 *      o código (token, vale 24h) vai para o e-mail do solicitante.
 *      Em Development a resposta traz devRequesterToken p/ teste local.
 * GET  /api/v1/public/my-tickets?code=&page=&pageSize=   (headers X-Agent-Key / X-Requester-Token)
 * GET  /api/v1/public/tickets/{id}?code=                  (headers X-Agent-Key / X-Requester-Token)
 * POST /api/v1/public/tickets/{id}/comments
 *      { publicCode, body, agentKey, requesterToken }
 *
 * E-mail digitado sozinho NÃO autoriza mais: só agentKey do dispositivo
 * ou o código enviado ao e-mail. Token inválido/expirado sem agentKey
 * -> 400 { error: "Codigo de acesso invalido ou expirado..." }.
 *
 * O token fica só na sessão da aba (sessionStorage): fechar a aba encerra
 * o acesso, para não vazar os chamados do último solicitante num PC
 * compartilhado.
 */

export type PortalAuth = {
  agentKey: string;
  requesterToken: string | null;
  /** Sessão do dispositivo (atalho do agente), vale 2h só nesta aba. */
  deviceSession?: string | null;
};

export type StoredDeviceSession = {
  session: string;
  hostname: string;
  expiresAt: number;
};

export function deviceSessionKey(publicCode: string) {
  return `visohelp_device_session_${publicCode.trim().toUpperCase()}`;
}

export function loadDeviceSession(
  publicCode: string,
): StoredDeviceSession | null {
  if (typeof window === "undefined") return null;
  try {
    const raw = sessionStorage.getItem(deviceSessionKey(publicCode));
    if (!raw) return null;
    const parsed = JSON.parse(raw) as Partial<StoredDeviceSession>;
    if (
      typeof parsed.session !== "string" ||
      !parsed.session ||
      typeof parsed.expiresAt !== "number" ||
      parsed.expiresAt <= Date.now()
    ) {
      sessionStorage.removeItem(deviceSessionKey(publicCode));
      return null;
    }
    return {
      session: parsed.session,
      hostname: typeof parsed.hostname === "string" ? parsed.hostname : "",
      expiresAt: parsed.expiresAt,
    };
  } catch {
    return null;
  }
}

export function saveDeviceSession(
  publicCode: string,
  session: string,
  hostname: string,
  expiresAtIso: string,
): StoredDeviceSession {
  const stored: StoredDeviceSession = {
    session,
    hostname,
    expiresAt: Date.parse(expiresAtIso) || Date.now() + 2 * 60 * 60 * 1000,
  };
  try {
    sessionStorage.setItem(deviceSessionKey(publicCode), JSON.stringify(stored));
  } catch {
    /* ignore */
  }
  return stored;
}

export function clearDeviceSession(publicCode: string) {
  try {
    sessionStorage.removeItem(deviceSessionKey(publicCode));
  } catch {
    /* ignore */
  }
}

/**
 * Troca o token de uso único do atalho (#deviceToken=, fragmento) por uma
 * sessão do dispositivo. A chave longa do agente nunca vem ao navegador e
 * nenhum nome de pessoa é salvo no PC.
 */
export async function exchangeDeviceToken(
  publicCode: string,
  deviceToken: string,
): Promise<StoredDeviceSession | null> {
  try {
    const res = await fetch(
      `${getApiBase()}/api/v1/public/device-portal-session`,
      {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          publicCode: publicCode.trim().toUpperCase(),
          deviceToken,
        }),
      },
    );
    if (!res.ok) return null;
    const data = (await res.json()) as {
      deviceSession?: unknown;
      hostname?: unknown;
      expiresAt?: unknown;
    };
    if (typeof data.deviceSession !== "string" || !data.deviceSession)
      return null;
    return saveDeviceSession(
      publicCode,
      data.deviceSession,
      typeof data.hostname === "string" ? data.hostname : "",
      typeof data.expiresAt === "string" ? data.expiresAt : "",
    );
  } catch {
    return null;
  }
}

export type StoredRequesterAccess = {
  token: string;
  email: string;
  /** Epoch ms em que o código deixa de valer (24h da emissão). */
  expiresAt: number;
};

const TOKEN_TTL_MS = 24 * 60 * 60 * 1000;

export function portalTokenKey(publicCode: string) {
  return `visohelp_public_token_${publicCode.trim().toUpperCase()}`;
}

export function loadRequesterAccess(
  publicCode: string,
): StoredRequesterAccess | null {
  if (typeof window === "undefined") return null;
  try {
    const raw = sessionStorage.getItem(portalTokenKey(publicCode));
    if (!raw) return null;
    const parsed = JSON.parse(raw) as Partial<StoredRequesterAccess>;
    if (
      typeof parsed.token !== "string" ||
      !parsed.token ||
      typeof parsed.email !== "string" ||
      typeof parsed.expiresAt !== "number" ||
      parsed.expiresAt <= Date.now()
    ) {
      sessionStorage.removeItem(portalTokenKey(publicCode));
      return null;
    }
    return {
      token: parsed.token,
      email: parsed.email,
      expiresAt: parsed.expiresAt,
    };
  } catch {
    return null;
  }
}

export function saveRequesterAccess(
  publicCode: string,
  token: string,
  email: string,
): StoredRequesterAccess {
  const access: StoredRequesterAccess = {
    token: token.trim(),
    email: email.trim().toLowerCase(),
    expiresAt: Date.now() + TOKEN_TTL_MS,
  };
  try {
    sessionStorage.setItem(portalTokenKey(publicCode), JSON.stringify(access));
  } catch {
    /* ignore */
  }
  return access;
}

export function clearRequesterAccess(publicCode: string) {
  try {
    sessionStorage.removeItem(portalTokenKey(publicCode));
  } catch {
    /* ignore */
  }
}

export type RequestAccessResult =
  | { ok: true; message: string; devToken: string | null }
  | { ok: false; message: string };

export async function requestRequesterAccess(
  publicCode: string,
  email: string,
): Promise<RequestAccessResult> {
  let res: Response;
  try {
    res = await fetch(`${getApiBase()}/api/v1/public/requester-access`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        publicCode: publicCode.trim().toUpperCase(),
        email: email.trim(),
      }),
    });
  } catch {
    return {
      ok: false,
      message: "Não foi possível conectar. Confira sua conexão e tente de novo.",
    };
  }
  const data = (await res.json().catch(() => null)) as {
    message?: unknown;
    error?: unknown;
    devRequesterToken?: unknown;
  } | null;
  if (!res.ok) {
    if (res.status === 429) {
      return {
        ok: false,
        message: "Muitas tentativas em pouco tempo. Aguarde um pouco e tente de novo.",
      };
    }
    return {
      ok: false,
      message:
        typeof data?.error === "string" && data.error.trim()
          ? data.error
          : "Não foi possível pedir o código de acesso. Confira o e-mail e tente de novo.",
    };
  }
  return {
    ok: true,
    message:
      typeof data?.message === "string" && data.message.trim()
        ? data.message
        : "Se o e-mail estiver cadastrado neste cliente, enviamos um código de acesso para ele.",
    devToken:
      typeof data?.devRequesterToken === "string"
        ? data.devRequesterToken
        : null,
  };
}

/** Query do portal: só o código público (credencial vai em header, não na URL). */
export function portalAuthParams(publicCode: string): URLSearchParams {
  return new URLSearchParams({ code: publicCode.trim().toUpperCase() });
}

/** Headers de autorização do portal: agentKey e/ou código do solicitante. */
export function portalAuthHeaders(auth: PortalAuth): Record<string, string> {
  const headers: Record<string, string> = {};
  if (auth.agentKey.trim()) headers["X-Agent-Key"] = auth.agentKey.trim();
  if (auth.deviceSession?.trim())
    headers["X-Device-Session"] = auth.deviceSession.trim();
  if (auth.requesterToken?.trim())
    headers["X-Requester-Token"] = auth.requesterToken.trim();
  return headers;
}

/** O backend devolve esse erro quando o código venceu ou não confere. */
export function isRequesterTokenError(message: string): boolean {
  const m = message.toLowerCase();
  return m.includes("codigo de acesso") || m.includes("código de acesso");
}

export async function readApiError(
  res: Response,
  fallback: string,
): Promise<string> {
  if (res.status === 429)
    return "Muitas tentativas em pouco tempo. Aguarde um pouco e tente de novo.";
  const data = (await res.json().catch(() => null)) as {
    error?: unknown;
  } | null;
  return typeof data?.error === "string" && data.error.trim()
    ? data.error
    : fallback;
}

import { getApiBase } from "./api-base";

/**
 * Contrato real do backend (PR #3, branch fase1-2-backend):
 *
 * POST /api/v1/auth/signup
 * Body: { companyName, adminName, email, password, slug? }
 *   - password: mínimo 10 caracteres (Validation.MinPasswordLength)
 *   - slug opcional: sem ele, o backend deriva do nome da empresa;
 *     slug reservado ou já usado -> 409 { error }
 * Resposta 201 (LoginResponse): { accessToken, expiresIn,
 *   analyst: { id, name, email, tenantId, role, ... },
 *   tenant: { id (slug), name, status, plan, trialEndsAt } }
 * Erros: { error: string } (400 validação, 409 slug, 429 rate limit).
 */
export const SIGNUP_PATH = "/api/v1/auth/signup";

export const MIN_PASSWORD_LENGTH = 10;

export type SignupInput = {
  companyName: string;
  adminName: string;
  email: string;
  password: string;
  slug?: string;
};

export type SignupResult =
  | {
      ok: true;
      accessToken: string;
      expiresIn: number;
      tenantSlug: string | null;
      trialEndsAt: string | null;
    }
  | { ok: false; message: string; slugConflict?: boolean };

type SignupResponse = {
  accessToken?: unknown;
  expiresIn?: unknown;
  analyst?: { tenantId?: unknown } | null;
  tenant?: { id?: unknown; trialEndsAt?: unknown } | null;
};

export async function signupTenant(
  input: SignupInput,
): Promise<SignupResult> {
  let res: Response;
  try {
    res = await fetch(`${getApiBase()}${SIGNUP_PATH}`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        companyName: input.companyName,
        adminName: input.adminName,
        email: input.email,
        password: input.password,
        ...(input.slug?.trim() ? { slug: input.slug.trim() } : {}),
      }),
    });
  } catch {
    return {
      ok: false,
      message: "Não foi possível conectar. Confira sua conexão e tente de novo.",
    };
  }

  const data = (await res.json().catch(() => null)) as
    | (SignupResponse & { error?: unknown })
    | null;

  if (!res.ok) {
    if (res.status === 429) {
      return {
        ok: false,
        message: "Muitas tentativas em pouco tempo. Aguarde um pouco e tente de novo.",
      };
    }
    const message =
      typeof data?.error === "string" && data.error.trim()
        ? data.error
        : "Não foi possível criar a conta. Confira os dados e tente de novo.";
    return { ok: false, message, slugConflict: res.status === 409 };
  }

  if (typeof data?.accessToken !== "string" || !data.accessToken) {
    return {
      ok: false,
      message:
        "A conta foi criada, mas não conseguimos entrar automaticamente. Faça login com seu e-mail e senha.",
    };
  }

  const tenantSlug =
    typeof data.tenant?.id === "string"
      ? data.tenant.id
      : typeof data.analyst?.tenantId === "string"
        ? data.analyst.tenantId
        : null;

  return {
    ok: true,
    accessToken: data.accessToken,
    expiresIn: typeof data.expiresIn === "number" ? data.expiresIn : 12 * 3600,
    tenantSlug,
    trialEndsAt:
      typeof data.tenant?.trialEndsAt === "string"
        ? data.tenant.trialEndsAt
        : null,
  };
}

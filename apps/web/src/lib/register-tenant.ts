import { getApiBase } from "./api-base";

/**
 * Contrato assumido com o backend (cadastro self-service de empresa).
 * Isolado aqui de propósito: se a rota/campos mudarem na frente do
 * backend, é só ajustar este arquivo.
 *
 * POST /api/v1/auth/register-tenant
 * Body: { companyName, adminName, adminEmail, adminPassword, acceptedTerms }
 * Resposta esperada (campos opcionais, leitura defensiva):
 *   { accessToken?, expiresIn?, trialEndsAt?, tenant?: { id, name },
 *     company?: { id, name } }
 * Erros: { error: string } — 404/501 são tratados como
 * "cadastro ainda não disponível".
 */
export const REGISTER_TENANT_PATH = "/api/v1/auth/register-tenant";

export type RegisterTenantInput = {
  companyName: string;
  adminName: string;
  adminEmail: string;
  adminPassword: string;
  acceptedTerms: boolean;
};

export type RegisterTenantResult =
  | {
      ok: true;
      accessToken: string | null;
      expiresIn: number | null;
      trialEndsAt: string | null;
    }
  | { ok: false; message: string; unavailable?: boolean };

export async function registerTenant(
  input: RegisterTenantInput,
): Promise<RegisterTenantResult> {
  let res: Response;
  try {
    res = await fetch(`${getApiBase()}${REGISTER_TENANT_PATH}`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(input),
    });
  } catch {
    return {
      ok: false,
      message: "Não foi possível conectar. Confira sua conexão e tente de novo.",
    };
  }

  const data = (await res.json().catch(() => null)) as Record<
    string,
    unknown
  > | null;

  if (!res.ok) {
    if (res.status === 404 || res.status === 501) {
      return {
        ok: false,
        unavailable: true,
        message:
          "O cadastro de novas empresas ainda não está disponível. Fale com a gente para começar o teste.",
      };
    }
    const message =
      typeof data?.error === "string" && data.error.trim()
        ? data.error
        : "Não foi possível criar a conta. Confira os dados e tente de novo.";
    return { ok: false, message };
  }

  return {
    ok: true,
    accessToken:
      typeof data?.accessToken === "string" ? data.accessToken : null,
    expiresIn: typeof data?.expiresIn === "number" ? data.expiresIn : null,
    trialEndsAt:
      typeof data?.trialEndsAt === "string" ? data.trialEndsAt : null,
  };
}

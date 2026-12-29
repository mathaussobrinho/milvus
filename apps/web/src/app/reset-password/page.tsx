import { redirect } from "next/navigation";

/**
 * O e-mail de redefinição do backend linka para
 * /reset-password?email=...&tenant=<slug>&token=...
 * A tela do front é /redefinir-senha; redireciona preservando os parâmetros.
 */
export default async function ResetPasswordRedirectPage({
  searchParams,
}: {
  searchParams: Promise<{ [key: string]: string | string[] | undefined }>;
}) {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(await searchParams)) {
    if (typeof value === "string") params.set(key, value);
    else if (Array.isArray(value) && value[0]) params.set(key, value[0]);
  }
  const query = params.toString();
  redirect(query ? `/redefinir-senha?${query}` : "/redefinir-senha");
}

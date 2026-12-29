"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import {
  isTerminalStatus,
  priorityLabel,
  shortTicketId,
  statusLabel,
} from "@/components/tickets/ticketLabels";
import { getApiBase } from "@/lib/api-base";
import { showToast } from "@/lib/toast";
import { clearVisoHelpPortalAgentBrowserData } from "@/lib/visohelp-portal-storage";
import {
  clearRequesterAccess,
  isRequesterTokenError,
  portalAuthParams,
  portalAuthHeaders,
  readApiError,
  requestRequesterAccess,
  saveRequesterAccess,
  type PortalAuth,
  type StoredRequesterAccess,
} from "@/lib/portal-access";
import { unwrapPaged } from "@/lib/pagination";
import { matchesSearch } from "@/lib/text-search";
import { ticketProtocol, type WithProtocol } from "@/lib/ticket-protocol";
import { CheckCircle2, Search, UserPlus, Users } from "lucide-react";

type ClientInfo = { id: string; name: string; publicCode: string };

type PublicMyTicketItem = WithProtocol & {
  id: string;
  title: string;
  status: string;
  createdAt: string;
  updatedAt: string;
};

type PublicTicketComment = {
  id: string;
  body: string;
  isFromClient: boolean;
  authorName: string;
  createdAt: string;
};

type PublicTicketDetail = WithProtocol & {
  id: string;
  title: string;
  clientProvidedDescription: string | null;
  status: string;
  priority: string;
  requesterName: string | null;
  createdAt: string;
  updatedAt: string;
  comments: PublicTicketComment[];
};

/**
 * Computador compartilhado: NADA de identificação da última pessoa fica
 * salvo no navegador. A cada chamado a pessoa se identifica de novo
 * (escolhe o nome na lista da empresa ou informa nome+e-mail novos) e,
 * ao concluir, a identificação é limpa para a próxima pessoa.
 * As chaves legadas de perfil/e-mail/primeiro-chamado são apagadas.
 */
const AGENT_SESSION_KEY = "visohelp_public_agent_session";

function legacyPersonKeys(publicCode: string): string[] {
  const code = publicCode.trim().toUpperCase();
  return [
    `visohelp_public_profile_${code}`,
    `visohelp_public_email_${code}`,
    `visohelp_public_first_ticket_${code}`,
    `visohelp_public_agent_${code}`,
  ];
}

function purgeLegacyPersonData(publicCode: string) {
  try {
    for (const key of legacyPersonKeys(publicCode)) {
      localStorage.removeItem(key);
      sessionStorage.removeItem(key);
    }
  } catch {
    /* ignore */
  }
}

function clearPortalStorageForCode(publicCode: string) {
  purgeLegacyPersonData(publicCode);
  try {
    clearRequesterAccess(publicCode);
  } catch {
    /* ignore */
  }
}

type PublicEmployee = {
  id: string;
  name: string;
  department: string | null;
  role: string | null;
  email: string | null;
};

type Confirmation = {
  ticketId: string;
  protocol: string | null;
  title: string;
};

export function AbrirChamadoClient() {
  const router = useRouter();
  const searchParams = useSearchParams();
  const keyFromUrl = searchParams.get("key")?.trim() ?? "";
  const agentKeyFromUrl = searchParams.get("agentKey")?.trim() ?? "";
  const resetFromUrl = searchParams.get("reset")?.trim().toLowerCase() ?? "";
  const purgeFromUrl = searchParams.get("purge")?.trim().toLowerCase() ?? "";
  const tabFromUrl = searchParams.get("tab")?.toLowerCase();

  const [tab, setTab] = useState<"novo" | "meus">(
    tabFromUrl === "meus" ? "meus" : "novo"
  );

  const [publicCode, setPublicCode] = useState(keyFromUrl.toUpperCase());
  const [codeInput, setCodeInput] = useState("");
  const [clientInfo, setClientInfo] = useState<ClientInfo | null>(null);
  const [loadingClient, setLoadingClient] = useState(false);
  /** invalid = código não reconhecido; unavailable = API fora (não é culpa do código). */
  const [clientState, setClientState] = useState<
    "idle" | "loading" | "ok" | "invalid" | "unavailable"
  >("idle");
  const [agentKeySession, setAgentKeySession] = useState("");
  const [title, setTitle] = useState("");
  const [message, setMessage] = useState("");
  const [requesterName, setRequesterName] = useState("");
  const [requesterEmail, setRequesterEmail] = useState("");
  const [requesterPhone, setRequesterPhone] = useState("");
  const [requesterDepartment, setRequesterDepartment] = useState("");
  const [requesterRole, setRequesterRole] = useState("");
  const [submitting, setSubmitting] = useState(false);
  // Identificação por chamado (PC compartilhado): lista da empresa ou pessoa nova.
  const [employees, setEmployees] = useState<PublicEmployee[] | null>(null);
  const [employeesUnavailable, setEmployeesUnavailable] = useState(false);
  const [identityMode, setIdentityMode] = useState<"list" | "new">("new");
  const [selectedEmployeeId, setSelectedEmployeeId] = useState("");
  const [employeeSearch, setEmployeeSearch] = useState("");
  const [confirmation, setConfirmation] = useState<Confirmation | null>(null);
  const [reopenBusy, setReopenBusy] = useState(false);
  const [reopenError, setReopenError] = useState<string | null>(null);
  const employeesLoadedRef = useRef(false);

  const [access, setAccess] = useState<StoredRequesterAccess | null>(null);
  const [accessEmail, setAccessEmail] = useState("");
  const [accessCode, setAccessCode] = useState("");
  const [accessStep, setAccessStep] = useState<"email" | "code">("email");
  const [accessBusy, setAccessBusy] = useState(false);
  const [accessMessage, setAccessMessage] = useState<string | null>(null);
  const [accessError, setAccessError] = useState<string | null>(null);
  const [showAccessPanel, setShowAccessPanel] = useState(false);
  const [myTickets, setMyTickets] = useState<PublicMyTicketItem[] | null>(null);
  const [myTicketsTotal, setMyTicketsTotal] = useState(0);
  const [myTicketsPage, setMyTicketsPage] = useState(1);
  const [myTicketsError, setMyTicketsError] = useState<string | null>(null);
  const [myTicketsLoading, setMyTicketsLoading] = useState(false);
  const [selectedTicketId, setSelectedTicketId] = useState<string | null>(null);
  const [detail, setDetail] = useState<PublicTicketDetail | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [replyBody, setReplyBody] = useState("");
  const [replySending, setReplySending] = useState(false);

  const loadClient = useCallback(async (code: string) => {
    const c = code.trim().toUpperCase();
    if (c.length < 3) {
      setClientInfo(null);
      setClientState("idle");
      return;
    }
    setLoadingClient(true);
    setClientState("loading");
    try {
      const res = await fetch(
        `${getApiBase()}/api/v1/public/client-by-code?code=${encodeURIComponent(c)}`,
        { method: "GET", cache: "no-store" },
      );
      if (res.status === 404 || res.status === 400) {
        setClientInfo(null);
        setClientState("invalid");
        return;
      }
      if (!res.ok) {
        setClientInfo(null);
        setClientState("unavailable");
        return;
      }
      setClientInfo((await res.json()) as ClientInfo);
      setClientState("ok");
    } catch {
      setClientInfo(null);
      setClientState("unavailable");
    } finally {
      setLoadingClient(false);
    }
  }, []);

  /** Lista de funcionários da empresa p/ escolher quem está abrindo.
   * Contrato: GET /public/employees?code= (docs/frontend-contratos-api.md).
   * Sem o endpoint, cai no formulário de pessoa nova — sem travar. */
  const loadEmployees = useCallback(async (code: string) => {
    const c = code.trim().toUpperCase();
    if (c.length < 3) return;
    try {
      const res = await fetch(
        `${getApiBase()}/api/v1/public/employees?code=${encodeURIComponent(c)}`,
        { method: "GET", cache: "no-store" },
      );
      if (!res.ok) {
        setEmployees(null);
        setEmployeesUnavailable(true);
        setIdentityMode("new");
        return;
      }
      const data = (await res.json()) as unknown;
      const list = Array.isArray(data)
        ? data
        : data && typeof data === "object" && Array.isArray((data as { items?: unknown }).items)
          ? (data as { items: unknown[] }).items
          : [];
      const normalized = list
        .map((item) => {
          if (!item || typeof item !== "object") return null;
          const e = item as Record<string, unknown>;
          const name = typeof e.name === "string" ? e.name.trim() : "";
          const id = typeof e.id === "string" ? e.id : "";
          if (!name || !id) return null;
          return {
            id,
            name,
            department: typeof e.department === "string" ? e.department : null,
            role: typeof e.role === "string" ? e.role : null,
            email: typeof e.email === "string" ? e.email : null,
          } satisfies PublicEmployee;
        })
        .filter((e): e is PublicEmployee => e !== null)
        .sort((a, b) => a.name.localeCompare(b.name, "pt-BR"));
      setEmployees(normalized);
      setEmployeesUnavailable(false);
      // Só escolhe a lista na primeira carga: não troca o modo debaixo
      // de quem já começou a preencher como pessoa nova.
      if (!employeesLoadedRef.current) {
        employeesLoadedRef.current = true;
        setIdentityMode(normalized.length > 0 ? "list" : "new");
      }
    } catch {
      setEmployees(null);
      setEmployeesUnavailable(true);
      setIdentityMode("new");
    }
  }, []);

  useEffect(() => {
    if (keyFromUrl) setPublicCode(keyFromUrl.toUpperCase());
  }, [keyFromUrl]);

  useEffect(() => {
    const t = window.setTimeout(() => void loadClient(publicCode), 300);
    return () => window.clearTimeout(t);
  }, [publicCode, loadClient]);

  useEffect(() => {
    if (clientState === "ok") void loadEmployees(publicCode);
  }, [clientState, publicCode, loadEmployees]);

  // Apaga qualquer identificação legada salva neste navegador.
  useEffect(() => {
    if (publicCode.trim().length >= 3) purgeLegacyPersonData(publicCode);
  }, [publicCode]);

  /**
   * agentKey vem no atalho do agente: guarda só na sessão da aba e tira
   * da URL (histórico/print não carregam a credencial do dispositivo).
   */
  useEffect(() => {
    try {
      const fromUrl = agentKeyFromUrl.trim();
      if (fromUrl) {
        sessionStorage.setItem(AGENT_SESSION_KEY, fromUrl);
        setAgentKeySession(fromUrl);
        const u = new URL(window.location.href);
        u.searchParams.delete("agentKey");
        router.replace(u.pathname + u.search + u.hash);
      } else {
        setAgentKeySession(sessionStorage.getItem(AGENT_SESSION_KEY) ?? "");
      }
    } catch {
      /* ignore */
    }
    // Só na abertura da página.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    if (tabFromUrl === "meus") setTab("meus");
    if (tabFromUrl === "novo") setTab("novo");
  }, [tabFromUrl]);

  /** Limpa a identificação da pessoa (formulário + acesso), p/ a próxima. */
  const clearIdentification = useCallback(() => {
    const code = publicCode.trim().toUpperCase();
    if (code) clearPortalStorageForCode(code);
    setRequesterName("");
    setRequesterEmail("");
    setRequesterPhone("");
    setRequesterDepartment("");
    setRequesterRole("");
    setSelectedEmployeeId("");
    setEmployeeSearch("");
    setIdentityMode(employees && employees.length > 0 ? "list" : "new");
    setAccess(null);
    setAccessEmail("");
    setAccessCode("");
    setAccessStep("email");
    setAccessMessage(null);
    setAccessError(null);
    setShowAccessPanel(false);
    setMyTickets(null);
    setMyTicketsError(null);
    setSelectedTicketId(null);
    setDetail(null);
    setReplyBody("");
  }, [publicCode, employees]);

  /** ?purge=1 / ?reset=1: limpa tudo do portal neste navegador. */
  useEffect(() => {
    const purge = purgeFromUrl === "1" || purgeFromUrl === "true";
    const reset = resetFromUrl === "1" || resetFromUrl === "true";
    if (!purge && !reset) return;
    try {
      if (purge) clearVisoHelpPortalAgentBrowserData();
      sessionStorage.removeItem(AGENT_SESSION_KEY);
      setAgentKeySession("");
      clearIdentification();
      setTitle("");
      setMessage("");
      setConfirmation(null);
      const u = new URL(window.location.href);
      u.searchParams.delete("purge");
      u.searchParams.delete("reset");
      router.replace(u.pathname + u.search + u.hash);
    } catch {
      /* ignore */
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [purgeFromUrl, resetFromUrl]);

  // Sem restaurar acesso da pessoa anterior: token de solicitante de uma
  // sessão passada é descartado ao abrir o portal (PC compartilhado).
  useEffect(() => {
    const code = publicCode.trim().toUpperCase();
    if (code.length >= 3) clearRequesterAccess(code);
  }, [publicCode]);

  const agentKey = agentKeySession;
  const selectedEmployee =
    employees?.find((e) => e.id === selectedEmployeeId) ?? null;
  const filteredEmployees = (employees ?? []).filter((e) =>
    matchesSearch(employeeSearch, e.name, e.department, e.role),
  );
  const portalAuth: PortalAuth = {
    agentKey,
    requesterToken: access?.token ?? null,
  };
  const canListTickets = Boolean(agentKey || access);

  /** Codigo vencido/invalido: derruba o acesso e volta ao passo do e-mail. */
  const expireAccess = useCallback(
    (message: string) => {
      const code = publicCode.trim().toUpperCase();
      if (code) clearRequesterAccess(code);
      setAccess(null);
      setAccessCode("");
      setAccessStep("email");
      setAccessMessage(null);
      setAccessError(message);
      setShowAccessPanel(true);
      setMyTickets(null);
      setSelectedTicketId(null);
      setDetail(null);
    },
    [publicCode],
  );

  const fetchMyTickets = useCallback(
    async (
      page = 1,
      authOverride?: PortalAuth,
    ): Promise<boolean> => {
      const code = publicCode.trim().toUpperCase();
      const auth = authOverride ?? portalAuth;
      if (!code || (!auth.agentKey && !auth.requesterToken)) return false;
      setMyTicketsLoading(true);
      if (page === 1) setMyTicketsError(null);
      try {
        const params = portalAuthParams(code);
        params.set("page", String(page));
        params.set("pageSize", "20");
        const res = await fetch(
          `${getApiBase()}/api/v1/public/my-tickets?${params.toString()}`,
          { method: "GET", cache: "no-store", headers: portalAuthHeaders(auth) },
        );
        if (!res.ok) {
          const err = await readApiError(
            res,
            "Não foi possível carregar os chamados.",
          );
          if (auth.requesterToken && !auth.agentKey && isRequesterTokenError(err)) {
            expireAccess(
              "Seu código de acesso expirou ou não confere. Peça um novo pelo e-mail.",
            );
          } else {
            setMyTicketsError(err);
          }
          return false;
        }
        const paged = unwrapPaged<PublicMyTicketItem>(await res.json());
        setMyTicketsTotal(paged.total);
        setMyTicketsPage(paged.page);
        setMyTickets((prev) =>
          page > 1 && prev ? [...prev, ...paged.items] : paged.items,
        );
        return true;
      } catch {
        setMyTicketsError(
          "Não foi possível conectar. Confira sua conexão e tente de novo.",
        );
        return false;
      } finally {
        setMyTicketsLoading(false);
      }
    },
    // portalAuth e derivado de agentKey/access; deps explicitas abaixo.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [publicCode, agentKey, access, expireAccess],
  );

  const fetchDetail = useCallback(
    async (ticketId: string) => {
      const code = publicCode.trim().toUpperCase();
      if (!code || !canListTickets) return;
      setDetailLoading(true);
      setDetail(null);
      try {
        const params = portalAuthParams(code);
        const res = await fetch(
          `${getApiBase()}/api/v1/public/tickets/${ticketId}?${params.toString()}`,
          {
            method: "GET",
            cache: "no-store",
            headers: portalAuthHeaders(portalAuth),
          },
        );
        if (res.status === 404) {
          showToast({ title: "Chamado não encontrado.", variant: "error" });
          setSelectedTicketId(null);
          return;
        }
        if (!res.ok) {
          const err = await readApiError(
            res,
            "Não foi possível carregar o chamado.",
          );
          if (access && !agentKey && isRequesterTokenError(err)) {
            expireAccess(
              "Seu código de acesso expirou ou não confere. Peça um novo pelo e-mail.",
            );
          } else {
            showToast({ title: err, variant: "error" });
          }
          return;
        }
        setDetail((await res.json()) as PublicTicketDetail);
      } catch {
        showToast({
          title: "Não foi possível conectar. Confira sua conexão e tente de novo.",
          variant: "error",
        });
      } finally {
        setDetailLoading(false);
      }
    },
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [publicCode, agentKey, access, canListTickets, expireAccess],
  );

  useEffect(() => {
    if (!selectedTicketId) {
      setDetail(null);
      setReplyBody("");
      return;
    }
    void fetchDetail(selectedTicketId);
  }, [selectedTicketId, fetchDetail]);

  useEffect(() => {
    if (tab !== "meus" || !clientInfo || selectedTicketId) return;
    if (!canListTickets || myTickets !== null || myTicketsError) return;
    void fetchMyTickets(1);
  }, [
    tab,
    clientInfo,
    selectedTicketId,
    canListTickets,
    myTickets,
    myTicketsError,
    fetchMyTickets,
  ]);

  async function requestAccessCode(e: React.FormEvent) {
    e.preventDefault();
    const code = publicCode.trim().toUpperCase();
    const email = accessEmail.trim();
    if (!code || !email.includes("@")) {
      setAccessError("Informe o e-mail usado nos seus chamados.");
      return;
    }
    setAccessBusy(true);
    setAccessError(null);
    setAccessMessage(null);
    try {
      const result = await requestRequesterAccess(code, email);
      if (!result.ok) {
        setAccessError(result.message);
        return;
      }
      // Resposta generica de proposito: nao revela se o e-mail existe.
      setAccessMessage(
        "Se esse e-mail estiver cadastrado neste cliente, enviamos um código de acesso para ele (vale 24 horas). Confira a caixa de entrada e o spam.",
      );
      setAccessStep("code");
      if (result.devToken) {
        // So em ambiente de desenvolvimento o backend devolve o codigo.
        setAccessCode(result.devToken);
        setAccessMessage(
          "Ambiente de desenvolvimento: código preenchido automaticamente abaixo.",
        );
      }
    } finally {
      setAccessBusy(false);
    }
  }

  async function enterWithAccessCode(e: React.FormEvent) {
    e.preventDefault();
    const code = publicCode.trim().toUpperCase();
    const token = accessCode.trim();
    if (!code || !token) {
      setAccessError("Cole o código recebido por e-mail.");
      return;
    }
    setAccessBusy(true);
    setAccessError(null);
    try {
      const ok = await fetchMyTickets(1, {
        agentKey: "",
        requesterToken: token,
      });
      if (!ok) {
        // fetchMyTickets ja tratou expiracao; se sobrou erro de lista, e o codigo.
        setAccessError((prev) =>
          prev ??
          "Código inválido ou expirado. Confira o código ou peça um novo pelo e-mail.",
        );
        setMyTicketsError(null);
        setAccessStep("code");
        setShowAccessPanel(true);
        return;
      }
      setAccess(saveRequesterAccess(code, token, accessEmail));
      if (agentKey) void fetchMyTickets(1, { agentKey, requesterToken: token });
      setAccessCode("");
      setAccessMessage(null);
      setShowAccessPanel(false);
      showToast({ title: "Acesso liberado aos seus chamados.", variant: "success" });
    } finally {
      setAccessBusy(false);
    }
  }

  /** Sai e limpa a identificação para a próxima pessoa do PC. */
  function signOutRequester() {
    clearIdentification();
    setConfirmation(null);
  }

  /** Reabrir pelo portal (contrato em docs/frontend-contratos-api.md). */
  async function reopenPortalTicket() {
    if (!selectedTicketId) return;
    setReopenBusy(true);
    setReopenError(null);
    try {
      const res = await fetch(
        `${getApiBase()}/api/v1/public/tickets/${selectedTicketId}/reopen`,
        {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            publicCode: publicCode.trim().toUpperCase(),
            agentKey: agentKey || null,
            requesterToken: access?.token ?? null,
          }),
        },
      );
      if (!res.ok) {
        const err = await readApiError(res, "Não foi possível reabrir o chamado agora.");
        setReopenError(err);
        showToast({ title: err, variant: "error" });
        return;
      }
      showToast({ title: "Chamado reaberto.", variant: "success" });
      await fetchDetail(selectedTicketId);
      void fetchMyTickets(1);
    } catch {
      const err = "Não foi possível conectar. Confira sua conexão e tente de novo.";
      setReopenError(err);
      showToast({ title: err, variant: "error" });
    } finally {
      setReopenBusy(false);
    }
  }

  async function sendReply(e: React.FormEvent) {
    e.preventDefault();
    if (!selectedTicketId || !detail) return;
    if (isTerminalStatus(detail.status)) return;
    const text = replyBody.trim();
    if (!text) {
      showToast({ title: "Escreva uma mensagem.", variant: "error" });
      return;
    }
    if (!canListTickets) {
      showToast({
        title:
          "Use o atalho VisoHelp neste PC ou peça o código de acesso pelo seu e-mail.",
        variant: "error",
      });
      return;
    }
    setReplySending(true);
    try {
      const code = publicCode.trim().toUpperCase();
      const res = await fetch(
        `${getApiBase()}/api/v1/public/tickets/${selectedTicketId}/comments`,
        {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            publicCode: code,
            body: text,
            agentKey: agentKey || null,
            requesterToken: access?.token ?? null,
          }),
        },
      );
      if (!res.ok) {
        const err = await readApiError(
          res,
          "Não foi possível enviar a resposta.",
        );
        if (access && !agentKey && isRequesterTokenError(err)) {
          expireAccess(
            "Seu código de acesso expirou ou não confere. Peça um novo pelo e-mail para responder.",
          );
        } else {
          showToast({ title: err, variant: "error" });
        }
        return;
      }
      setReplyBody("");
      showToast({ title: "Mensagem enviada.", variant: "success" });
      await fetchDetail(selectedTicketId);
      void fetchMyTickets(1);
    } catch {
      showToast({
        title: "Não foi possível conectar. Confira sua conexão e tente de novo.",
        variant: "error",
      });
    } finally {
      setReplySending(false);
    }
  }

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    const code = publicCode.trim().toUpperCase();
    if (!code || !title.trim()) {
      showToast({ title: "Preencha o título.", variant: "error" });
      return;
    }
    // Quem está abrindo, neste chamado: pessoa da lista ou pessoa nova.
    const person =
      identityMode === "list" && selectedEmployee
        ? {
            name: selectedEmployee.name,
            email: requesterEmail.trim() || selectedEmployee.email || "",
            phone: requesterPhone.trim(),
            department: selectedEmployee.department ?? "",
            role: selectedEmployee.role ?? "",
            employeeId: selectedEmployee.id as string | null,
          }
        : {
            name: requesterName.trim(),
            email: requesterEmail.trim(),
            phone: requesterPhone.trim(),
            department: requesterDepartment.trim(),
            role: requesterRole.trim(),
            employeeId: null as string | null,
          };
    if (identityMode === "list" && !selectedEmployee) {
      showToast({
        title: "Escolha seu nome na lista ou toque em \u201csou novo por aqui\u201d.",
        variant: "error",
      });
      return;
    }
    if (!person.name || !person.email) {
      showToast({
        title: "Preencha nome e e-mail de quem está abrindo o chamado.",
        variant: "error",
      });
      return;
    }
    if (!person.email.includes("@")) {
      showToast({ title: "E-mail inválido.", variant: "error" });
      return;
    }
    if (!message.trim()) {
      showToast({
        title: "Preencha a mensagem com o relato do problema.",
        variant: "error",
      });
      return;
    }
    setSubmitting(true);
    try {
      const body: Record<string, unknown> = {
        publicCode: code,
        title: title.trim(),
        clientMessage: message.trim(),
        requesterName: person.name,
        requesterEmail: person.email,
        requesterPhone: person.phone || null,
        requesterDepartment: person.department || null,
        requesterRole: person.role || null,
        // Funcionário escolhido na lista (backend resolve o cadastro);
        // pessoa nova é cadastrada na hora pelo próprio backend.
        requesterEmployeeId: person.employeeId,
      };
      if (agentKey) body.agentKey = agentKey;

      const res = await fetch(`${getApiBase()}/api/v1/public/tickets`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(body),
      });
      const json = (await res.json().catch(() => ({}))) as Record<string, unknown>;
      if (!res.ok) {
        const err =
          typeof json.error === "string" && json.error
            ? json.error
            : "Não foi possível abrir o chamado.";
        showToast({ title: err, variant: "error" });
        return;
      }
      const ticketId = typeof json.id === "string" ? json.id : "";
      const submittedTitle = title.trim();
      const submittedEmail = person.email;
      // Confirmação sem nome/e-mail; identificação limpa já aqui, para a
      // próxima pessoa não ver (nem reaproveitar) quem abriu este chamado.
      setConfirmation({
        ticketId,
        protocol: ticketProtocol(json as WithProtocol),
        title: submittedTitle,
      });
      setTitle("");
      setMessage("");
      clearIdentification();
      // Só em memória, para o botão "acompanhar" pedir o código sem redigitar.
      setAccessEmail(submittedEmail);
      showToast({ title: "Chamado registrado com sucesso.", variant: "success" });
    } catch {
      showToast({
        title: "Não foi possível conectar. Confira sua conexão e tente de novo.",
        variant: "error",
      });
    } finally {
      setSubmitting(false);
    }
  }

  function applyCompanyCode(e: React.FormEvent) {
    e.preventDefault();
    const code = codeInput.trim().toUpperCase();
    if (code.length < 3) {
      showToast({ title: "Informe o código da empresa.", variant: "error" });
      return;
    }
    setPublicCode(code);
    const u = new URL(window.location.href);
    u.searchParams.set("key", code);
    u.searchParams.delete("agentKey");
    router.replace(u.pathname + u.search + u.hash);
  }

  const companyCodeForm = (
    <form onSubmit={applyCompanyCode} className="space-y-3">
      <div>
        <label
          className="mb-1 block text-xs font-medium uppercase text-muted"
          htmlFor="portal-codigo-empresa"
        >
          Código da empresa
        </label>
        <input
          id="portal-codigo-empresa"
          className="min-h-11 w-full rounded-xl border border-border bg-surface px-3 py-2 font-mono text-sm uppercase text-foreground outline-none ring-primary focus:ring-2"
          value={codeInput}
          onChange={(e) => setCodeInput(e.target.value.toUpperCase())}
          maxLength={20}
          autoComplete="off"
          placeholder="Ex.: AB12CD34EF"
        />
        <p className="mt-1 text-xs text-muted">
          É o código que a equipe de suporte passou para a sua empresa — ou abra
          pelo atalho <strong>VisoHelp Abrir chamado</strong> na área de trabalho.
        </p>
      </div>
      <button
        type="submit"
        className="w-full rounded-xl bg-primary px-4 py-2.5 text-sm font-semibold text-on-primary shadow-sm transition hover:bg-primary-hover"
      >
        Continuar
      </button>
    </form>
  );

  if (!publicCode) {
    return (
      <div className="mx-auto flex min-h-[60vh] max-w-lg flex-col justify-center px-4 py-10">
        <h2 className="vh-display mb-1 text-2xl text-foreground">Abrir chamado</h2>
        <p className="mb-5 text-sm text-muted">
          Informe o código da sua empresa para começar. Não é necessário login.
        </p>
        {companyCodeForm}
      </div>
    );
  }

  const inputClass =
    "min-h-11 w-full rounded-xl border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2";
  const labelClass =
    "mb-1 block text-xs font-medium uppercase tracking-wide text-muted";

  return (
    <div className="mx-auto flex min-h-[60vh] max-w-lg flex-col justify-center px-4 py-10">
      <h2 className="vh-display mb-1 text-2xl text-foreground">Abrir chamado</h2>
      <p className="mb-4 text-sm text-muted">
        Diga quem você é neste chamado e conte o problema. Nada fica salvo neste
        computador para a próxima pessoa.
      </p>

      <div className="mb-6 flex gap-2 rounded-xl border border-border bg-surface p-1">
        <button
          type="button"
          onClick={() => setTab("novo")}
          aria-pressed={tab === "novo"}
          className={`min-h-10 flex-1 rounded-lg px-3 py-2 text-sm font-semibold transition ${
            tab === "novo"
              ? "bg-primary text-on-primary shadow-sm"
              : "text-muted hover:bg-background"
          }`}
        >
          Novo chamado
        </button>
        <button
          type="button"
          onClick={() => setTab("meus")}
          aria-pressed={tab === "meus"}
          className={`min-h-10 flex-1 rounded-lg px-3 py-2 text-sm font-semibold transition ${
            tab === "meus"
              ? "bg-primary text-on-primary shadow-sm"
              : "text-muted hover:bg-background"
          }`}
        >
          Meus chamados
        </button>
      </div>

      {tab === "novo" && confirmation && (
        <section
          aria-label="Chamado registrado"
          className="vh-card space-y-4 rounded-3xl p-6 text-center"
          role="status"
        >
          <CheckCircle2 className="mx-auto h-12 w-12 text-success" aria-hidden />
          <div>
            <h3 className="vh-display text-xl text-foreground">
              Chamado registrado!
            </h3>
            <p className="mt-1 text-sm text-muted">{confirmation.title}</p>
          </div>
          <div className="rounded-2xl bg-background/80 px-4 py-3">
            <p className="text-xs font-semibold uppercase tracking-wide text-muted">
              {confirmation.protocol ? "Protocolo" : "Referência do chamado"}
            </p>
            <p className="vh-display mt-0.5 text-3xl text-primary">
              {confirmation.protocol ??
                `#${confirmation.ticketId.slice(0, 8).toUpperCase()}`}
            </p>
            <p className="mt-1 text-xs text-muted">
              Guarde este número para falar com o suporte. As respostas chegam
              no seu e-mail.
            </p>
          </div>
          <div className="grid gap-2">
            <button
              type="button"
              onClick={() => {
                setConfirmation(null);
                setTab("meus");
                if (!agentKey && !access) {
                  setAccessStep("email");
                  setShowAccessPanel(true);
                  setAccessMessage(
                    "Para acompanhar aqui, peça o código de acesso: ele vai para o seu e-mail.",
                  );
                }
              }}
              className="min-h-11 rounded-xl bg-primary px-4 py-2.5 text-sm font-bold text-on-primary shadow-sm transition hover:bg-primary-hover"
            >
              Acompanhar meu chamado
            </button>
            <button
              type="button"
              onClick={() => {
                setConfirmation(null);
                clearIdentification();
              }}
              className="min-h-11 rounded-xl border border-border bg-surface px-4 py-2.5 text-sm font-semibold text-foreground transition hover:bg-background"
            >
              Abrir outro chamado
            </button>
            <button
              type="button"
              onClick={() => {
                setConfirmation(null);
                clearIdentification();
                setTab("novo");
              }}
              className="min-h-11 rounded-xl px-4 py-2.5 text-sm font-semibold text-primary transition hover:bg-primary/10"
            >
              Concluir e limpar para a próxima pessoa
            </button>
          </div>
        </section>
      )}

      {tab === "novo" && !confirmation && (
        <form onSubmit={onSubmit} className="space-y-4">
          {loadingClient && (
            <p className="text-xs text-muted">Verificando empresa…</p>
          )}
          {clientState === "invalid" && (
            <div className="space-y-3 rounded-2xl border border-danger/40 bg-danger/10 p-4" role="alert">
              <p className="text-sm text-danger">
                Não reconhecemos o código da empresa. Confira o código e tente de novo.
              </p>
              {companyCodeForm}
            </div>
          )}
          {clientState === "unavailable" && (
            <div className="space-y-3 rounded-2xl border border-warning/40 bg-warning/10 p-4" role="alert">
              <p className="text-sm text-foreground">
                Não foi possível conectar agora — isso não quer dizer que o
                código esteja errado. Confira a conexão e tente de novo.
              </p>
              <button
                type="button"
                onClick={() => void loadClient(publicCode)}
                className="min-h-10 rounded-lg border border-border bg-surface px-4 py-2 text-sm font-semibold text-foreground hover:bg-background"
              >
                Tentar de novo
              </button>
            </div>
          )}
          {clientInfo && (
            <div className="rounded-xl border border-border bg-surface px-3 py-2 text-sm">
              <span className="text-xs uppercase text-muted">Empresa</span>
              <p className="font-semibold text-primary">{clientInfo.name}</p>
            </div>
          )}

          <fieldset className="space-y-3 rounded-2xl border border-border bg-surface p-4">
            <legend className="flex items-center gap-2 px-1 text-sm font-bold text-foreground">
              <Users className="h-4 w-4 text-primary" aria-hidden />
              Quem está abrindo?
            </legend>

            {employees && employees.length > 0 ? (
              <div className="grid grid-cols-2 gap-2" role="tablist" aria-label="Identificação">
                <button
                  type="button"
                  role="tab"
                  aria-selected={identityMode === "list"}
                  onClick={() => setIdentityMode("list")}
                  className={`flex min-h-11 items-center justify-center gap-2 rounded-xl border px-3 py-2 text-sm font-semibold transition ${
                    identityMode === "list"
                      ? "border-primary bg-primary text-on-primary shadow-sm"
                      : "border-border bg-background text-foreground hover:border-primary/50"
                  }`}
                >
                  <Users className="h-4 w-4" aria-hidden />
                  Já trabalho aqui
                </button>
                <button
                  type="button"
                  role="tab"
                  aria-selected={identityMode === "new"}
                  onClick={() => setIdentityMode("new")}
                  className={`flex min-h-11 items-center justify-center gap-2 rounded-xl border px-3 py-2 text-sm font-semibold transition ${
                    identityMode === "new"
                      ? "border-primary bg-primary text-on-primary shadow-sm"
                      : "border-border bg-background text-foreground hover:border-primary/50"
                  }`}
                >
                  <UserPlus className="h-4 w-4" aria-hidden />
                  Sou novo por aqui
                </button>
              </div>
            ) : employeesUnavailable && clientInfo ? (
              <p className="text-xs text-muted">
                Informe seu nome e e-mail — o cadastro é criado na hora e fica
                guardado no sistema, não neste computador.
              </p>
            ) : null}

            {identityMode === "list" && employees && employees.length > 0 ? (
              <div className="space-y-3">
                <div className="relative">
                  <Search
                    className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted"
                    aria-hidden
                  />
                  <input
                    type="search"
                    aria-label="Buscar seu nome"
                    className={`${inputClass} pl-9`}
                    value={employeeSearch}
                    onChange={(e) => setEmployeeSearch(e.target.value)}
                    placeholder="Buscar seu nome…"
                    autoComplete="off"
                  />
                </div>
                <ul className="max-h-56 space-y-1.5 overflow-y-auto pr-1" aria-label="Funcionários da empresa">
                  {filteredEmployees.map((employee) => {
                    const selected = selectedEmployeeId === employee.id;
                    return (
                      <li key={employee.id}>
                        <button
                          type="button"
                          aria-pressed={selected}
                          onClick={() => {
                            setSelectedEmployeeId(employee.id);
                            setRequesterEmail(employee.email ?? "");
                          }}
                          className={`flex min-h-11 w-full items-center gap-3 rounded-xl border px-3 py-2 text-left transition ${
                            selected
                              ? "border-primary bg-primary/10 shadow-sm"
                              : "border-border bg-background hover:border-primary/50"
                          }`}
                        >
                          <span
                            className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-gradient-to-br from-teal-600 to-teal-800 text-xs font-bold text-white"
                            aria-hidden
                          >
                            {employee.name
                              .split(/\s+/)
                              .slice(0, 2)
                              .map((part) => part[0])
                              .join("")
                              .toUpperCase()}
                          </span>
                          <span className="min-w-0 flex-1">
                            <span className="block truncate text-sm font-semibold text-foreground">
                              {employee.name}
                            </span>
                            {employee.department || employee.role ? (
                              <span className="block truncate text-xs text-muted">
                                {[employee.department, employee.role]
                                  .filter(Boolean)
                                  .join(" · ")}
                              </span>
                            ) : null}
                          </span>
                          {selected ? (
                            <CheckCircle2 className="h-5 w-5 shrink-0 text-primary" aria-hidden />
                          ) : null}
                        </button>
                      </li>
                    );
                  })}
                  {filteredEmployees.length === 0 ? (
                    <li className="px-1 py-2 text-sm text-muted">
                      Nenhum nome encontrado. Confira a busca ou toque em
                      &quot;Sou novo por aqui&quot;.
                    </li>
                  ) : null}
                </ul>
                {selectedEmployee ? (
                  <div>
                    <label className={labelClass} htmlFor="portal-email-confirm">
                      Confirme seu e-mail (as respostas chegam nele)
                    </label>
                    <input
                      type="email"
                      className={inputClass}
                      id="portal-email-confirm"
                      value={requesterEmail}
                      onChange={(e) => setRequesterEmail(e.target.value)}
                      required
                      maxLength={200}
                      autoComplete="email"
                      placeholder="voce@empresa.com.br"
                    />
                  </div>
                ) : null}
              </div>
            ) : (
              <div className="space-y-3">
                <div>
                  <label className={labelClass} htmlFor="portal-nome">
                    Nome completo
                  </label>
                  <input
                    className={inputClass}
                    id="portal-nome"
                    value={requesterName}
                    onChange={(e) => setRequesterName(e.target.value)}
                    required={identityMode === "new"}
                    maxLength={200}
                    autoComplete="name"
                    placeholder="Seu nome"
                  />
                </div>
                <div>
                  <label className={labelClass} htmlFor="portal-email">
                    E-mail (as respostas chegam nele)
                  </label>
                  <input
                    type="email"
                    className={inputClass}
                    id="portal-email"
                    value={requesterEmail}
                    onChange={(e) => setRequesterEmail(e.target.value)}
                    required={identityMode === "new"}
                    maxLength={200}
                    autoComplete="email"
                    placeholder="voce@empresa.com.br"
                  />
                </div>
                <div className="grid gap-3 sm:grid-cols-3">
                  <div>
                    <label className={labelClass} htmlFor="portal-telefone">
                      Telefone
                    </label>
                    <input
                      type="tel"
                      className={inputClass}
                      id="portal-telefone"
                      value={requesterPhone}
                      onChange={(e) => setRequesterPhone(e.target.value)}
                      maxLength={50}
                      autoComplete="tel"
                      placeholder="Opcional"
                    />
                  </div>
                  <div>
                    <label className={labelClass} htmlFor="portal-setor">
                      Setor
                    </label>
                    <input
                      className={inputClass}
                      id="portal-setor"
                      value={requesterDepartment}
                      onChange={(e) => setRequesterDepartment(e.target.value)}
                      maxLength={120}
                      placeholder="Opcional"
                    />
                  </div>
                  <div>
                    <label className={labelClass} htmlFor="portal-cargo">
                      Cargo
                    </label>
                    <input
                      className={inputClass}
                      id="portal-cargo"
                      value={requesterRole}
                      onChange={(e) => setRequesterRole(e.target.value)}
                      maxLength={120}
                      placeholder="Opcional"
                    />
                  </div>
                </div>
              </div>
            )}
          </fieldset>

          <div>
            <label className={labelClass} htmlFor="portal-titulo">
              Título
            </label>
            <input
              className={inputClass}
              id="portal-titulo"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              required
              maxLength={200}
              placeholder="Resumo do problema"
            />
          </div>
          <div>
            <label className={labelClass} htmlFor="portal-mensagem">
              Mensagem
            </label>
            <textarea
              className="min-h-[120px] w-full rounded-xl border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
              id="portal-mensagem"
              value={message}
              onChange={(e) => setMessage(e.target.value)}
              required
              maxLength={4000}
              placeholder="Detalhes, horário, equipamento…"
            />
          </div>
          <button
            type="submit"
            disabled={submitting || !clientInfo}
            className="min-h-12 w-full rounded-xl bg-primary px-4 py-3 text-sm font-bold text-on-primary shadow-sm transition hover:bg-primary-hover disabled:cursor-not-allowed disabled:opacity-50"
          >
            {submitting ? "Enviando…" : "Enviar chamado"}
          </button>
          <p className="text-center text-xs text-muted">
            Ao enviar, sua identificação sai desta tela — a próxima pessoa
            começa do zero.
          </p>
        </form>
      )}

      {tab === "meus" && (
        <div className="space-y-4">
          {clientInfo && (
            <div className="rounded-lg border border-border bg-surface px-3 py-2 text-sm">
              <span className="text-xs uppercase text-muted">Cliente</span>
              <p className="font-medium text-primary">{clientInfo.name}</p>
            </div>
          )}
          <p className="text-sm text-muted">
            {agentKey && access ? (
              <>
                Chamados deste computador e do seu e-mail ({access.email}).
              </>
            ) : agentKey ? (
              <>
                Chamados abertos neste computador (atalho VisoHelp). Para ver
                também os chamados do seu e-mail, peça o código de acesso.
              </>
            ) : access ? (
              <>Chamados do seu e-mail ({access.email}) nesta sessão.</>
            ) : (
              <>
                Para ver e responder seus chamados, peça o código de acesso
                pelo e-mail usado na abertura — ou use o atalho{" "}
                <strong>VisoHelp</strong> neste PC. Só digitar o e-mail não
                libera a lista (proteção contra ver chamado de outra pessoa).
              </>
            )}
          </p>
          {access && (
            <div className="flex flex-wrap items-center gap-2 text-sm">
              <span className="rounded-lg border border-border bg-surface px-3 py-1.5 text-muted">
                Acessando como{" "}
                <strong className="text-foreground">{access.email}</strong>
              </span>
              <button
                type="button"
                onClick={signOutRequester}
                className="min-h-10 rounded-lg border border-border bg-surface px-3 py-1.5 font-medium text-foreground transition hover:bg-background"
              >
                Sair / trocar solicitante
              </button>
            </div>
          )}
          {!access && agentKey && !showAccessPanel && (
            <button
              type="button"
              onClick={() => setShowAccessPanel(true)}
              className="min-h-10 rounded-lg border border-border bg-surface px-4 py-2 text-sm font-semibold text-foreground transition hover:bg-background"
            >
              Ver também chamados do meu e-mail
            </button>
          )}
          {!access && (!agentKey || showAccessPanel) && clientInfo && (
            <div className="space-y-3 rounded-xl border border-border bg-surface p-4">
              <h2 className="text-sm font-semibold text-foreground">
                Acessar com código do e-mail
              </h2>
              {accessMessage && (
                <p className="text-sm text-muted" role="status">
                  {accessMessage}
                </p>
              )}
              {accessError && (
                <p className="text-sm text-danger" role="alert">
                  {accessError}
                </p>
              )}
              {accessStep === "email" ? (
                <form onSubmit={requestAccessCode} className="space-y-3">
                  <div>
                    <label
                      className="mb-1 block text-xs font-medium uppercase text-muted"
                      htmlFor="portal-acesso-email"
                    >
                      E-mail do solicitante
                    </label>
                    <input
                      id="portal-acesso-email"
                      type="email"
                      required
                      maxLength={200}
                      autoComplete="email"
                      className="min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
                      value={accessEmail}
                      onChange={(e) => setAccessEmail(e.target.value)}
                      placeholder="voce@empresa.com.br"
                    />
                  </div>
                  <button
                    type="submit"
                    disabled={accessBusy}
                    className="w-full rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-on-primary shadow-sm transition hover:bg-primary-hover disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    {accessBusy ? "Enviando…" : "Receber código por e-mail"}
                  </button>
                  <button
                    type="button"
                    onClick={() => {
                      setAccessStep("code");
                      setAccessError(null);
                    }}
                    className="text-sm font-medium text-primary hover:underline"
                  >
                    Já tenho um código
                  </button>
                </form>
              ) : (
                <form onSubmit={enterWithAccessCode} className="space-y-3">
                  <div>
                    <label
                      className="mb-1 block text-xs font-medium uppercase text-muted"
                      htmlFor="portal-acesso-codigo"
                    >
                      Código recebido por e-mail
                    </label>
                    <input
                      id="portal-acesso-codigo"
                      required
                      autoComplete="one-time-code"
                      className="min-h-10 w-full rounded-lg border border-border bg-background px-3 py-2 font-mono text-sm text-foreground outline-none ring-primary focus:ring-2"
                      value={accessCode}
                      onChange={(e) => setAccessCode(e.target.value)}
                      placeholder="Cole o código aqui"
                    />
                    <p className="mt-1 text-xs text-muted">
                      O código vale 24 horas e fica só nesta aba do navegador.
                    </p>
                  </div>
                  <button
                    type="submit"
                    disabled={accessBusy}
                    className="w-full rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-on-primary shadow-sm transition hover:bg-primary-hover disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    {accessBusy ? "Conferindo…" : "Entrar e ver meus chamados"}
                  </button>
                  <button
                    type="button"
                    onClick={() => {
                      setAccessStep("email");
                      setAccessError(null);
                    }}
                    className="text-sm font-medium text-primary hover:underline"
                  >
                    Pedir um novo código
                  </button>
                </form>
              )}
            </div>
          )}
          {!selectedTicketId && (
            <>
              {loadingClient && (
                <p className="text-xs text-muted">Verificando empresa…</p>
              )}
              {clientState === "invalid" && (
                <p className="text-sm text-danger" role="alert">
                  Não reconhecemos o código da empresa. Confira o código na aba
                  &quot;Novo chamado&quot;.
                </p>
              )}
              {clientState === "unavailable" && (
                <p className="text-sm text-foreground" role="alert">
                  Não foi possível conectar agora. Confira a conexão e tente de novo.
                </p>
              )}
              {clientInfo && canListTickets && (
                <div className="space-y-2">
                  <button
                    type="button"
                    onClick={() => void fetchMyTickets(1)}
                    disabled={myTicketsLoading}
                    className="rounded-lg border border-border bg-surface px-4 py-2.5 text-sm font-semibold text-foreground transition hover:bg-background disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    {myTicketsLoading ? "Atualizando…" : "Atualizar lista"}
                  </button>
                </div>
              )}
              {myTicketsError && !myTicketsLoading && (
                <div
                  className="rounded-xl border border-danger/40 bg-danger/10 px-4 py-4 text-sm"
                  role="alert"
                >
                  <p className="font-medium text-danger">{myTicketsError}</p>
                  <button
                    type="button"
                    onClick={() => void fetchMyTickets(1)}
                    className="mt-3 min-h-10 rounded-lg border border-border bg-surface px-4 py-2 font-semibold text-foreground transition hover:bg-background"
                  >
                    Tentar de novo
                  </button>
                </div>
              )}
              {myTicketsLoading && myTickets === null && (
                <p className="text-sm text-muted">Carregando seus chamados…</p>
              )}
              {myTickets && myTickets.length === 0 && !myTicketsLoading && (
                <div className="rounded-xl border border-dashed border-border bg-surface px-4 py-8 text-center">
                  <p className="text-sm font-semibold text-foreground">
                    Nenhum chamado ainda
                  </p>
                  <p className="mt-1 text-sm text-muted">
                    Quando você abrir um chamado, ele aparece aqui para
                    acompanhar.
                  </p>
                  <button
                    type="button"
                    onClick={() => setTab("novo")}
                    className="mt-4 min-h-10 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover"
                  >
                    Abrir um chamado
                  </button>
                </div>
              )}
              {myTickets && myTickets.length > 0 && (
                <div className="overflow-x-auto rounded-xl border border-border bg-surface">
                  <table className="w-full min-w-[320px] text-left text-sm">
                    <thead className="border-b border-border bg-background text-xs uppercase text-muted">
                      <tr>
                        <th scope="col" className="whitespace-nowrap px-3 py-2 font-medium">
                          Protocolo
                        </th>
                        <th scope="col" className="min-w-[140px] px-3 py-2 font-medium">
                          Assunto
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2 font-medium">
                          Status
                        </th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-border">
                      {myTickets.map((t) => (
                        <tr
                          key={t.id}
                          role="button"
                          tabIndex={0}
                          className="cursor-pointer hover:bg-background/80"
                          onClick={() => setSelectedTicketId(t.id)}
                          onKeyDown={(e) => {
                            if (e.key === "Enter" || e.key === " ") {
                              e.preventDefault();
                              setSelectedTicketId(t.id);
                            }
                          }}
                        >
                          <td className="whitespace-nowrap px-3 py-2.5 font-mono text-xs text-muted">
                            {ticketProtocol(t) ?? `#${shortTicketId(t.id)}`}
                          </td>
                          <td className="px-3 py-2.5 font-medium text-foreground">
                            {t.title}
                          </td>
                          <td className="whitespace-nowrap px-3 py-2.5 text-foreground">
                            {statusLabel[t.status] ?? t.status}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
              {myTickets && myTickets.length < myTicketsTotal && (
                <button
                  type="button"
                  onClick={() => void fetchMyTickets(myTicketsPage + 1)}
                  disabled={myTicketsLoading}
                  className="min-h-10 rounded-lg border border-border bg-surface px-4 py-2 text-sm font-semibold text-foreground transition hover:bg-background disabled:cursor-not-allowed disabled:opacity-50"
                >
                  {myTicketsLoading
                    ? "Carregando…"
                    : `Carregar mais (${myTickets.length} de ${myTicketsTotal})`}
                </button>
              )}
            </>
          )}

          {selectedTicketId && (
            <div className="space-y-4">
              <div className="flex flex-wrap items-center gap-3">
                <button
                  type="button"
                  onClick={() => setSelectedTicketId(null)}
                  className="text-sm font-medium text-primary hover:underline"
                >
                  Voltar para a lista
                </button>
                <button
                  type="button"
                  onClick={() => void fetchDetail(selectedTicketId)}
                  disabled={detailLoading}
                  className="rounded-lg border border-border bg-surface px-3 py-1.5 text-sm font-medium text-foreground transition hover:bg-background disabled:cursor-not-allowed disabled:opacity-50"
                >
                  {detailLoading ? "Atualizando…" : "Atualizar"}
                </button>
              </div>
              {detailLoading && (
                <p className="text-sm text-muted">Carregando chamado…</p>
              )}
              {detail && !detailLoading && (
                <>
                  <div className="rounded-lg border border-border bg-surface px-3 py-3 text-sm">
                    <p className="font-mono text-xs text-muted">
                      {ticketProtocol(detail)
                        ? `Protocolo ${ticketProtocol(detail)}`
                        : `Chamado #${shortTicketId(detail.id)}`}
                    </p>
                    <h2 className="mt-1 text-base font-semibold text-foreground">
                      {detail.title}
                    </h2>
                    <p className="mt-2 text-xs text-muted">
                      {statusLabel[detail.status] ?? detail.status} ·{" "}
                      {priorityLabel[detail.priority] ?? detail.priority}
                    </p>
                    {detail.clientProvidedDescription && (
                      <p className="mt-3 whitespace-pre-wrap text-foreground">
                        {detail.clientProvidedDescription}
                      </p>
                    )}
                  </div>
                  <div>
                    <h3 className="mb-2 text-xs font-semibold uppercase text-muted">
                      Histórico
                    </h3>
                    <ul className="max-h-[320px] space-y-3 overflow-y-auto rounded-lg border border-border bg-surface p-3">
                      {detail.comments.length === 0 && (
                        <li className="text-sm text-muted">
                          Ainda não há mensagens.
                        </li>
                      )}
                      {detail.comments.map((c) => (
                        <li
                          key={c.id}
                          className={`rounded-md border px-2 py-2 text-sm ${
                            c.isFromClient
                              ? "border-primary/25 bg-primary/10 text-foreground"
                              : "border-border bg-background text-foreground"
                          }`}
                        >
                          <div className="text-xs text-muted">
                            {c.authorName} ·{" "}
                            {new Date(c.createdAt).toLocaleString("pt-BR")}
                          </div>
                          <p className="mt-1 whitespace-pre-wrap">{c.body}</p>
                        </li>
                      ))}
                    </ul>
                  </div>
                  {isTerminalStatus(detail.status) ? (
                    <div className="space-y-3 rounded-xl border border-border bg-background/80 px-3 py-3">
                      <p className="text-sm text-muted">
                        Este chamado está encerrado. Se o problema voltou, reabra
                        — o histórico continua no mesmo chamado.
                      </p>
                      {reopenError ? (
                        <p className="text-sm text-danger" role="alert">{reopenError}</p>
                      ) : null}
                      <button
                        type="button"
                        onClick={() => void reopenPortalTicket()}
                        disabled={reopenBusy}
                        className="min-h-11 w-full rounded-xl bg-primary px-4 py-2.5 text-sm font-bold text-on-primary shadow-sm transition hover:bg-primary-hover disabled:opacity-50"
                      >
                        {reopenBusy ? "Reabrindo…" : "Reabrir chamado"}
                      </button>
                    </div>
                  ) : (
                    <form onSubmit={sendReply} className="space-y-2">
                      <label className="block text-xs font-medium uppercase text-muted" htmlFor="portal-resposta">
                        Sua resposta
                      </label>
                      <textarea
                        className="min-h-[100px] w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
                        id="portal-resposta"
                        value={replyBody}
                        onChange={(e) => setReplyBody(e.target.value)}
                        maxLength={4000}
                        placeholder="Escreva uma mensagem para o suporte..."
                      />
                      <button
                        type="submit"
                        disabled={replySending}
                        className="w-full rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-on-primary shadow-sm transition hover:bg-primary-hover disabled:cursor-not-allowed disabled:opacity-50"
                      >
                        {replySending ? "Enviando…" : "Enviar mensagem"}
                      </button>
                    </form>
                  )}
                </>
              )}
            </div>
          )}
        </div>
      )}
    </div>
  );
}

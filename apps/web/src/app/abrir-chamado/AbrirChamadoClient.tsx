"use client";

import { useCallback, useEffect, useState } from "react";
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
  loadRequesterAccess,
  portalAuthParams,
  portalAuthHeaders,
  readApiError,
  requestRequesterAccess,
  saveRequesterAccess,
  type PortalAuth,
  type StoredRequesterAccess,
} from "@/lib/portal-access";
import { unwrapPaged } from "@/lib/pagination";

type ClientInfo = { id: string; name: string; publicCode: string };

type PublicMyTicketItem = {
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

type PublicTicketDetail = {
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

function storageEmailKey(publicCode: string) {
  return `visohelp_public_email_${publicCode.trim().toUpperCase()}`;
}

function storageProfileKey(publicCode: string) {
  return `visohelp_public_profile_${publicCode.trim().toUpperCase()}`;
}

function storageAgentKey(publicCode: string) {
  return `visohelp_public_agent_${publicCode.trim().toUpperCase()}`;
}

function storageFirstTicketKey(publicCode: string) {
  return `visohelp_public_first_ticket_${publicCode.trim().toUpperCase()}`;
}

function clearPortalStorageForCode(publicCode: string) {
  try {
    // Perfil e token vivem so na sessao da aba; o perfil legado em
    // localStorage (ultimo solicitante) e apagado para nao vazar.
    localStorage.removeItem(storageProfileKey(publicCode));
    localStorage.removeItem(storageFirstTicketKey(publicCode));
    sessionStorage.removeItem(storageProfileKey(publicCode));
    sessionStorage.removeItem(storageEmailKey(publicCode));
    clearRequesterAccess(publicCode);
  } catch {
    /* ignore */
  }
}

type SavedRequesterProfile = {
  name: string;
  email: string;
  phone: string;
  department: string;
  role: string;
};

function parseStoredProfile(raw: string | null): SavedRequesterProfile | null {
  if (!raw) return null;
  try {
    const j = JSON.parse(raw) as Partial<SavedRequesterProfile>;
    const email = typeof j.email === "string" ? j.email.trim() : "";
    const name = typeof j.name === "string" ? j.name.trim() : "";
    if (!name || !email || !email.includes("@")) return null;
    return {
      name,
      email,
      phone: typeof j.phone === "string" ? j.phone.trim() : "",
      department: typeof j.department === "string" ? j.department.trim() : "",
      role: typeof j.role === "string" ? j.role.trim() : "",
    };
  } catch {
    return null;
  }
}

/** Flag explicita; migracao legacy: sem flag + sem agentKey na URL + perfil guardado => ja abriu chamado antes. */
function getFirstTicketDoneFromStorage(
  code: string,
  agentKeyInUrl: string
): boolean {
  try {
    const raw = localStorage.getItem(storageFirstTicketKey(code));
    if (raw === "1") return true;
    if (raw === "0") return false;
    if (agentKeyInUrl.trim().length > 0) return false;
    return (
      parseStoredProfile(sessionStorage.getItem(storageProfileKey(code))) !==
      null
    );
  } catch {
    return false;
  }
}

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
  const [clientInfo, setClientInfo] = useState<ClientInfo | null>(null);
  const [loadingClient, setLoadingClient] = useState(false);
  const [title, setTitle] = useState("");
  const [message, setMessage] = useState("");
  const [requesterName, setRequesterName] = useState("");
  const [requesterEmail, setRequesterEmail] = useState("");
  const [requesterPhone, setRequesterPhone] = useState("");
  const [requesterDepartment, setRequesterDepartment] = useState("");
  const [requesterRole, setRequesterRole] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [savedProfile, setSavedProfile] = useState<SavedRequesterProfile | null>(
    null
  );
  const [firstTicketDone, setFirstTicketDone] = useState(false);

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
      return;
    }
    setLoadingClient(true);
    try {
      const api = getApiBase();
      const res = await fetch(
        `${api}/api/v1/public/client-by-code?code=${encodeURIComponent(c)}`,
        { method: "GET", cache: "no-store" }
      );
      if (res.status === 404) {
        setClientInfo(null);
        setLoadingClient(false);
        return;
      }
      if (!res.ok) {
        setClientInfo(null);
        setLoadingClient(false);
        return;
      }
      const data = (await res.json()) as ClientInfo;
      setClientInfo(data);
    } catch {
      setClientInfo(null);
    } finally {
      setLoadingClient(false);
    }
  }, []);

  useEffect(() => {
    if (keyFromUrl) setPublicCode(keyFromUrl.toUpperCase());
  }, [keyFromUrl]);

  useEffect(() => {
    void loadClient(publicCode);
  }, [publicCode, loadClient]);

  useEffect(() => {
    if (tabFromUrl === "meus") setTab("meus");
    if (tabFromUrl === "novo") setTab("novo");
  }, [tabFromUrl]);

  /** ?purge=1 remove todos os visohelp_public_* (igual a /limpar-dados-portal). */
  useEffect(() => {
    if (purgeFromUrl !== "1" && purgeFromUrl !== "true") return;
    try {
      clearVisoHelpPortalAgentBrowserData();
      setSavedProfile(null);
      setFirstTicketDone(false);
      setRequesterName("");
      setRequesterEmail("");
      setRequesterPhone("");
      setRequesterDepartment("");
      setRequesterRole("");
      setAccess(null);
      setAccessEmail("");
      setAccessCode("");
      setAccessStep("email");
      setAccessMessage(null);
      setAccessError(null);
      setMyTickets(null);
      setMyTicketsError(null);
      setSelectedTicketId(null);
      setDetail(null);
      setTitle("");
      setMessage("");
      if (typeof window !== "undefined") {
        const u = new URL(window.location.href);
        u.searchParams.delete("purge");
        router.replace(u.pathname + u.search + u.hash);
      }
    } catch {
      /* ignore */
    }
  }, [purgeFromUrl, router]);

  /** ?reset=1 forca limpar dados do portal neste codigo (ex.: perfil antigo sem visohelp_public_agent_*). */
  useEffect(() => {
    const code = publicCode.trim().toUpperCase();
    if (code.length < 3) return;
    if (resetFromUrl !== "1" && resetFromUrl !== "true") return;
    try {
      clearPortalStorageForCode(code);
      localStorage.removeItem(storageAgentKey(code));
      setSavedProfile(null);
      setFirstTicketDone(false);
      setRequesterName("");
      setRequesterEmail("");
      setRequesterPhone("");
      setRequesterDepartment("");
      setRequesterRole("");
      setAccess(null);
      setAccessEmail("");
      setAccessCode("");
      setAccessStep("email");
      setAccessMessage(null);
      setAccessError(null);
      setMyTickets(null);
      setMyTicketsError(null);
      setSelectedTicketId(null);
      setDetail(null);
      setTitle("");
      setMessage("");
      if (typeof window !== "undefined") {
        const u = new URL(window.location.href);
        u.searchParams.delete("reset");
        router.replace(u.pathname + u.search + u.hash);
      }
    } catch {
      /* ignore */
    }
  }, [publicCode, resetFromUrl, router]);

  /**
   * URL so com ?key= sem agentKey, mas este browser ja tinha agente guardado (atalho com agente).
   * Tipico: desinstalou o agente e abriu bookmark / link so com o codigo — limpa como novo inicio.
   */
  useEffect(() => {
    const code = publicCode.trim().toUpperCase();
    if (code.length < 3) return;
    const k = agentKeyFromUrl.trim();
    if (k) return;
    try {
      const storedAgent = localStorage.getItem(storageAgentKey(code));
      if (!storedAgent) return;
      clearPortalStorageForCode(code);
      localStorage.removeItem(storageAgentKey(code));
      setSavedProfile(null);
      setFirstTicketDone(false);
      setRequesterName("");
      setRequesterEmail("");
      setRequesterPhone("");
      setRequesterDepartment("");
      setRequesterRole("");
      setAccess(null);
      setAccessEmail("");
      setAccessCode("");
      setAccessStep("email");
      setAccessMessage(null);
      setAccessError(null);
      setMyTickets(null);
      setMyTicketsError(null);
      setSelectedTicketId(null);
      setDetail(null);
      setTitle("");
      setMessage("");
    } catch {
      /* ignore */
    }
  }, [publicCode, agentKeyFromUrl]);

  /** Troca de agentKey (reinstalacao): limpa perfil e flags neste codigo. */
  useEffect(() => {
    const code = publicCode.trim().toUpperCase();
    if (code.length < 3) return;
    const k = agentKeyFromUrl.trim();
    if (!k) return;
    try {
      const prev = localStorage.getItem(storageAgentKey(code));
      if (prev && prev !== k) {
        clearPortalStorageForCode(code);
        setSavedProfile(null);
        setFirstTicketDone(false);
        setRequesterName("");
        setRequesterEmail("");
        setRequesterPhone("");
        setRequesterDepartment("");
        setRequesterRole("");
        setAccess(null);
        setAccessEmail("");
      setAccessCode("");
      setAccessStep("email");
      setAccessMessage(null);
      setAccessError(null);
      setMyTickets(null);
      setMyTicketsError(null);
      setSelectedTicketId(null);
      setDetail(null);
        setTitle("");
        setMessage("");
      }
      localStorage.setItem(storageAgentKey(code), k);
    } catch {
      /* ignore */
    }
  }, [publicCode, agentKeyFromUrl]);

  useEffect(() => {
    const code = publicCode.trim().toUpperCase();
    if (code.length < 3) return;
    const k = agentKeyFromUrl.trim();
    let profile: SavedRequesterProfile | null = null;
    try {
      // Perfil so da sessao atual; apaga o legado em localStorage para o
      // proximo usuario do PC nao ver os dados do ultimo solicitante.
      localStorage.removeItem(storageProfileKey(code));
      profile = parseStoredProfile(
        sessionStorage.getItem(storageProfileKey(code)),
      );
    } catch {
      /* ignore */
    }
    setFirstTicketDone(getFirstTicketDoneFromStorage(code, k));
    const storedAccess = loadRequesterAccess(code);
    setAccess(storedAccess);
    if (storedAccess) setAccessEmail(storedAccess.email);
    if (profile) {
      setSavedProfile(profile);
      setRequesterName(profile.name);
      setRequesterEmail(profile.email);
      setRequesterPhone(profile.phone);
      setRequesterDepartment(profile.department);
      setRequesterRole(profile.role);
      if (!storedAccess) setAccessEmail(profile.email);
      return;
    }
    setSavedProfile(null);
  }, [publicCode, agentKeyFromUrl]);

  // Sem prefill via /public/requester-profile: ele devolve o solicitante do
  // ultimo chamado do dispositivo, o que vazaria dados de outra pessoa num
  // PC compartilhado. Quem ja abriu chamado pede o codigo pelo e-mail.

  const agentKey = agentKeyFromUrl.trim();
  const compactMode = savedProfile !== null && firstTicketDone;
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

  /** Sai do acesso por codigo e limpa o perfil da sessao (PC compartilhado). */
  function signOutRequester() {
    const code = publicCode.trim().toUpperCase();
    if (code) {
      clearRequesterAccess(code);
      try {
        sessionStorage.removeItem(storageProfileKey(code));
        sessionStorage.removeItem(storageEmailKey(code));
      } catch {
        /* ignore */
      }
    }
    setAccess(null);
    setAccessCode("");
    setAccessStep("email");
    setAccessMessage(null);
    setAccessError(null);
    setShowAccessPanel(false);
    setSavedProfile(null);
    setRequesterName("");
    setRequesterEmail("");
    setRequesterPhone("");
    setRequesterDepartment("");
    setRequesterRole("");
    setMyTickets(null);
    setMyTicketsError(null);
    setSelectedTicketId(null);
    setDetail(null);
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

  function persistProfile(code: string, p: SavedRequesterProfile) {
    try {
      // Perfil so na sessao da aba (nao vaza p/ proximo usuario do PC);
      // a flag de primeiro chamado nao guarda dado pessoal.
      sessionStorage.setItem(storageProfileKey(code), JSON.stringify(p));
      localStorage.setItem(storageFirstTicketKey(code), "1");
    } catch {
      /* ignore */
    }
    setSavedProfile(p);
    setFirstTicketDone(true);
    setRequesterName(p.name);
    setRequesterEmail(p.email);
    setRequesterPhone(p.phone);
    setRequesterDepartment(p.department);
    setRequesterRole(p.role);
    setAccessEmail(p.email);
  }

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    const code = publicCode.trim().toUpperCase();
    if (!code || !title.trim()) {
      showToast({ title: "Preencha o título.", variant: "error" });
      return;
    }
    const useCompact = compactMode;
    const prof: SavedRequesterProfile = useCompact
      ? savedProfile!
      : {
          name: requesterName.trim(),
          email: requesterEmail.trim(),
          phone: requesterPhone.trim(),
          department: requesterDepartment.trim(),
          role: requesterRole.trim(),
        };
    if (!useCompact) {
      if (!prof.name || !prof.email) {
        showToast({
          title: "Preencha nome e e-mail do solicitante.",
          variant: "error",
        });
        return;
      }
      if (!prof.email.includes("@")) {
        showToast({ title: "E-mail inválido.", variant: "error" });
        return;
      }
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
      const api = getApiBase();
      const body: Record<string, unknown> = {
        publicCode: code,
        title: title.trim(),
        clientMessage: message.trim(),
        requesterName: prof.name,
        requesterEmail: prof.email,
        requesterPhone: prof.phone || null,
        requesterDepartment: prof.department || null,
        requesterRole: prof.role || null,
      };
      if (agentKeyFromUrl) body.agentKey = agentKeyFromUrl;

      const res = await fetch(`${api}/api/v1/public/tickets`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(body),
      });
      const json = await res.json().catch(() => ({}));
      if (!res.ok) {
        const err =
          typeof json === "object" && json && "error" in json
            ? String((json as { error: string }).error)
            : "Não foi possível abrir o chamado.";
        showToast({ title: err, variant: "error" });
        return;
      }
      showToast({ title: "Chamado registrado com sucesso.", variant: "success" });
      setTitle("");
      setMessage("");
      persistProfile(code, prof);
      setMyTickets(null);
      setMyTicketsError(null);
      if (!agentKey && !access) {
        setAccessStep("email");
        setAccessError(null);
        setAccessMessage(
          "Para acompanhar e responder seus chamados aqui, peça o código de acesso: ele vai para o e-mail que você acabou de informar.",
        );
        setShowAccessPanel(true);
      }
      setTab("meus");
    } catch {
      showToast({ title: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
    } finally {
      setSubmitting(false);
    }
  }

  if (!keyFromUrl) {
    return (
      <div className="mx-auto flex min-h-[60vh] max-w-lg flex-col justify-center px-4 py-10">
        <h1 className="mb-1 text-xl font-semibold text-foreground">
          Abrir chamado
        </h1>
        <p className="mb-4 text-sm text-muted">
          Para identificar o cliente, abra esta página pelo atalho{" "}
          <strong>VisoHelp Abrir chamado</strong> na área de trabalho (instalado
          com o agente) ou use o link que a equipe de suporte enviou para a sua empresa.{" "}

        </p>
      </div>
    );
  }

  return (
    <div className="mx-auto flex min-h-[60vh] max-w-lg flex-col justify-center px-4 py-10">
      <h1 className="mb-1 text-xl font-semibold text-foreground">
        Abrir chamado
      </h1>
      <p className="mb-4 text-sm text-muted">
        {" "}
        {compactMode
            ? "Seus dados estão nesta sessão; basta título e mensagem para novos chamados."
            : "Preencha seus dados e conte o problema. Não é necessário login."}
      </p>

      <div className="mb-6 flex gap-2 rounded-lg border border-border bg-surface p-1">
        <button
          type="button"
          onClick={() => setTab("novo")}
          aria-pressed={tab === "novo"}
          className={`min-h-10 flex-1 rounded-md px-3 py-2 text-sm font-medium transition ${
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
          className={`min-h-10 flex-1 rounded-md px-3 py-2 text-sm font-medium transition ${
            tab === "meus"
              ? "bg-primary text-on-primary shadow-sm"
              : "text-muted hover:bg-background"
          }`}
        >
          Meus chamados
        </button>
      </div>

      {tab === "novo" && compactMode && savedProfile && (
        <div className="mb-4 flex flex-wrap items-center gap-2 text-sm">
          <span className="rounded-lg border border-border bg-surface px-3 py-1.5 text-muted">
            Abrindo como{" "}
            <strong className="text-foreground">{savedProfile.name}</strong> (
            {savedProfile.email})
          </span>
          <button
            type="button"
            onClick={signOutRequester}
            className="min-h-10 rounded-lg border border-border bg-surface px-3 py-1.5 font-medium text-foreground transition hover:bg-background"
          >
            Não sou eu / trocar solicitante
          </button>
        </div>
      )}

      {tab === "novo" && (
        <form onSubmit={onSubmit} className="space-y-4">
          {loadingClient && (
            <p className="text-xs text-muted">Verificando cliente…</p>
          )}
          {!loadingClient && publicCode.trim().length >= 3 && !clientInfo && (
            <p className="text-sm text-danger">
              Não reconhecemos o código da empresa. Confira o link ou fale com o suporte.
            </p>
          )}
          {clientInfo && (
            <div className="rounded-lg border border-border bg-surface px-3 py-2 text-sm">
              <span className="text-xs uppercase text-muted">Cliente</span>
              <p className="font-medium text-primary">{clientInfo.name}</p>
            </div>
          )}
          {!compactMode && (
            <>
              <div>
                <label className="mb-1 block text-xs font-medium uppercase text-muted" htmlFor="portal-nome">
                  Nome completo
                </label>
                <input
                  className="min-h-10 w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
                  id="portal-nome"
                  value={requesterName}
                  onChange={(e) => setRequesterName(e.target.value)}
                  required
                  maxLength={200}
                  autoComplete="name"
                />
              </div>
              <div>
                <label className="mb-1 block text-xs font-medium uppercase text-muted" htmlFor="portal-email">
                  E-mail
                </label>
                <input
                  type="email"
                  className="min-h-10 w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
                  id="portal-email"
                  value={requesterEmail}
                  onChange={(e) => setRequesterEmail(e.target.value)}
                  required
                  maxLength={200}
                  autoComplete="email"
                />
              </div>
              <div>
                <label className="mb-1 block text-xs font-medium uppercase text-muted" htmlFor="portal-telefone">
                  Telefone
                </label>
                <input
                  type="tel"
                  className="min-h-10 w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
                  id="portal-telefone"
                  value={requesterPhone}
                  onChange={(e) => setRequesterPhone(e.target.value)}
                  maxLength={50}
                  autoComplete="tel"
                />
              </div>
              <div>
                <label className="mb-1 block text-xs font-medium uppercase text-muted" htmlFor="portal-setor">
                  Setor
                </label>
                <input
                  className="min-h-10 w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
                  id="portal-setor"
                  value={requesterDepartment}
                  onChange={(e) => setRequesterDepartment(e.target.value)}
                  maxLength={120}
                />
              </div>
              <div>
                <label className="mb-1 block text-xs font-medium uppercase text-muted" htmlFor="portal-cargo">
                  Cargo
                </label>
                <input
                  className="min-h-10 w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
                  id="portal-cargo"
                  value={requesterRole}
                  onChange={(e) => setRequesterRole(e.target.value)}
                  maxLength={120}
                  placeholder="Opcional"
                />
              </div>
            </>
          )}
          <div>
            <label className="mb-1 block text-xs font-medium uppercase text-muted" htmlFor="portal-titulo">
              Título
            </label>
            <input
              className="min-h-10 w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
              id="portal-titulo"
                  value={title}
              onChange={(e) => setTitle(e.target.value)}
              required
              maxLength={200}
              placeholder="Resumo do problema"
            />
          </div>
          <div>
            <label className="mb-1 block text-xs font-medium uppercase text-muted" htmlFor="portal-mensagem">
              Mensagem
            </label>
            <textarea
              className="min-h-[120px] w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground outline-none ring-primary focus:ring-2"
              id="portal-mensagem"
                  value={message}
              onChange={(e) => setMessage(e.target.value)}
              required
              maxLength={4000}
              placeholder="Detalhes, horário, equipamento..."
            />
          </div>
          <button
            type="submit"
            disabled={submitting || !clientInfo}
            className="w-full rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-on-primary shadow-sm transition hover:bg-primary-hover disabled:cursor-not-allowed disabled:opacity-50"
          >
            {submitting ? "Enviando…" : "Enviar chamado"}
          </button>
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
                <p className="text-xs text-muted">Verificando cliente…</p>
              )}
              {!loadingClient && publicCode.trim().length >= 3 && !clientInfo && (
                <p className="text-sm text-danger">
                  Não reconhecemos o código da empresa. Confira o link ou fale com o suporte.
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
                        <th className="whitespace-nowrap px-3 py-2 font-medium">
                          Nº chamado
                        </th>
                        <th className="min-w-[140px] px-3 py-2 font-medium">
                          Assunto
                        </th>
                        <th className="whitespace-nowrap px-3 py-2 font-medium">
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
                            #{shortTicketId(t.id)}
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
                      Chamado #{shortTicketId(detail.id)}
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
                    <p className="rounded-lg border border-border bg-background/80 px-3 py-3 text-sm text-muted">
                      Este chamado está encerrado (resolvido ou fechado) e não aceita mais
                      mensagens nem pode ser reaberto por aqui.
                    </p>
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

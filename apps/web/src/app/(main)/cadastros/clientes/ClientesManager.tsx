"use client";

import Link from "next/link";
import { apiFetch } from "@/lib/client-api";
import { unwrapItems } from "@/lib/pagination";
import { showToast } from "@/lib/toast";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { MaskedSecret } from "@/components/ui/MaskedSecret";
import { Pagination, paginate } from "@/components/ui/Pagination";

export type ClientRow = {
  id: string;
  name: string;
  publicCode: string;
  email: string | null;
  phone: string | null;
  createdAt: string;
  updatedAt: string;
};

type Props = {
  initial: ClientRow[];
};

export function ClientesManager({ initial }: Props) {
  const router = useRouter();
  const [rows, setRows] = useState(initial);
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const [editingId, setEditingId] = useState<string | null>(null);
  const [editName, setEditName] = useState("");
  const [editEmail, setEditEmail] = useState("");
  const [editPhone, setEditPhone] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [pendingDelete, setPendingDelete] = useState<ClientRow | null>(null);
  const [page, setPage] = useState(1);
  const pageSize = 20;

  async function refresh() {
    try {
      const res = await apiFetch("/api/v1/clients");
      if (!res.ok) return;
      const data = unwrapItems<ClientRow>(await res.json());
      setRows(data);
      router.refresh();
    } catch {
      /* ignore */
    }
  }

  async function onCreate(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const res = await apiFetch("/api/v1/clients", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          name,
          email: email || null,
          phone: phone || null,
        }),
      });
      if (!res.ok) {
        const message = "Não foi possível criar o cliente.";
        setError(message);
        showToast({ title: "Erro ao criar cliente", description: message, variant: "error" });
        return;
      }
      setName("");
      setEmail("");
      setPhone("");
      await refresh();
      showToast({
        title: "Cliente criado",
        description: "Cadastro salvo com sucesso.",
        variant: "success",
      });
    } catch {
      setError("Não foi possível conectar. Confira sua conexão e tente de novo.");
      showToast({ title: "Erro ao criar cliente", description: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
    } finally {
      setBusy(false);
    }
  }

  function startEdit(row: ClientRow) {
    setEditingId(row.id);
    setEditName(row.name);
    setEditEmail(row.email ?? "");
    setEditPhone(row.phone ?? "");
    setError(null);
  }

  async function saveEdit() {
    if (!editingId) return;
    setBusy(true);
    setError(null);
    try {
      const res = await apiFetch(`/api/v1/clients/${editingId}`, {
        method: "PATCH",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          name: editName,
          email: editEmail,
          phone: editPhone,
        }),
      });
      if (!res.ok) {
        const message = "Não foi possível salvar.";
        setError(message);
        showToast({ title: "Erro ao salvar cliente", description: message, variant: "error" });
        return;
      }
      setEditingId(null);
      await refresh();
      showToast({
        title: "Cliente atualizado",
        description: "Alterações salvas com sucesso.",
        variant: "success",
      });
    } catch {
      setError("Não foi possível conectar. Confira sua conexão e tente de novo.");
      showToast({ title: "Erro ao salvar cliente", description: "Não foi possível conectar. Confira sua conexão e tente de novo.", variant: "error" });
    } finally {
      setBusy(false);
    }
  }

  async function remove(id: string) {
    setBusy(true);
    setError(null);
    try {
      const res = await apiFetch(`/api/v1/clients/${id}`, {
        method: "DELETE",
      });
      if (!res.ok) {
        setError("Não foi possível excluir.");
        return;
      }
      if (editingId === id) setEditingId(null);
      setPendingDelete(null);
      await refresh();
    } catch {
      setError("Não foi possível conectar. Confira sua conexão e tente de novo.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-6 p-4 sm:p-6">
      <h2 className="text-lg font-semibold text-foreground">Clientes</h2>
      <p className="text-sm text-muted">
        Empresas que abrem chamados (ex.: rede hoteleira, unidades). Obrigatório
        ao criar chamado como solicitante.
      </p>
      <section className="rounded-xl border border-border bg-surface p-5 shadow-sm">
        <h3 className="text-base font-semibold">Novo cliente</h3>
        <form className="mt-4 grid gap-3 sm:grid-cols-3" onSubmit={onCreate}>
          <input
            required
            className="rounded-lg border border-border bg-background px-3 py-2 text-sm"
            placeholder="Nome"
            aria-label="Nome do cliente"
            value={name}
            onChange={(e) => setName(e.target.value)}
          />
          <input
            className="rounded-lg border border-border bg-background px-3 py-2 text-sm"
            placeholder="E-mail"
            aria-label="E-mail do cliente"
            type="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
          <input
            className="rounded-lg border border-border bg-background px-3 py-2 text-sm"
            placeholder="Telefone"
            aria-label="Telefone do cliente"
            value={phone}
            onChange={(e) => setPhone(e.target.value)}
          />
          <div className="sm:col-span-3">
            <button
              type="submit"
              disabled={busy}
              className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-on-primary hover:bg-primary-hover disabled:opacity-50"
            >
              Incluir
            </button>
          </div>
        </form>
      </section>

      {error ? (
        <p className="text-sm text-danger" role="alert">
          {error}
        </p>
      ) : null}

      <div className="overflow-x-auto rounded-xl border border-border bg-surface shadow-sm">
        <table className="min-w-full text-left text-sm">
          <thead className="border-b border-border bg-background text-xs uppercase text-muted">
            <tr>
              <th className="px-4 py-3 font-medium">Nome</th>
              <th className="px-4 py-3 font-medium">E-mail</th>
              <th className="px-4 py-3 font-medium">Telefone</th>
              <th className="px-4 py-3 font-medium">Atualizado</th>
              <th className="px-4 py-3 font-medium">Ações</th>
              <th className="px-4 py-3 font-medium">Código da empresa</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-border">
            {rows.length === 0 ? (
              <tr>
                <td
                  className="px-4 py-6 text-muted"
                  colSpan={6}
                >
                  Nenhum cliente cadastrado ainda. Use o formulário acima para incluir o primeiro.
                </td>
              </tr>
            ) : (
              paginate(rows, page, pageSize).map((r) => (
                <tr key={r.id} className="hover:bg-background/80">
                  <td className="px-4 py-3">
                    {editingId === r.id ? (
                      <input
                        className="w-full rounded border border-border bg-background px-2 py-1 text-sm"
                        value={editName}
                        aria-label="Nome do cliente"
                        onChange={(e) => setEditName(e.target.value)}
                      />
                    ) : (
                      <Link
                        href={`/cadastros/clientes/${r.id}`}
                        className="font-medium text-primary hover:underline"
                      >
                        {r.name}
                      </Link>
                    )}
                  </td>
                  <td className="px-4 py-3">
                    {editingId === r.id ? (
                      <input
                        className="w-full rounded border border-border bg-background px-2 py-1 text-sm"
                        value={editEmail}
                        aria-label="E-mail do cliente"
                        onChange={(e) => setEditEmail(e.target.value)}
                      />
                    ) : (
                      r.email ?? "—"
                    )}
                  </td>
                  <td className="px-4 py-3">
                    {editingId === r.id ? (
                      <input
                        className="w-full rounded border border-border bg-background px-2 py-1 text-sm"
                        value={editPhone}
                        aria-label="Telefone do cliente"
                        onChange={(e) => setEditPhone(e.target.value)}
                      />
                    ) : (
                      r.phone ?? "—"
                    )}
                  </td>
                  <td className="px-4 py-3 text-muted">
                    {new Date(r.updatedAt).toLocaleString("pt-BR")}
                  </td>
                  <td className="px-4 py-3">
                    {editingId === r.id ? (
                      <div className="flex flex-wrap gap-2">
                        <button
                          type="button"
                          disabled={busy}
                          onClick={saveEdit}
                          className="min-h-10 px-1 text-sm text-primary hover:underline"
                        >
                          Salvar
                        </button>
                        <button
                          type="button"
                          disabled={busy}
                          onClick={() => setEditingId(null)}
                          className="min-h-10 px-1 text-sm text-muted hover:underline"
                        >
                          Cancelar
                        </button>
                      </div>
                    ) : (
                      <div className="flex flex-wrap gap-2">
                        <button
                          type="button"
                          disabled={busy}
                          onClick={() => startEdit(r)}
                          className="min-h-10 px-1 text-sm text-primary hover:underline"
                        >
                          Editar
                        </button>
                        <button
                          type="button"
                          disabled={busy}
                          onClick={() => setPendingDelete(r)}
                          className="min-h-10 px-1 text-sm text-danger hover:underline"
                        >
                          Excluir
                        </button>
                      </div>
                    )}
                  </td>
                  <td className="px-4 py-3">
                    {r.publicCode ? (
                      <MaskedSecret value={r.publicCode} label="código da empresa" />
                    ) : (
                      "—"
                    )}
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
      <Pagination
        page={page}
        pageSize={pageSize}
        total={rows.length}
        onPageChange={setPage}
        itemLabel="clientes"
      />
      <ConfirmDialog
        open={Boolean(pendingDelete)}
        title="Excluir este cliente?"
        description={
          pendingDelete
            ? `O cadastro de ${pendingDelete.name} será removido. Chamados já abertos podem impedir a exclusão.`
            : ""
        }
        confirmLabel="Excluir cliente"
        busy={busy}
        onConfirm={() => pendingDelete && void remove(pendingDelete.id)}
        onCancel={() => setPendingDelete(null)}
      />
    </div>
  );
}

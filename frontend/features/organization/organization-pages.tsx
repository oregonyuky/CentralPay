"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Alert, Button, ButtonLink, Card, EmptyState, ErrorMessage, InputField, Loading, Modal, PageHeader, SelectField, errorText, useToast } from "@/components/ui";
import { ApiError, api } from "@/lib/api";
import { useCategories, useResidences, useSuppliers } from "@/lib/queries";
import type { Category, Residence, Supplier } from "@/lib/types";

// ---------- Residências (RF-008) ----------

export function ResidencesPage() {
  const params = useSearchParams();
  const [showArchived, setShowArchived] = useState(false);
  const residences = useResidences(showArchived);
  const [editing, setEditing] = useState<Residence | "new" | null>(null);
  const [archiving, setArchiving] = useState<Residence | null>(null);
  const qc = useQueryClient();
  const toast = useToast();
  const first = params.get("primeira") === "1";

  const archive = useMutation({
    mutationFn: (id: string) => api<Residence>(`/residences/${id}/archive`, { method: "POST" }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["residences"] });
      toast("Residência arquivada. O histórico foi preservado.");
      setArchiving(null);
    },
    onError: (e) => toast(errorText(e), "danger"),
  });

  return (
    <div>
      <PageHeader
        title="Residências"
        description="Unidades para organizar suas despesas. O endereço é opcional."
        actions={<Button onClick={() => setEditing("new")}>Nova residência</Button>}
      />
      {first && (
        <div className="mb-4">
          <Alert tone="success" title="Conta criada!">
            Comece cadastrando sua primeira residência. Depois, cadastre fornecedores e suas contas do mês.
          </Alert>
        </div>
      )}
      <label className="mb-3 flex items-center gap-2 text-sm">
        <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={showArchived} onChange={(e) => setShowArchived(e.target.checked)} />
        Mostrar arquivadas
      </label>
      {residences.isPending ? (
        <Loading />
      ) : residences.isError ? (
        <ErrorMessage error={residences.error} onRetry={() => residences.refetch()} />
      ) : residences.data.length === 0 ? (
        <EmptyState title="Nenhuma residência cadastrada" description="Cadastre a primeira para começar a registrar contas." action={<Button onClick={() => setEditing("new")}>Cadastrar residência</Button>} />
      ) : (
        <ul className="grid gap-3 *:min-w-0 sm:grid-cols-2 lg:grid-cols-3">
          {residences.data.map((r) => (
            <li key={r.id}>
              <Card as="article" className={r.isArchived ? "opacity-70" : undefined}>
                <div className="flex items-start justify-between gap-2">
                  <div>
                    <h2 className="font-semibold">{r.name}</h2>
                    <p className="text-sm text-muted">{r.address ?? "Sem endereço"}</p>
                  </div>
                  <div className="flex flex-col items-end gap-1 text-xs">
                    {r.isDefault && <span className="rounded-full bg-brand-50 px-2 py-0.5 font-semibold text-brand-700">Padrão</span>}
                    {r.isArchived && <span className="rounded-full bg-slate-100 px-2 py-0.5 font-semibold text-slate-600">Arquivada</span>}
                  </div>
                </div>
                {!r.isArchived && (
                  <div className="mt-4 flex flex-wrap gap-2">
                    <Button variant="secondary" size="sm" onClick={() => setEditing(r)}>
                      Editar
                    </Button>
                    <Button variant="ghost" size="sm" onClick={() => setArchiving(r)}>
                      Arquivar
                    </Button>
                  </div>
                )}
              </Card>
            </li>
          ))}
        </ul>
      )}
      {first && residences.data && residences.data.length > 0 && (
        <div className="mt-6 flex flex-wrap gap-2">
          <ButtonLink href="/app/fornecedores">Próximo: cadastrar fornecedores</ButtonLink>
        </div>
      )}
      {editing && <ResidenceModal residence={editing === "new" ? null : editing} onClose={() => setEditing(null)} />}
      <Modal
        open={archiving !== null}
        onClose={() => setArchiving(null)}
        title="Arquivar residência?"
        footer={
          <>
            <Button variant="secondary" onClick={() => setArchiving(null)}>
              Voltar
            </Button>
            <Button variant="danger" loading={archive.isPending} onClick={() => archiving && archive.mutate(archiving.id)}>
              Arquivar
            </Button>
          </>
        }
      >
        <p className="text-sm">
          &ldquo;{archiving?.name}&rdquo; deixará de aparecer como opção para novas contas. As contas existentes e o histórico continuam disponíveis.
        </p>
      </Modal>
    </div>
  );
}

function ResidenceModal({ residence, onClose }: { residence: Residence | null; onClose: () => void }) {
  const [name, setName] = useState(residence?.name ?? "");
  const [address, setAddress] = useState(residence?.address ?? "");
  const [isDefault, setIsDefault] = useState(residence?.isDefault ?? false);
  const qc = useQueryClient();
  const toast = useToast();
  const save = useMutation({
    mutationFn: () =>
      residence
        ? api<Residence>(`/residences/${residence.id}`, { method: "PATCH", body: { name, address, isDefault } })
        : api<Residence>("/residences", { method: "POST", body: { name, address, isDefault } }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["residences"] });
      toast(residence ? "Residência atualizada." : "Residência criada.");
      onClose();
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  function submit(e: FormEvent) {
    e.preventDefault();
    save.mutate();
  }
  return (
    <Modal
      open
      onClose={onClose}
      title={residence ? "Editar residência" : "Nova residência"}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button type="submit" form="residence-form" loading={save.isPending}>
            Salvar
          </Button>
        </>
      }
    >
      <form id="residence-form" onSubmit={submit} className="flex flex-col gap-4">
        {err && !err.fieldError("name") && !err.fieldError("address") && <Alert tone="danger">{err.message}</Alert>}
        <InputField label="Nome" value={name} onChange={(e) => setName(e.target.value)} error={err?.fieldError("name")} required maxLength={100} placeholder="Ex.: Apartamento" />
        <InputField label="Endereço (opcional)" value={address} onChange={(e) => setAddress(e.target.value)} error={err?.fieldError("address")} maxLength={300} />
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={isDefault} onChange={(e) => setIsDefault(e.target.checked)} disabled={residence?.isDefault} />
          Usar como residência padrão
        </label>
      </form>
    </Modal>
  );
}

// ---------- Categorias (RF-009/010) ----------

export function CategoriesPage() {
  const [showArchived, setShowArchived] = useState(false);
  const categories = useCategories(showArchived);
  const [editing, setEditing] = useState<Category | "new" | null>(null);
  const qc = useQueryClient();
  const toast = useToast();
  const archive = useMutation({
    mutationFn: (id: string) => api(`/categories/${id}/archive`, { method: "POST" }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["categories"] });
      toast("Categoria arquivada. Registros antigos continuam com ela.");
    },
    onError: (e) => toast(errorText(e), "danger"),
  });

  return (
    <div>
      <PageHeader
        title="Categorias"
        description="Categorias com registros históricos não são apagadas, apenas arquivadas."
        actions={<Button onClick={() => setEditing("new")}>Nova categoria</Button>}
      />
      <label className="mb-3 flex items-center gap-2 text-sm">
        <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={showArchived} onChange={(e) => setShowArchived(e.target.checked)} />
        Mostrar arquivadas
      </label>
      {categories.isPending ? (
        <Loading />
      ) : categories.isError ? (
        <ErrorMessage error={categories.error} onRetry={() => categories.refetch()} />
      ) : categories.data.length === 0 ? (
        <EmptyState title="Nenhuma categoria" action={<Button onClick={() => setEditing("new")}>Criar categoria</Button>} />
      ) : (
        <Card className="p-0 sm:p-0">
          <ul className="divide-y divide-line">
            {categories.data.map((c) => (
              <li key={c.id} className="flex flex-wrap items-center justify-between gap-2 px-4 py-3">
                <span className="flex items-center gap-3">
                  <span className="h-3 w-3 rounded-full border border-line" style={{ background: c.color ?? "#cbd5d1" }} aria-hidden="true" />
                  <span className="font-medium">{c.name}</span>
                  {c.isArchived && <span className="rounded-full bg-slate-100 px-2 py-0.5 text-xs font-semibold text-slate-600">Arquivada</span>}
                </span>
                {!c.isArchived && (
                  <span className="flex gap-2">
                    <Button variant="secondary" size="sm" onClick={() => setEditing(c)}>
                      Renomear
                    </Button>
                    <Button variant="ghost" size="sm" loading={archive.isPending && archive.variables === c.id} onClick={() => archive.mutate(c.id)}>
                      Arquivar
                    </Button>
                  </span>
                )}
              </li>
            ))}
          </ul>
        </Card>
      )}
      {editing && <CategoryModal category={editing === "new" ? null : editing} onClose={() => setEditing(null)} />}
    </div>
  );
}

function CategoryModal({ category, onClose }: { category: Category | null; onClose: () => void }) {
  const [name, setName] = useState(category?.name ?? "");
  const [color, setColor] = useState(category?.color ?? "#176B57");
  const qc = useQueryClient();
  const toast = useToast();
  const save = useMutation({
    mutationFn: () =>
      category
        ? api(`/categories/${category.id}`, { method: "PATCH", body: { name, color, icon: category.icon } })
        : api("/categories", { method: "POST", body: { name, color } }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["categories"] });
      toast("Categoria salva.");
      onClose();
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  return (
    <Modal
      open
      onClose={onClose}
      title={category ? "Editar categoria" : "Nova categoria"}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button type="submit" form="category-form" loading={save.isPending}>
            Salvar
          </Button>
        </>
      }
    >
      <form
        id="category-form"
        className="flex flex-col gap-4"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        {err && !err.fieldError("name") && <Alert tone="danger">{err.message}</Alert>}
        <InputField label="Nome" value={name} onChange={(e) => setName(e.target.value)} error={err?.fieldError("name")} required maxLength={60} />
        <InputField label="Cor" type="color" value={color} onChange={(e) => setColor(e.target.value)} error={err?.fieldError("color")} className="max-w-32" />
      </form>
    </Modal>
  );
}

// ---------- Fornecedores (RF-011/012) ----------

export function SuppliersPage() {
  const [showArchived, setShowArchived] = useState(false);
  const [search, setSearch] = useState("");
  const suppliers = useSuppliers(showArchived);
  const [editing, setEditing] = useState<Supplier | "new" | null>(null);
  const qc = useQueryClient();
  const toast = useToast();
  const archive = useMutation({
    mutationFn: (id: string) => api(`/suppliers/${id}/archive`, { method: "POST" }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["suppliers"] });
      toast("Fornecedor arquivado. As faturas associadas foram mantidas.");
    },
    onError: (e) => toast(errorText(e), "danger"),
  });
  const filtered = suppliers.data?.filter((s) => s.name.toLowerCase().includes(search.trim().toLowerCase())) ?? [];

  return (
    <div>
      <PageHeader title="Fornecedores" description="Prestadores de serviço e credores das suas contas." actions={<Button onClick={() => setEditing("new")}>Novo fornecedor</Button>} />
      <div className="mb-3 flex flex-wrap items-end gap-4">
        <InputField label="Pesquisar" type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Nome do fornecedor" className="w-full sm:w-72" />
        <label className="flex items-center gap-2 pb-2 text-sm">
          <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={showArchived} onChange={(e) => setShowArchived(e.target.checked)} />
          Mostrar arquivados
        </label>
      </div>
      {suppliers.isPending ? (
        <Loading />
      ) : suppliers.isError ? (
        <ErrorMessage error={suppliers.error} onRetry={() => suppliers.refetch()} />
      ) : filtered.length === 0 ? (
        <EmptyState
          title={search ? "Nenhum fornecedor encontrado" : "Nenhum fornecedor cadastrado"}
          description="Cadastre, por exemplo, a companhia de água, a distribuidora de energia e o provedor de internet."
          action={<Button onClick={() => setEditing("new")}>Cadastrar fornecedor</Button>}
        />
      ) : (
        <ul className="grid gap-3 *:min-w-0 sm:grid-cols-2 lg:grid-cols-3">
          {filtered.map((s) => (
            <li key={s.id}>
              <Card as="article" className={s.isArchived ? "opacity-70" : undefined}>
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <h2 className="truncate font-semibold">{s.name}</h2>
                    <p className="text-sm text-muted">{s.categoryName}</p>
                    {s.customerReferenceMasked && <p className="mt-1 text-xs text-muted">Cliente: {s.customerReferenceMasked}</p>}
                  </div>
                  {s.isArchived && <span className="rounded-full bg-slate-100 px-2 py-0.5 text-xs font-semibold text-slate-600">Arquivado</span>}
                </div>
                <div className="mt-4 flex flex-wrap gap-2">
                  <Link href={`/app/contas?supplierId=${s.id}`} className="rounded-lg px-3 py-1.5 text-sm font-medium text-brand-700 hover:bg-brand-50">
                    Ver contas
                  </Link>
                  {!s.isArchived && (
                    <>
                      <Button variant="secondary" size="sm" onClick={() => setEditing(s)}>
                        Editar
                      </Button>
                      <Button variant="ghost" size="sm" onClick={() => archive.mutate(s.id)} loading={archive.isPending && archive.variables === s.id}>
                        Arquivar
                      </Button>
                    </>
                  )}
                </div>
              </Card>
            </li>
          ))}
        </ul>
      )}
      {editing && <SupplierModal supplierId={editing === "new" ? null : editing.id} onClose={() => setEditing(null)} />}
    </div>
  );
}

function SupplierModal({ supplierId, onClose }: { supplierId: string | null; onClose: () => void }) {
  // Detalhe com referência de cliente revelada é carregado somente ao editar.
  const detail = useQuery({
    queryKey: ["supplier", supplierId],
    queryFn: () => api<Supplier>(`/suppliers/${supplierId}`),
    enabled: supplierId !== null,
    gcTime: 0,
  });
  if (supplierId && detail.isPending) {
    return (
      <Modal open onClose={onClose} title="Editar fornecedor">
        <Loading />
      </Modal>
    );
  }
  if (supplierId && detail.isError) {
    return (
      <Modal open onClose={onClose} title="Editar fornecedor">
        <ErrorMessage error={detail.error} />
      </Modal>
    );
  }
  const s = detail.data;
  return (
    <SupplierForm
      supplierId={supplierId}
      initial={{ name: s?.name ?? "", categoryId: s?.categoryId ?? "", customerReference: s?.customerReference ?? "", officialWebsite: s?.officialWebsite ?? "" }}
      onClose={onClose}
    />
  );
}

interface SupplierFormValues {
  name: string;
  categoryId: string;
  customerReference: string;
  officialWebsite: string;
}

function SupplierForm({ supplierId, initial, onClose }: { supplierId: string | null; initial: SupplierFormValues; onClose: () => void }) {
  const categories = useCategories();
  const [form, setForm] = useState(initial);
  const qc = useQueryClient();
  const toast = useToast();

  const save = useMutation({
    mutationFn: () => {
      const body = { ...form, categoryId: form.categoryId || null };
      return supplierId ? api(`/suppliers/${supplierId}`, { method: "PATCH", body }) : api("/suppliers", { method: "POST", body });
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["suppliers"] });
      toast("Fornecedor salvo.");
      onClose();
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;

  return (
    <Modal
      open
      onClose={onClose}
      title={supplierId ? "Editar fornecedor" : "Novo fornecedor"}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button type="submit" form="supplier-form" loading={save.isPending}>
            Salvar
          </Button>
        </>
      }
    >
      {(
        <form
          id="supplier-form"
          className="flex flex-col gap-4"
          onSubmit={(e) => {
            e.preventDefault();
            save.mutate();
          }}
        >
          {err && Object.keys(err.fieldErrors).length === 0 && <Alert tone="danger">{err.message}</Alert>}
          <InputField label="Nome" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} error={err?.fieldError("name")} required maxLength={120} />
          <SelectField
            label="Categoria padrão"
            value={form.categoryId}
            onChange={(e) => setForm({ ...form, categoryId: e.target.value })}
            options={(categories.data ?? []).map((c) => ({ value: c.id, label: c.name }))}
            placeholder="Selecione"
            error={err?.fieldError("categoryId")}
            required
          />
          <InputField
            label="Identificação de cliente / unidade consumidora (opcional)"
            value={form.customerReference}
            onChange={(e) => setForm({ ...form, customerReference: e.target.value })}
            error={err?.fieldError("customerReference")}
            hint="Exibida mascarada nas listagens."
            maxLength={80}
            autoComplete="off"
          />
          <InputField
            label="Website oficial (opcional)"
            type="url"
            value={form.officialWebsite}
            onChange={(e) => setForm({ ...form, officialWebsite: e.target.value })}
            error={err?.fieldError("officialWebsite")}
            hint="Somente endereços HTTPS. Confira se é o site oficial do fornecedor."
            placeholder="https://"
          />
        </form>
      )}
    </Modal>
  );
}

"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState, type FormEvent, type ReactNode } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { Alert, Button, Card, InputField } from "@/components/ui";
import { ApiError, api, resetCsrf } from "@/lib/api";

function AuthCard({ title, subtitle, children }: { title: string; subtitle?: string; children: ReactNode }) {
  return (
    <Card className="w-full max-w-md">
      <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
      {subtitle && <p className="mt-1 text-sm text-muted">{subtitle}</p>}
      <div className="mt-6">{children}</div>
    </Card>
  );
}

/** Aceita somente caminhos internos para evitar redirecionamento aberto (RNF-04). */
function safeNext(value: string | null): string {
  return value && value.startsWith("/app") && !value.startsWith("//") ? value : "/app/dashboard";
}

export function LoginForm() {
  const params = useSearchParams();
  const router = useRouter();
  const queryClient = useQueryClient();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setLoading(true);
    setError(null);
    try {
      await api("/auth/login", { method: "POST", body: { email, password } });
      resetCsrf();
      queryClient.clear();
      router.replace(safeNext(params.get("next")));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Não foi possível entrar.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <AuthCard title="Entrar" subtitle="Acesse suas contas e vencimentos.">
      <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
        {params.get("reset") === "1" && <Alert tone="success">Senha redefinida. Entre com a nova senha.</Alert>}
        {params.get("excluida") === "1" && <Alert tone="info">Sua solicitação de exclusão foi registrada e a sessão foi encerrada.</Alert>}
        {error && <Alert tone="danger">{error}</Alert>}
        <InputField label="E-mail" type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
        <InputField label="Senha" type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
        <Button type="submit" loading={loading}>
          Entrar
        </Button>
        <div className="flex flex-col gap-2 text-sm sm:flex-row sm:justify-between">
          <Link href="/recuperar-senha" className="font-medium text-brand-700 underline">
            Esqueci minha senha
          </Link>
          <Link href="/cadastro" className="font-medium text-brand-700 underline">
            Criar conta
          </Link>
        </div>
      </form>
    </AuthCard>
  );
}

export function RegisterForm() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [form, setForm] = useState({ name: "", email: "", password: "", acceptPolicy: false });
  const [error, setError] = useState<ApiError | null>(null);
  const [loading, setLoading] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setLoading(true);
    setError(null);
    try {
      await api("/auth/register", { method: "POST", body: form });
      resetCsrf();
      queryClient.clear();
      router.replace("/app/residencias?primeira=1");
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, "ERRO", "Não foi possível concluir o cadastro."));
    } finally {
      setLoading(false);
    }
  }

  return (
    <AuthCard title="Criar conta" subtitle="Organize água, luz, aluguel, internet e outras contas em um só lugar.">
      <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
        {error && Object.keys(error.fieldErrors).length === 0 && <Alert tone="danger">{error.message}</Alert>}
        <InputField label="Nome" autoComplete="name" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} error={error?.fieldError("name")} required />
        <InputField label="E-mail" type="email" autoComplete="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} error={error?.fieldError("email")} required />
        <InputField
          label="Senha"
          type="password"
          autoComplete="new-password"
          hint="Mínimo de 10 caracteres. Prefira uma frase longa."
          value={form.password}
          onChange={(e) => setForm({ ...form, password: e.target.value })}
          error={error?.fieldError("password")}
          required
        />
        <div>
          <label className="flex items-start gap-2 text-sm">
            <input type="checkbox" className="mt-1 h-4 w-4 accent-brand-600" checked={form.acceptPolicy} onChange={(e) => setForm({ ...form, acceptPolicy: e.target.checked })} />
            <span>
              Li e aceito a{" "}
              <Link href="/politica-de-privacidade" className="font-medium text-brand-700 underline" target="_blank">
                política de privacidade
              </Link>
              .
            </span>
          </label>
          {error?.fieldError("acceptPolicy") && <p className="mt-1 text-xs font-medium text-danger">{error.fieldError("acceptPolicy")}</p>}
        </div>
        <Button type="submit" loading={loading}>
          Criar conta
        </Button>
        <p className="text-sm">
          Já tem conta?{" "}
          <Link href="/login" className="font-medium text-brand-700 underline">
            Entrar
          </Link>
        </p>
      </form>
    </AuthCard>
  );
}

export function ForgotPasswordForm() {
  const [email, setEmail] = useState("");
  const [sent, setSent] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setLoading(true);
    setError(null);
    try {
      await api("/auth/forgot-password", { method: "POST", body: { email } });
      setSent(true);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Não foi possível enviar.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <AuthCard title="Recuperar senha" subtitle="Enviaremos um link de uso único, válido por 1 hora.">
      {sent ? (
        <div className="flex flex-col gap-4">
          <Alert tone="success">Se o e-mail estiver cadastrado, você receberá as instruções em instantes.</Alert>
          <p className="text-xs text-muted">Em desenvolvimento, as mensagens ficam na caixa local (Mailpit em http://localhost:8025 ou a pasta data/dev-mailbox da API).</p>
          <Link href="/login" className="text-sm font-medium text-brand-700 underline">
            Voltar ao login
          </Link>
        </div>
      ) : (
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          {error && <Alert tone="danger">{error}</Alert>}
          <InputField label="E-mail" type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
          <Button type="submit" loading={loading}>
            Enviar link
          </Button>
          <Link href="/login" className="text-sm font-medium text-brand-700 underline">
            Voltar ao login
          </Link>
        </form>
      )}
    </AuthCard>
  );
}

export function ResetPasswordForm() {
  const params = useSearchParams();
  const router = useRouter();
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [error, setError] = useState<ApiError | null>(null);
  const [localError, setLocalError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const email = params.get("email") ?? "";
  const token = params.get("token") ?? "";

  async function submit(e: FormEvent) {
    e.preventDefault();
    setLocalError(null);
    if (password !== confirm) {
      setLocalError("As senhas não coincidem.");
      return;
    }
    setLoading(true);
    setError(null);
    try {
      await api("/auth/reset-password", { method: "POST", body: { email, token, newPassword: password } });
      router.replace("/login?reset=1");
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, "ERRO", "Não foi possível redefinir."));
    } finally {
      setLoading(false);
    }
  }

  if (!email || !token) {
    return (
      <AuthCard title="Redefinir senha">
        <Alert tone="danger">Link incompleto. Solicite um novo link de recuperação.</Alert>
        <Link href="/recuperar-senha" className="mt-4 inline-block text-sm font-medium text-brand-700 underline">
          Solicitar novo link
        </Link>
      </AuthCard>
    );
  }

  return (
    <AuthCard title="Redefinir senha" subtitle={`Conta: ${email}`}>
      <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
        {error && Object.keys(error.fieldErrors).length === 0 && <Alert tone="danger">{error.message}</Alert>}
        <InputField label="Nova senha" type="password" autoComplete="new-password" hint="Mínimo de 10 caracteres." value={password} onChange={(e) => setPassword(e.target.value)} error={error?.fieldError("newPassword")} required />
        <InputField label="Confirme a nova senha" type="password" autoComplete="new-password" value={confirm} onChange={(e) => setConfirm(e.target.value)} error={localError ?? undefined} required />
        <Button type="submit" loading={loading}>
          Redefinir senha
        </Button>
      </form>
    </AuthCard>
  );
}

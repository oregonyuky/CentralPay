import Link from "next/link";

export default function NotFound() {
  return (
    <main className="flex min-h-screen flex-col items-center justify-center gap-3 p-6 text-center">
      <h1 className="text-2xl font-semibold">Página não encontrada</h1>
      <p className="text-muted">O endereço pode estar incorreto ou o recurso não está disponível.</p>
      <Link href="/app/dashboard" className="font-medium text-brand-700 underline">
        Voltar ao painel
      </Link>
    </main>
  );
}

import Link from "next/link";
import type { ReactNode } from "react";
import { Logo } from "@/components/app-shell";

export default function PublicLayout({ children }: { children: ReactNode }) {
  return (
    <div className="flex min-h-screen flex-col">
      <header className="flex h-16 items-center gap-2 px-6">
        <Link href="/login" className="flex items-center gap-2">
          <Logo />
          <span className="text-lg font-semibold text-brand-700">CentralPay</span>
        </Link>
      </header>
      <main className="flex flex-1 items-start justify-center px-4 py-8 sm:items-center">{children}</main>
      <footer className="px-6 py-4 text-center text-xs text-muted">
        <Link href="/politica-de-privacidade" className="underline">
          Política de privacidade
        </Link>
        {" · "}Nome provisório. A CentralPay não movimenta dinheiro.
      </footer>
    </div>
  );
}

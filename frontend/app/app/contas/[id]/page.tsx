import type { Metadata } from "next";
import { InvoiceDetailPage } from "@/features/invoices/invoice-detail";

export const metadata: Metadata = { title: "Detalhe da conta" };

export default async function Page({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return <InvoiceDetailPage id={id} />;
}

import type { Metadata } from "next";
import { NewInvoicePage } from "@/features/invoices/invoice-new";

export const metadata: Metadata = { title: "Nova conta" };

export default function Page() {
  return <NewInvoicePage />;
}

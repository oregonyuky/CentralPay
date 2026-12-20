import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { InvoiceListPage } from "@/features/invoices/invoice-list";

export const metadata: Metadata = { title: "Contas" };

export default function Page() {
  return (
    <Suspense fallback={<Loading />}>
      <InvoiceListPage />
    </Suspense>
  );
}

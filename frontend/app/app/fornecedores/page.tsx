import type { Metadata } from "next";
import { SuppliersPage } from "@/features/organization/organization-pages";

export const metadata: Metadata = { title: "Fornecedores" };

export default function Page() {
  return <SuppliersPage />;
}

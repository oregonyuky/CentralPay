import type { Metadata } from "next";
import { CategoriesPage } from "@/features/organization/organization-pages";

export const metadata: Metadata = { title: "Categorias" };

export default function Page() {
  return <CategoriesPage />;
}

import type { Metadata } from "next";
import { ImportsPage } from "@/features/imports/imports-pages";

export const metadata: Metadata = { title: "Importações" };

export default function Page() {
  return <ImportsPage />;
}

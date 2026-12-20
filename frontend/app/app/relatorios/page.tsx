import type { Metadata } from "next";
import { ReportsPage } from "@/features/settings/settings-pages";

export const metadata: Metadata = { title: "Relatórios" };

export default function Page() {
  return <ReportsPage />;
}

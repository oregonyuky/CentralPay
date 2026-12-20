import type { Metadata } from "next";
import { IntegrationsPage } from "@/features/settings/settings-pages";

export const metadata: Metadata = { title: "Integrações" };

export default function Page() {
  return <IntegrationsPage />;
}

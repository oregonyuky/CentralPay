import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { IntegrationsPage } from "@/features/settings/settings-pages";

export const metadata: Metadata = { title: "Integrações" };

export default function Page() {
  return (
    <Suspense fallback={<Loading />}>
      <IntegrationsPage />
    </Suspense>
  );
}

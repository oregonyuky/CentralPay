import type { Metadata } from "next";
import { Suspense } from "react";
import { ResidencesPage } from "@/features/organization/organization-pages";

export const metadata: Metadata = { title: "Residências" };

export default function Page() {
  return (
    <Suspense>
      <ResidencesPage />
    </Suspense>
  );
}

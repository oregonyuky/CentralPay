import type { Metadata } from "next";
import { ImportReviewPage } from "@/features/imports/imports-pages";

export const metadata: Metadata = { title: "Revisar importação" };

export default async function Page({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return <ImportReviewPage id={id} />;
}

import type { Metadata } from "next";
import { RecurrencesPage } from "@/features/recurrences/recurrences-page";

export const metadata: Metadata = { title: "Recorrências" };

export default function Page() {
  return <RecurrencesPage />;
}

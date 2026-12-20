import type { Metadata } from "next";
import { CalendarPage } from "@/features/dashboard/calendar-page";

export const metadata: Metadata = { title: "Calendário" };

export default function Page() {
  return <CalendarPage />;
}

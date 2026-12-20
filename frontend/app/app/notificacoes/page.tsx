import type { Metadata } from "next";
import { NotificationsPage } from "@/features/settings/settings-pages";

export const metadata: Metadata = { title: "Notificações" };

export default function Page() {
  return <NotificationsPage />;
}

import type { Metadata } from "next";
import { ForgotPasswordForm } from "@/features/auth/auth-forms";

export const metadata: Metadata = { title: "Recuperar senha" };

export default function ForgotPage() {
  return <ForgotPasswordForm />;
}

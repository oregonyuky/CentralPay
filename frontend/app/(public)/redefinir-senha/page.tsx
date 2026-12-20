import type { Metadata } from "next";
import { Suspense } from "react";
import { ResetPasswordForm } from "@/features/auth/auth-forms";

export const metadata: Metadata = { title: "Redefinir senha" };

export default function ResetPage() {
  return (
    <Suspense>
      <ResetPasswordForm />
    </Suspense>
  );
}

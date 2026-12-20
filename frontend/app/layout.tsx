import type { Metadata, Viewport } from "next";
import type { ReactNode } from "react";
import { Providers } from "@/components/providers";
import "./globals.css";

export const metadata: Metadata = {
  title: { default: "CentralPay", template: "%s · CentralPay" },
  description: "Central de contas e pagamentos domésticos.",
  robots: { index: false, follow: false },
};

export const viewport: Viewport = {
  themeColor: "#176B57",
  width: "device-width",
  initialScale: 1,
};

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="pt-BR">
      <body>
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}

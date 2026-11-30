import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { ProfileView } from "../profile/view";

export const metadata: Metadata = { title: "Configurações da conta" };

export default function SettingsPage() {
  return (
    <Suspense fallback={<Loading />}>
      <ProfileView tab="configuracoes" />
    </Suspense>
  );
}

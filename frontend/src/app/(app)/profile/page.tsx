import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { ProfileView } from "./view";

export const metadata: Metadata = { title: "Perfil do piloto" };

export default function ProfilePage() {
  return (
    <Suspense fallback={<Loading />}>
      <ProfileView tab="perfil" />
    </Suspense>
  );
}

import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { SessionDetailView } from "./view";

export const metadata: Metadata = { title: "Detalhes da sessão" };

export default function SessionDetailPage() {
  // The session id is runtime data (no generateStaticParams): read it inside a Suspense boundary.
  return (
    <Suspense fallback={<Loading />}>
      <SessionDetailView />
    </Suspense>
  );
}

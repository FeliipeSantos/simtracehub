import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { LapDetailView } from "./view";

export const metadata: Metadata = { title: "Detalhes da volta" };

export default function LapDetailPage() {
  // Session id and lap number are runtime data: read them inside a Suspense boundary.
  return (
    <Suspense fallback={<Loading />}>
      <LapDetailView />
    </Suspense>
  );
}

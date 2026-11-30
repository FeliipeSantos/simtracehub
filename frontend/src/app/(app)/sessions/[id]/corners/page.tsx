import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { CornersView } from "./view";

export const metadata: Metadata = { title: "Análise por curva" };

export default function CornersPage() {
  // The session id is runtime data: read it inside a Suspense boundary.
  return (
    <Suspense fallback={<Loading />}>
      <CornersView />
    </Suspense>
  );
}

import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { ProgressView } from "./view";

export const metadata: Metadata = { title: "Evolução" };

export default function ProgressPage() {
  return (
    <Suspense fallback={<Loading />}>
      <ProgressView />
    </Suspense>
  );
}

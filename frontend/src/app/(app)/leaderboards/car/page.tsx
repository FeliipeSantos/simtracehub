import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { LeaderboardCarView } from "./view";

export const metadata: Metadata = { title: "Classificação por carro" };

export default function Page() {
  // Mode, game, track and car live in the query string (runtime data): read them inside a Suspense boundary.
  return (
    <Suspense fallback={<Loading />}>
      <LeaderboardCarView />
    </Suspense>
  );
}

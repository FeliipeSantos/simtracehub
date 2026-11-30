import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { LeaderboardsView } from "./view";

export const metadata: Metadata = { title: "Classificações" };

export default function LeaderboardsPage() {
  // Filters live in the query string (runtime data): read them inside a Suspense boundary.
  return (
    <Suspense fallback={<Loading />}>
      <LeaderboardsView />
    </Suspense>
  );
}

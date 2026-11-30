import type { Metadata } from "next";
import { Suspense } from "react";
import { Loading } from "@/components/ui";
import { LeaderboardTrackView } from "./view";

export const metadata: Metadata = { title: "Classificações da pista" };

export default function Page() {
  // Mode, game, track and car live in the query string (runtime data): read them inside a Suspense boundary.
  return (
    <Suspense fallback={<Loading />}>
      <LeaderboardTrackView />
    </Suspense>
  );
}

import type { Metadata } from "next";
import { SessionsView } from "./view";

export const metadata: Metadata = { title: "Sessões" };

export default function SessionsPage() {
  return <SessionsView />;
}

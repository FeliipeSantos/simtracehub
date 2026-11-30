import type { Metadata } from "next";
import { LapsView } from "./view";

export const metadata: Metadata = { title: "Histórico de voltas" };

export default function LapsPage() {
  return <LapsView />;
}

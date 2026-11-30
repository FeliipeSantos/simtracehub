import type { Metadata } from "next";
import { DevicesView } from "./view";

export const metadata: Metadata = { title: "Dispositivos" };

export default function DevicesPage() {
  return <DevicesView />;
}

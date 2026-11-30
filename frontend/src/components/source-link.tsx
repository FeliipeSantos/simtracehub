import { connection } from "next/server";
import { Suspense } from "react";
import { sourceCodeUrl } from "@/lib/server/source-code";

/** Link to the source of the running version (AGPL-3.0, section 13). Hidden while SOURCE_CODE_URL is not set. */
export function SourceLink({ className }: { className?: string }) {
  return (
    <Suspense fallback={null}>
      <Anchor className={className} />
    </Suspense>
  );
}

async function Anchor({ className }: { className?: string }) {
  await connection(); // run-time setting
  const url = sourceCodeUrl();
  if (!url) return null;
  return (
    <a href={url} target="_blank" rel="noopener noreferrer" className={className}>
      Código-fonte (AGPL-3.0)
    </a>
  );
}

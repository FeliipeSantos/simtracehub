"use client";

import { Button } from "@/components/ui";

export default function AppError({ error, reset }: { error: Error & { digest?: string }; reset: () => void }) {
  return (
    <div className="rounded-xl border border-danger/30 bg-danger/5 p-6" role="alert">
      <p className="font-medium text-danger">Algo deu errado nesta página.</p>
      <p className="mt-1 text-sm text-muted">Tente novamente. Se persistir, informe o código abaixo.</p>
      {error.digest && <p className="mt-2 font-mono text-xs text-faint">{error.digest}</p>}
      <Button variant="secondary" className="mt-4" onClick={reset}>
        Tentar novamente
      </Button>
    </div>
  );
}

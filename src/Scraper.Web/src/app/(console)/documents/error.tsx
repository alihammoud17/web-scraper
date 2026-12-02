"use client";

import { ErrorState } from "@/components/states/error-state";

export default function Error({ error, reset }: { readonly error: Error & { digest?: string }; readonly reset: () => void }) {
  return <ErrorState error={error} reset={reset} what="The document list" />;
}

"use client";

import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { useState, type ReactNode } from "react";

/** TanStack Query for the live views: polls only while the tab is visible (the default for refetchInterval). */
export function QueryProvider({ children }: { readonly children: ReactNode }) {
  const [client] = useState(
    () => new QueryClient({ defaultOptions: { queries: { staleTime: 4_000, retry: 1, refetchOnWindowFocus: true } } }),
  );
  return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
}

/** fetch for the /bff routes: a 401 means the session ended, so the whole page goes through /session-expired. */
export async function fetchBff<T>(url: string): Promise<T> {
  const response = await fetch(url, { cache: "no-store", headers: { accept: "application/json" } });
  if (response.status === 401) {
    // A full navigation on purpose: /session-expired is a route handler that deletes the cookie and redirects, which a
    // client-side router.push (an RSC fetch) would not do.
    // eslint-disable-next-line @next/next/no-location-assign-relative-destination
    window.location.assign("/session-expired");
    throw new Error("Session expired.");
  }
  if (!response.ok) {
    throw new Error(`The console couldn't refresh (HTTP ${response.status}).`);
  }
  return (await response.json()) as T;
}

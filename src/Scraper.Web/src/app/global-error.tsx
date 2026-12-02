"use client";

/**
 * The last resort, when even the root layout failed: its own <html> and plain styles, since the app's CSS and providers
 * may be what broke.
 */
export default function GlobalError({ error, reset }: { readonly error: Error & { digest?: string }; readonly reset: () => void }) {
  return (
    <html lang="en">
      <body style={{ fontFamily: "system-ui, sans-serif", margin: "3rem auto", maxWidth: "60ch", padding: "0 1rem", lineHeight: 1.5 }}>
        <h1 style={{ fontSize: "1.5rem" }}>The console couldn&apos;t start this page</h1>
        <p>Something failed before the page could be drawn. Try again; if it keeps failing, check the web container&apos;s log.</p>
        {error.digest && <p style={{ fontFamily: "monospace", fontSize: "0.8rem" }}>Reference {error.digest}</p>}
        <button type="button" onClick={reset} style={{ padding: "0.4rem 0.9rem" }}>Try again</button>
      </body>
    </html>
  );
}

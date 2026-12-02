import type { NextConfig } from "next";

// output: 'standalone' produces a self-contained server (node server.js) for the small runtime image (Dockerfile).
const config: NextConfig = {
  output: "standalone",
  poweredByHeader: false,
  typedRoutes: true,
  reactStrictMode: true,
  // sharp (and its libvips binary, ~18 MB) serves only next/image optimization, which this UI doesn't use (no photos),
  // so it is kept out of the standalone output.
  images: { unoptimized: true },
  outputFileTracingExcludes: {
    "*": ["node_modules/sharp/**", "node_modules/@img/**", "node_modules/.pnpm/sharp@*/**", "node_modules/.pnpm/@img+*/**"],
  },
};

export default config;

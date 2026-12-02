# Next.js web UI (P11, ADR 0017). Build context: src/Scraper.Web (docker compose sets it).
# Three stages: install dependencies, build the standalone server, run it on a small non-root image.
# Node 26 (LTS) on Alpine; pnpm is installed explicitly because Node 25+ no longer bundles Corepack, and its version
# must equal "packageManager" in package.json.
ARG NODE_IMAGE=node:26-alpine3.24

FROM ${NODE_IMAGE} AS base
RUN npm install -g pnpm@12.25.1
WORKDIR /app
ENV NEXT_TELEMETRY_DISABLED=1

FROM base AS deps
COPY package.json pnpm-lock.yaml ./
RUN pnpm install --frozen-lockfile

FROM base AS build
COPY --from=deps /app/node_modules ./node_modules
COPY . .
RUN pnpm build

# output: 'standalone' traces only the files the server needs; static assets are copied next to it.
FROM ${NODE_IMAGE} AS runtime
WORKDIR /app
ENV NODE_ENV=production \
    NEXT_TELEMETRY_DISABLED=1 \
    PORT=8080 \
    HOSTNAME=0.0.0.0
COPY --from=build --chown=node:node /app/.next/standalone ./
COPY --from=build --chown=node:node /app/.next/static ./.next/static
COPY --from=build --chown=node:node /app/public ./public
# The official image's built-in non-root user.
USER node
EXPOSE 8080
CMD ["node", "server.js"]

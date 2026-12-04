# Production image for the three front apps: builds office, driver and platform admin against the real API
# (no mocks) and serves them as static files from one small Caddy.
#   :8081 → office app      :8082 → driver PWA      :8083 → platform admin (admin.svercer.com)
# The shared Caddy on the server terminates HTTPS, sends /api/* to tms-api and everything else here.

FROM node:22-alpine AS build
WORKDIR /src
RUN corepack enable
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
COPY apps/office/package.json apps/office/
COPY apps/driver/package.json apps/driver/
COPY apps/admin/package.json apps/admin/
COPY packages/api-client/package.json packages/api-client/
COPY packages/ui/package.json packages/ui/
RUN pnpm install --frozen-lockfile
COPY . .
# Real API, no MSW.
ENV VITE_API_MOCKS=false
RUN pnpm build

FROM caddy:2-alpine
COPY --from=build /src/apps/office/dist /srv/office
COPY --from=build /src/apps/driver/dist /srv/driver
COPY --from=build /src/apps/admin/dist /srv/admin
COPY Caddyfile.static /etc/caddy/Caddyfile
EXPOSE 8081 8082 8083

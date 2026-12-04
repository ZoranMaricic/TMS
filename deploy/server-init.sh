#!/usr/bin/env bash
# One-time preparation of the server for TMS. Run as the deploy user:
#   scp deploy/server-init.sh deploy@2.29.145.243:~/tms-init.sh
#   ssh deploy@2.29.145.243 "bash ~/tms-init.sh <github-user>"
#
# - creates the "tms" role in the shared Postgres. Unlike izdah/xplat it may create databases and roles,
#   because TMS keeps one database and one restricted login role per company (tms_platform, tms_demo, ...).
# - writes /opt/apps/tms/.env with generated secrets
# Needs the shared Caddy set up for per-app configs (izdah's server-init.sh did that).
set -euo pipefail

GH_OWNER="${1:-}"
if [[ -z "$GH_OWNER" ]]; then
  echo "Usage: bash tms-init.sh <github-user-or-org>  (owner of the TMS repo)"; exit 1
fi
GH_OWNER="$(echo "$GH_OWNER" | tr '[:upper:]' '[:lower:]')"

cd /opt/apps
if ! grep -q 'import /etc/caddy/sites/\*.caddy' caddy/Caddyfile; then
  echo "Caddy isn't set up for per-app configs yet (run izdah's server-init.sh first)."; exit 1
fi

mkdir -p tms
if [[ -f tms/.env ]]; then
  echo "/opt/apps/tms/.env already exists, leaving it alone."; exit 0
fi

DB_PASS="$(openssl rand -hex 24)"
PLATFORM_KEY="$(openssl rand -hex 32)"

echo "==> Postgres: create the tms role (CREATEDB, CREATEROLE)"
docker compose exec -T postgres psql -U postgres -v ON_ERROR_STOP=1 \
  -c "CREATE ROLE tms LOGIN CREATEDB CREATEROLE PASSWORD '$DB_PASS';"

cat > tms/.env <<EOF
IMAGE_PREFIX=ghcr.io/$GH_OWNER
POSTGRES_PASSWORD=$DB_PASS
# Platform API key (/platform/*: create companies, reset demo). Server-side only, never in the browser.
PLATFORM_ADMIN_KEY=$PLATFORM_KEY
# Partner demo: demo company "Primer firma d.o.o." with demo users and a resettable demo database.
# For real customers set both to false.
DEMO_ENABLED=true
DEMO_RESET_ENABLED=true
EOF
chmod 600 tms/.env

echo
echo "==> Done. Server is ready for the first TMS deploy."
echo "Reset the demo data later with:"
echo "  cd /opt/apps/tms && docker compose exec -T web wget -qO- --post-data= --header=\"X-Platform-Key: \$(grep PLATFORM_ADMIN_KEY .env | cut -d= -f2)\" http://tms-api:8080/platform/demo/reset"

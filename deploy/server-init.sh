#!/usr/bin/env bash
# One-time preparation of the server for TMS. Run as the deploy user:
#   scp deploy/server-init.sh deploy/caddy-on-demand.sh deploy@2.29.145.243:~/
#   ssh deploy@2.29.145.243 "bash ~/server-init.sh <github-user> <platform-admin-email>"
#
# - creates the "tms" role in the shared Postgres. Unlike izdah/xplat it may create databases and roles,
#   because TMS keeps one database and one restricted login role per company (tms_platform, tms_demo, ...).
# - writes /opt/apps/tms/.env with generated secrets and the first platform admin (password printed ONCE)
# - enables on-demand TLS in the shared Caddy for company hosts (caddy-on-demand.sh)
# A server that already runs TMS uses platform-admin-init.sh instead.
# Needs the shared Caddy set up for per-app configs (izdah's server-init.sh did that).
set -euo pipefail

GH_OWNER="${1:-}"
ADMIN_EMAIL="${2:-}"
if [[ -z "$GH_OWNER" || -z "$ADMIN_EMAIL" ]]; then
  echo "Usage: bash server-init.sh <github-user-or-org> <platform-admin-email>"; exit 1
fi
HERE="$(cd "$(dirname "$0")" && pwd)"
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
ADMIN_PASS="$(openssl rand -base64 18 | tr -d '/+=' | cut -c1-16)Aa1!"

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
# First platform admin (admin.svercer.com). Created at API startup only while no platform admin exists;
# change the password in the admin app after the first sign-in.
PLATFORM_ADMIN_EMAIL=$ADMIN_EMAIL
PLATFORM_ADMIN_PASSWORD=$ADMIN_PASS
EOF
chmod 600 tms/.env

bash "$HERE/caddy-on-demand.sh"

echo
echo "==> Done. Server is ready for the first TMS deploy."
echo
echo "First platform admin (save this now, it is shown only once):"
echo "  URL:      https://admin.svercer.com"
echo "  Email:    $ADMIN_EMAIL"
echo "  Password: $ADMIN_PASS"
echo "Reset the demo data later with:"
echo "  cd /opt/apps/tms && docker compose exec -T web wget -qO- --post-data= --header=\"X-Platform-Key: \$(grep PLATFORM_ADMIN_KEY .env | cut -d= -f2)\" http://tms-api:8080/platform/demo/reset"

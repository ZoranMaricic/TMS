#!/usr/bin/env bash
# One-time upgrade of a server that already runs TMS, for the platform admin app (admin.svercer.com)
# and automatic company hosts (<key>.svercer.com). Run as the deploy user:
#   scp deploy/platform-admin-init.sh deploy/caddy-on-demand.sh deploy@2.29.145.243:~/
#   ssh deploy@2.29.145.243 "bash ~/platform-admin-init.sh <admin-email>"
#
# - adds the first platform admin to /opt/apps/tms/.env and prints its password ONCE
# - enables on-demand TLS in the shared Caddy (see caddy-on-demand.sh)
# Then push to main (or re-run Deploy): the API creates the admin on startup.
set -euo pipefail

ADMIN_EMAIL="${1:-}"
if [[ -z "$ADMIN_EMAIL" ]]; then
  echo "Usage: bash platform-admin-init.sh <admin-email>"; exit 1
fi
HERE="$(cd "$(dirname "$0")" && pwd)"
ENV=/opt/apps/tms/.env
[[ -f "$ENV" ]] || { echo "$ENV not found: run server-init.sh first."; exit 1; }

if grep -q '^PLATFORM_ADMIN_EMAIL=' "$ENV"; then
  echo "A platform admin is already configured in $ENV, leaving it alone."
else
  ADMIN_PASS="$(openssl rand -base64 18 | tr -d '/+=' | cut -c1-16)Aa1!"
  cat >> "$ENV" <<EOF
# First platform admin (admin.svercer.com). Created at API startup only while no platform admin exists;
# change the password in the admin app after the first sign-in.
PLATFORM_ADMIN_EMAIL=$ADMIN_EMAIL
PLATFORM_ADMIN_PASSWORD=$ADMIN_PASS
EOF
  echo "First platform admin (save this now, it is shown only once):"
  echo "  URL:      https://admin.svercer.com"
  echo "  Email:    $ADMIN_EMAIL"
  echo "  Password: $ADMIN_PASS"
  echo
fi

bash "$HERE/caddy-on-demand.sh"
echo
echo "==> Done. Push to main (or re-run Deploy) to start the admin app."

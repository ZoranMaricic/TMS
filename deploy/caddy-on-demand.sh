#!/usr/bin/env bash
# Adds the global on-demand TLS option to the shared Caddy (/opt/apps/caddy/Caddyfile) so Caddy can issue
# certificates for company hosts (<key>.svercer.com) on their first visit, after asking the TMS API.
# Safe to run more than once. Keeps a backup and restores it if Caddy rejects the new config.
# Called by server-init.sh and platform-admin-init.sh; run in /opt/apps as the deploy user.
set -euo pipefail

cd /opt/apps
FILE=caddy/Caddyfile
ASK='http://tms-api:8080/platform/tls/allowed'

if grep -q 'on_demand_tls' "$FILE"; then
  echo "Caddy already has an on_demand_tls option, leaving it alone:"
  grep -n -A3 'on_demand_tls' "$FILE"
  exit 0
fi

BACKUP="$FILE.bak-$(date +%Y%m%d%H%M%S)"
cp "$FILE" "$BACKUP"

# First line that is not empty and not a comment: "{" means a global options block already exists.
FIRST="$(grep -n -v -E '^[[:space:]]*(#.*)?$' "$FILE" | head -1 || true)"
if [[ "${FIRST#*:}" =~ ^[[:space:]]*\{[[:space:]]*$ ]]; then
  LINE="${FIRST%%:*}"
  awk -v n="$LINE" -v ask="$ASK" 'NR==n {print; print "\ton_demand_tls {"; print "\t\task " ask; print "\t}"; next} {print}' "$BACKUP" > "$FILE"
else
  { printf '{\n\ton_demand_tls {\n\t\task %s\n\t}\n}\n\n' "$ASK"; cat "$BACKUP"; } > "$FILE"
fi

echo "==> Caddy: validating the new config"
if docker exec apps-caddy-1 caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile >/dev/null 2>&1; then
  docker exec apps-caddy-1 caddy reload --config /etc/caddy/Caddyfile --adapter caddyfile
  echo "On-demand TLS enabled (backup: $BACKUP)."
else
  cp "$BACKUP" "$FILE"
  echo "Caddy rejected the change; restored $BACKUP. Nothing changed. Validation output:"
  docker exec apps-caddy-1 caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile || true
  exit 1
fi

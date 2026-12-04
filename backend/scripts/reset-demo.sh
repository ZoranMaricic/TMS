#!/usr/bin/env bash
# Reseed the demo company (drop + migrate + seed tms_demo) on a running API, without restarting it.
# Usage: backend/scripts/reset-demo.sh [api-url]      env: TMS_PLATFORM_KEY (default dev-platform-key)
set -euo pipefail
API="${1:-${TMS_API_URL:-http://localhost:5090}}"
KEY="${TMS_PLATFORM_KEY:-dev-platform-key}"
curl --fail-with-body -sS -X POST "$API/platform/demo/reset" -H "X-Platform-Key: $KEY"
echo

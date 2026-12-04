# Deploying TMS

Production runs on the Hetzner server (2.29.145.243) next to the shared Caddy + Postgres in `/opt/apps`, like izdah and xplat.

| URL | Where |
|---|---|
| https://svercer.com, https://www.svercer.com | presentational website (`website/`), static, on Hetzner konsoleH |
| https://app.svercer.com | office app; `/api/*` goes to the API |
| https://driver.svercer.com | driver PWA; `/api/*` goes to the API |
| https://admin.svercer.com | platform admin app (companies, platform admins, demo reset); `/api/platform/*` is served only here |
| https://&lt;key&gt;.svercer.com | office app of company `<key>` (created in the admin app) |
| https://&lt;key&gt;-driver.svercer.com | driver app of company `<key>` |

The API has no public host of its own: each app calls `/api` on its own origin, because cookie login with antiforgery needs that. Company hosts need no DNS or Caddy change per company: a wildcard DNS record points them at the server, and Caddy issues a certificate on the first visit after asking the API (`/platform/tls/allowed`) whether the host belongs to an active company. The key-based `/platform/*` endpoints are never routed by Caddy and are reachable from the server only. Swagger/ReDoc are off in production.

Every push to `main` (except website/docs-only changes) builds `tms-api` and `tms-web` in GitHub Actions, pushes them to `ghcr.io`, and restarts them on the server.

## One-time setup

1. **DNS at GoDaddy** (svercer.com → DNS → Manage DNS): delete the default "Parked" `@` record, then add A records:
   - `@` → konsoleH IP of your web hosting (shown in konsoleH), `www` → same (or CNAME `www` → `svercer.com`)
   - `app`, `driver`, `admin` → `2.29.145.243`
   - `*` (wildcard, for company hosts) → `2.29.145.243`
2. **Server:** `scp deploy/server-init.sh deploy/caddy-on-demand.sh deploy@2.29.145.243:~/ && ssh deploy@2.29.145.243 "bash ~/server-init.sh <github-user> <platform-admin-email>"`. It prints the first platform admin's password once.
3. **Deploy key** (on your Mac):
   ```bash
   ssh-keygen -t ed25519 -f ~/.ssh/tms_deploy -N "" -C "github-actions-tms"
   ssh-copy-id -i ~/.ssh/tms_deploy.pub deploy@2.29.145.243
   ```
4. **GitHub repo secrets** (Settings → Secrets and variables → Actions):
   - `DEPLOY_HOST` = `2.29.145.243`
   - `DEPLOY_SSH_KEY` = contents of `~/.ssh/tms_deploy` (the private key)
5. Push to `main`, or run **Deploy** from the Actions tab.
6. **Website on konsoleH:** `cd website && pnpm install && pnpm build`, then in konsoleH add svercer.com to the hosting, upload the contents of `website/dist` over SFTP into its document root, and enable the free Let's Encrypt certificate.

## Upgrading a server that already runs TMS (platform admin)

Do this **before** pushing the platform admin release; the deploy refuses a Caddy config that needs on-demand TLS until it is enabled (and restores the previous one):

```bash
scp deploy/platform-admin-init.sh deploy/caddy-on-demand.sh deploy@2.29.145.243:~/
ssh deploy@2.29.145.243 "bash ~/platform-admin-init.sh <admin-email>"
```

It adds the first platform admin to `/opt/apps/tms/.env` (password printed once) and adds `on_demand_tls { ask http://tms-api:8080/platform/tls/allowed }` to the shared `/opt/apps/caddy/Caddyfile`, keeping a backup and restoring it if Caddy rejects the change. Then add the `admin` and `*` DNS records and push.

## Demo for partners

`DEMO_ENABLED=true` in `/opt/apps/tms/.env` creates the demo company "Primer firma d.o.o." on app/driver.svercer.com with the users from `backend/seed/demo-users.json`. Their password is in the repo, so treat it as a public demo only. For real customers set `DEMO_ENABLED=false` and `DEMO_RESET_ENABLED=false`, and create companies in the admin app.

Reset the demo data (drops and reseeds `tms_demo` only):

```bash
ssh deploy@2.29.145.243 'cd /opt/apps/tms && docker compose exec -T web wget -qO- --post-data= --header="X-Platform-Key: $(grep PLATFORM_ADMIN_KEY .env | cut -d= -f2)" http://tms-api:8080/platform/demo/reset'
```

## Day to day

- Logs: `ssh deploy@2.29.145.243 "cd /opt/apps/tms && docker compose logs -f --tail 100"`
- Restart: `ssh deploy@2.29.145.243 "cd /opt/apps/tms && docker compose restart"`
- Roll back: re-run an older successful **Deploy** run in the Actions tab.
- Secrets: `/opt/apps/tms/.env` on the server (never in git).

## Database backups

TMS has one database per company plus `tms_platform`. Hetzner server backups cover the whole disk daily. For database-level dumps:

```bash
ssh deploy@2.29.145.243 'for db in $(docker exec apps-postgres-1 psql -U postgres -Atc "select datname from pg_database where datname like '"'"'tms_%'"'"'"); do docker exec apps-postgres-1 pg_dump -U postgres -Fc $db > ~/backup-$db-$(date +%F).dump; done'
```

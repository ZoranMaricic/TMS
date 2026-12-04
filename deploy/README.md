# Deploying TMS

Production runs on the Hetzner server (2.29.145.243) next to the shared Caddy + Postgres in `/opt/apps`, like izdah and xplat.

| URL | Where |
|---|---|
| https://svercer.com, https://www.svercer.com | presentational website (`website/`), static, on Hetzner konsoleH |
| https://app.svercer.com | office app; `/api/*` goes to the API |
| https://driver.svercer.com | driver PWA; `/api/*` goes to the API |

The API has no public host of its own: each app calls `/api` on its own origin, because cookie login with antiforgery needs that. `/platform/*` (create companies, reset demo) is not routed by Caddy and is reachable from the server only. Swagger/ReDoc are off in production.

Every push to `main` (except website/docs-only changes) builds `tms-api` and `tms-web` in GitHub Actions, pushes them to `ghcr.io`, and restarts them on the server.

## One-time setup

1. **DNS at GoDaddy** (svercer.com → DNS → Manage DNS): delete the default "Parked" `@` record, then add A records:
   - `@` → konsoleH IP of your web hosting (shown in konsoleH), `www` → same (or CNAME `www` → `svercer.com`)
   - `app` → `2.29.145.243`
   - `driver` → `2.29.145.243`
2. **Server:** `scp deploy/server-init.sh deploy@2.29.145.243:~/tms-init.sh && ssh deploy@2.29.145.243 "bash ~/tms-init.sh <github-user>"`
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

## Demo for partners

`DEMO_ENABLED=true` in `/opt/apps/tms/.env` creates the demo company "Primer firma d.o.o." on app/driver.svercer.com with the users from `backend/seed/demo-users.json`. Their password is in the repo, so treat it as a public demo only. For real customers set `DEMO_ENABLED=false` and `DEMO_RESET_ENABLED=false`, and create companies through the platform API.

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

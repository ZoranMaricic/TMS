const api = () => process.env.TMS_API_URL ?? 'http://localhost:5090';
const platformKey = () => process.env.TMS_PLATFORM_KEY ?? 'dev-platform-key';
const up = async () => (await fetch(`${api()}/api/auth/antiforgery`).catch(() => null))?.ok ?? false;

/**
 * The live flows change demo data, so a repeat run needs a fresh seed. With TMS_E2E_RESET=1 this calls the
 * backend's dev/test endpoint `POST /platform/demo/reset` (drops, migrates and reseeds `tms_demo` only; the API
 * keeps running). Without it the suite runs against the current state.
 */
export default async function globalSetup() {
  if (!(await up())) throw new Error(`Backend not reachable at ${api()}. Start it (backend/README.md) before pnpm test:e2e:live.`);
  if (process.env.TMS_E2E_RESET !== '1') {
    console.warn('[e2e-live] TMS_E2E_RESET not set — running against the current database state (a repeat run needs a reset).');
    return;
  }
  const res = await fetch(`${api()}/platform/demo/reset`, { method: 'POST', headers: { 'X-Platform-Key': platformKey() } });
  if (!res.ok) throw new Error(`Demo reset failed: ${res.status} ${await res.text()}`);
  const info = (await res.json()) as { demoToday?: string; durationMs?: number };
  console.log(`[e2e-live] demo database reseeded (demo today ${info.demoToday ?? '?'}, ${info.durationMs ?? '?'} ms)`);
  // read models catch up about 2 s after writes
  await new Promise((r) => setTimeout(r, 2500));
}

// Runs orval only when the backend contract exists, with a clear message otherwise.
import { existsSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const spec = fileURLToPath(new URL('../../../../backend/openapi.json', import.meta.url));
if (!existsSync(spec)) {
  console.warn(`[api-client] ${spec} not found — keeping hand-written types and MSW mocks.\n` +
    'Build the backend (it writes openapi.json) and run `pnpm api:generate` again.');
  process.exit(0);
}
const r = spawnSync('pnpm', ['exec', 'orval', '--config', 'orval.config.ts'], { stdio: 'inherit', cwd: fileURLToPath(new URL('..', import.meta.url)) });
process.exit(r.status ?? 1);

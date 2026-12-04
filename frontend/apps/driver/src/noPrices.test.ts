import { createMockServer, resetDb } from '@tms/api-client/mocks/node';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';

const server = createMockServer();
beforeAll(() => {
  resetDb();
  server.listen();
});
afterAll(() => server.close());

const PRICE_KEYS = ['amount', 'currency', 'price', 'total', 'margin', 'invoice'];

function keysDeep(v: unknown, out: string[] = []): string[] {
  if (Array.isArray(v)) v.forEach((x) => keysDeep(x, out));
  else if (v && typeof v === 'object')
    for (const [k, x] of Object.entries(v)) {
      out.push(k);
      keysDeep(x, out);
    }
  return out;
}

describe('driver app never shows prices', () => {
  it('driver API payloads contain no money fields', async () => {
    const base = location.origin;
    const urls = ['/api/driver/me', '/api/driver/trips', '/api/driver/trips/T-0410', '/api/driver/stops/st-3'];
    for (const u of urls) {
      const body = await (await fetch(base + u)).json();
      const keys = keysDeep(body).map((k) => k.toLowerCase());
      expect(
        keys.filter((k) => PRICE_KEYS.includes(k)),
        u,
      ).toEqual([]);
    }
  });

  it('driver source never formats money', () => {
    const src = dirname(fileURLToPath(import.meta.url));
    const walk = (d: string): string[] => readdirSync(d).flatMap((f) => (statSync(join(d, f)).isDirectory() ? walk(join(d, f)) : [join(d, f)]));
    const offenders = walk(src)
      .filter((f) => /\.tsx?$/.test(f) && !f.endsWith('.test.ts'))
      .filter((f) => /formatMoney|MoneyText|AmountWithSource|useOrder\b|useInvoice/.test(readFileSync(f, 'utf8')));
    expect(offenders).toEqual([]);
  });
});

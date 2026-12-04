import type { APIRequestContext, Page } from '@playwright/test';

export const USERS = {
  dispatcher: 'ana.markovic@primer.example',
  sales: 'stefan.jovanovic@primer.example',
  accountant: 'jelena.ilic@primer.example',
  manager: 'milan.djordjevic@primer.example',
  driver: 'milos.petrovic@primer.example',
} as const;
// Seeded demo password from backend/seed/demo-users.json (local demo database only).
const PASSWORD = 'Demo123!';

async function xsrf(page: Page): Promise<string> {
  const c = (await page.context().cookies()).find((x) => x.name === 'XSRF-TOKEN');
  return c ? decodeURIComponent(c.value) : '';
}

/** Signs in through the API (same cookies as the page) and sets the UI language. */
export async function signIn(page: Page, user: keyof typeof USERS, base: string, lang: 'sr-Latn' | 'en' = 'en') {
  await page.goto(`${base}/settings`);
  await page.evaluate((l) => localStorage.setItem('tms-lang', l), lang);
  await page.request.get(`${base}/api/auth/antiforgery`);
  await page.request.post(`${base}/api/auth/logout`, { headers: { 'X-XSRF-TOKEN': await xsrf(page) } });
  await page.request.get(`${base}/api/auth/antiforgery`);
  const res = await page.request.post(`${base}/api/auth/login`, {
    headers: { 'X-XSRF-TOKEN': await xsrf(page) },
    data: { email: USERS[user], password: PASSWORD },
  });
  if (!res.ok()) throw new Error(`login ${user} failed: ${res.status()} ${await res.text()}`);
  await page.request.get(`${base}/api/auth/antiforgery`);
}

/** JSON call through the app origin (proxy), with the antiforgery header. */
export async function api<T>(page: Page, base: string, method: 'GET' | 'POST' | 'PUT', path: string, data?: unknown): Promise<T> {
  const req: APIRequestContext = page.request;
  const res = await req.fetch(`${base}${path}`, { method, data, headers: { 'X-XSRF-TOKEN': await xsrf(page) } });
  if (!res.ok()) throw new Error(`${method} ${path} → ${res.status()} ${await res.text()}`);
  return (res.status() === 204 ? undefined : await res.json()) as T;
}

/** MSW handlers for the platform admin API (apps/admin). Same shapes and codes as backend/openapi.json `/api/platform/*`. */
import { delay, http, HttpResponse, type JsonBodyType } from 'msw';
import { HOST_PATTERN, PLATFORM_PATHS, tenantHosts, tenantKeyProblem, type PlatformAdmin, type PlatformMe, type Tenant } from '../platform';
import { mockConfig } from './config';

/** Dev-only mock credentials (MSW in the browser; never a real account). */
export const MOCK_PLATFORM_ADMIN = { email: 'admin@svercer.example', password: 'Platforma-2026!' };
const SUFFIX = 'svercer.com';
const MIN_PASSWORD = 8;

interface State {
  meId: string | null;
  passwords: Record<string, string>;
  admins: PlatformAdmin[];
  tenants: Tenant[];
  demoResets: number;
  demoResetEnabled: boolean;
}
const t = (key: string, name: string, userCount: number, createdAt: string, deactivated = false): Tenant => {
  const h = tenantHosts(key, SUFFIX);
  return {
    key,
    name,
    hosts: [h.driver, h.office].sort(),
    status: deactivated ? 'deactivated' : 'active',
    createdAt,
    deactivatedAt: deactivated ? '2026-11-20T10:00:00Z' : null,
    databaseName: `tms_${key.replace(/-/g, '_')}`,
    isDemo: key === 'demo',
    userCount,
    activeUserCount: deactivated ? 0 : userCount,
  };
};
function initial(): State {
  return {
    meId: null,
    passwords: { [MOCK_PLATFORM_ADMIN.email]: MOCK_PLATFORM_ADMIN.password },
    admins: [
      { id: 'pa-1', email: MOCK_PLATFORM_ADMIN.email, displayName: 'Platform Admin', createdAt: '2026-10-01T08:00:00Z', lastLoginAt: '2026-12-03T16:40:00Z', lockedUntil: null },
      { id: 'pa-2', email: 'ops@svercer.example', displayName: 'Operativa', createdAt: '2026-11-12T09:30:00Z', lastLoginAt: null, lockedUntil: null },
    ],
    tenants: [
      t('demo', 'Primer firma d.o.o.', 7, '2026-10-01T08:00:00Z'),
      t('petrovic', 'Petrović Trans d.o.o.', 12, '2026-11-04T10:15:00Z'),
      t('drina', 'Drina Express d.o.o.', 4, '2026-11-18T14:02:00Z'),
      t('stari-prevoz', 'Stari Prevoz d.o.o.', 2, '2026-10-21T07:45:00Z', true),
    ],
    demoResets: 0,
    demoResetEnabled: true,
  };
}
let st = initial();
export const resetPlatformMock = (o: { demoResetEnabled?: boolean } = {}) => {
  st = initial();
  if (o.demoResetEnabled !== undefined) st.demoResetEnabled = o.demoResetEnabled;
};
/** Test helper: start signed in as the mock platform admin. */
export const signInPlatformMock = () => {
  st.meId = 'pa-1';
};
const me = (): PlatformMe | null => {
  const a = st.admins.find((x) => x.id === st.meId);
  return a ? { id: a.id, email: a.email, displayName: a.displayName, lastLoginAt: a.lastLoginAt, tenantHostSuffix: SUFFIX, demoResetEnabled: st.demoResetEnabled } : null;
};

const wait = () => (mockConfig.latency ? delay(mockConfig.latency) : Promise.resolve());
const ok = (body: JsonBodyType, status = 200) => HttpResponse.json(body, { status });
const problem = (status: number, code: string, params: Record<string, string | number> = {}) =>
  HttpResponse.json({ type: `https://tms.example/problems/${code}`, status, title: code, code, params } as JsonBodyType, { status, headers: { 'Content-Type': 'application/problem+json' } });
const body = async <T>(r: Request) => ((await r.json().catch(() => ({}))) as T) ?? ({} as T);
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const guard = () => (st.meId ? null : problem(401, 'unauthenticated'));
const find = (key: unknown) => st.tenants.find((y) => y.key === key);
const json = (x: unknown) => x as JsonBodyType;

/** Validates hosts the way the server does; returns a problem response or the normalised list. */
function checkHosts(hosts: string[], selfKey: string | null) {
  const list = [...new Set(hosts.map((h) => h.trim().toLowerCase()).filter(Boolean))];
  if (!list.length) return problem(422, 'hosts_required');
  const bad = list.find((h) => !HOST_PATTERN.test(h));
  if (bad) return problem(422, 'invalid_host', { host: bad });
  const taken = list.find((h) => st.tenants.some((o) => o.key !== selfKey && o.hosts.includes(h)));
  if (taken) return problem(409, 'host_taken', { host: taken });
  return list.sort();
}

export const platformHandlers = [
  http.get(PLATFORM_PATHS.antiforgery, () => ok({ token: 'mock' })),
  http.post(PLATFORM_PATHS.login, async ({ request }) => {
    await wait();
    const b = await body<{ email?: string; password?: string }>(request);
    const email = (b.email ?? '').trim().toLowerCase();
    if (!email || st.passwords[email] !== b.password) return problem(401, 'invalid_credentials');
    const a = st.admins.find((x) => x.email === email)!;
    a.lastLoginAt = new Date().toISOString();
    st.meId = a.id;
    return ok(json({ admin: me(), antiforgeryToken: 'mock' }));
  }),
  http.post(PLATFORM_PATHS.logout, () => {
    st.meId = null;
    return new HttpResponse(null, { status: 204 });
  }),
  http.get(PLATFORM_PATHS.me, async () => {
    await wait();
    return guard() ?? ok(json(me()));
  }),
  http.post(PLATFORM_PATHS.changePassword, async ({ request }) => {
    await wait();
    const g = guard();
    if (g) return g;
    const email = me()!.email;
    const b = await body<{ currentPassword?: string; newPassword?: string }>(request);
    if (st.passwords[email] !== b.currentPassword) return problem(422, 'current_password_invalid');
    if ((b.newPassword ?? '').length < MIN_PASSWORD) return problem(422, 'weak_password', { minLength: MIN_PASSWORD });
    st.passwords[email] = b.newPassword!;
    return new HttpResponse(null, { status: 204 });
  }),

  http.get(PLATFORM_PATHS.tenants, async () => {
    await wait();
    return guard() ?? ok(json(st.tenants));
  }),
  http.post(PLATFORM_PATHS.tenants, async ({ request }) => {
    await wait();
    const g = guard();
    if (g) return g;
    const b = await body<{ key?: string; name?: string; hosts?: string[] | null; admin?: { email?: string; displayName?: string; password?: string } }>(request);
    const key = (b.key ?? '').trim();
    const kp = tenantKeyProblem(key, st.tenants.map((x) => x.key));
    if (kp === 'tenant_exists') return problem(409, kp, { key });
    if (kp) return problem(422, kp === 'tenant_key_required' ? 'invalid_tenant_key' : kp, { key });
    if (!b.name?.trim()) return problem(422, 'name_required');
    if (!EMAIL.test(b.admin?.email ?? '')) return problem(422, 'invalid_email', { email: b.admin?.email ?? '' });
    if ((b.admin?.password ?? '').length < MIN_PASSWORD) return problem(422, 'weak_password', { minLength: MIN_PASSWORD });
    const h = tenantHosts(key, SUFFIX);
    const hosts = checkHosts(b.hosts ?? [h.office, h.driver], null);
    if (!Array.isArray(hosts)) return hosts;
    const n = { ...t(key, b.name.trim(), 1, new Date().toISOString()), hosts };
    st.tenants.push(n);
    return ok(json(n), 201);
  }),
  http.get(`${PLATFORM_PATHS.tenants}/:key`, async ({ params }) => {
    await wait();
    const x = find(params.key);
    return guard() ?? (x ? ok(json(x)) : problem(404, 'not_found', { entity: 'tenant' }));
  }),
  http.patch(`${PLATFORM_PATHS.tenants}/:key`, async ({ params, request }) => {
    await wait();
    const g = guard();
    if (g) return g;
    const x = find(params.key);
    if (!x) return problem(404, 'not_found', { entity: 'tenant' });
    const b = await body<{ name?: string; hosts?: string[] }>(request);
    if (!b.name?.trim()) return problem(422, 'name_required');
    const hosts = checkHosts(b.hosts ?? [], x.key);
    if (!Array.isArray(hosts)) return hosts;
    Object.assign(x, { name: b.name.trim(), hosts });
    return ok(json(x));
  }),
  ...(['activate', 'deactivate'] as const).map((action) =>
    http.post(`${PLATFORM_PATHS.tenants}/:key/${action}`, async ({ params }) => {
      await wait();
      const g = guard();
      if (g) return g;
      const x = find(params.key);
      if (!x) return problem(404, 'not_found', { entity: 'tenant' });
      const on = action === 'activate';
      Object.assign(x, { status: on ? 'active' : 'deactivated', deactivatedAt: on ? null : new Date().toISOString(), activeUserCount: on ? x.userCount : 0 });
      return ok(json(x));
    }),
  ),

  http.post(PLATFORM_PATHS.demoReset, async () => {
    await wait();
    const g = guard();
    if (g) return g;
    if (!st.demoResetEnabled) return problem(404, 'not_found', { entity: 'demoReset' });
    st.demoResets += 1;
    return ok({ key: 'demo', databaseName: 'tms_demo', demoToday: new Date().toISOString().slice(0, 10), resetAt: new Date().toISOString(), durationMs: 1840 });
  }),

  http.get(PLATFORM_PATHS.admins, async () => {
    await wait();
    return guard() ?? ok(json(st.admins));
  }),
  http.post(PLATFORM_PATHS.admins, async ({ request }) => {
    await wait();
    const g = guard();
    if (g) return g;
    const b = await body<{ email?: string; displayName?: string; password?: string }>(request);
    const email = (b.email ?? '').trim().toLowerCase();
    if (!EMAIL.test(email)) return problem(422, 'invalid_email', { email });
    if (!b.displayName?.trim()) return problem(422, 'name_required');
    if (st.admins.some((a) => a.email === email)) return problem(409, 'email_taken', { email });
    if ((b.password ?? '').length < MIN_PASSWORD) return problem(422, 'weak_password', { minLength: MIN_PASSWORD });
    const a: PlatformAdmin = { id: `pa-${st.admins.length + 1}`, email, displayName: b.displayName.trim(), createdAt: new Date().toISOString(), lastLoginAt: null, lockedUntil: null };
    st.admins.push(a);
    st.passwords[email] = b.password!;
    return ok(json(a), 201);
  }),
];

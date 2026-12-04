/**
 * Platform administration API (apps/admin, admin.svercer.com): platform admins sign in with their own cookie session,
 * separate from company users, and manage companies (tenants), the demo company and other platform admins.
 * Contract: backend/openapi.json (`/api/platform/*`) and backend/MESSAGE-CODES.md. Companies are addressed by key.
 */
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { request } from './http';

const BASE = '/api/platform';
export const PLATFORM_PATHS = {
  antiforgery: `${BASE}/auth/antiforgery`,
  login: `${BASE}/auth/login`,
  logout: `${BASE}/auth/logout`,
  me: `${BASE}/auth/me`,
  changePassword: `${BASE}/auth/password`,
  tenants: `${BASE}/tenants`,
  tenant: (key: string) => `${BASE}/tenants/${encodeURIComponent(key)}`,
  tenantAction: (key: string, action: 'activate' | 'deactivate') => `${BASE}/tenants/${encodeURIComponent(key)}/${action}`,
  demoReset: `${BASE}/demo/reset`,
  admins: `${BASE}/admins`,
} as const;

// ---------------------------------------------------------------- types
export interface PlatformMe {
  id: string;
  email: string;
  displayName: string;
  lastLoginAt: string | null;
  /** Domain the company hosts are built on: {key}.{suffix} and {key}-driver.{suffix} (e.g. svercer.com). */
  tenantHostSuffix: string | null;
  demoResetEnabled: boolean;
}
export type TenantStatus = 'active' | 'deactivated';
export interface Tenant {
  key: string;
  name: string;
  hosts: string[];
  status: TenantStatus;
  createdAt: string;
  deactivatedAt: string | null;
  databaseName: string;
  isDemo: boolean;
  userCount: number | null;
  activeUserCount: number | null;
}
export interface NewTenant {
  key: string;
  name: string;
  /** null → the server uses {key}.{suffix} and {key}-driver.{suffix}. */
  hosts: string[] | null;
  admin: { email: string; displayName: string; password: string };
}
export interface TenantPatch {
  name: string;
  hosts: string[];
}
export interface PlatformAdmin {
  id: string;
  email: string;
  displayName: string;
  createdAt: string;
  lastLoginAt: string | null;
  lockedUntil: string | null;
}
export interface NewPlatformAdmin {
  email: string;
  displayName: string;
  password: string;
}
export interface DemoResetResult {
  key: string;
  databaseName: string;
  demoToday: string;
  resetAt: string;
  durationMs: number;
}

// ---------------------------------------------------------------- rules shared by the form and the mocks (same as the server)
/** Company key: lowercase a-z, 0-9 and '-', 2–30 chars, no '-' at either end. */
export const TENANT_KEY_PATTERN = /^[a-z0-9](?:[a-z0-9-]{0,28}[a-z0-9])$/;
export const RESERVED_TENANT_KEYS = ['admin', 'app', 'driver', 'www', 'api', 'mail', 'ftp'] as const;
/** Host name (one or more labels), as the server checks it. */
export const HOST_PATTERN = /^(?=.{1,253}$)([a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)(\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*$/;
export type TenantKeyProblem = 'tenant_key_required' | 'invalid_tenant_key' | 'tenant_key_reserved' | 'tenant_exists';
export function tenantKeyProblem(key: string, existing: readonly string[] = []): TenantKeyProblem | null {
  if (!key) return 'tenant_key_required';
  if (!TENANT_KEY_PATTERN.test(key)) return 'invalid_tenant_key';
  if ((RESERVED_TENANT_KEYS as readonly string[]).includes(key) || key.endsWith('-driver')) return 'tenant_key_reserved';
  if (existing.includes(key)) return 'tenant_exists';
  return null;
}
/** The two addresses a new company gets (office, driver), from its key and the platform's host suffix. */
export const tenantHosts = (key: string, suffix: string) => ({ office: `${key}.${suffix}`, driver: `${key}-driver.${suffix}` });
/** Which app a company host serves: `{key}-driver.…` is the driver app, anything else the office. */
export const hostKind = (key: string, host: string): 'office' | 'driver' => (host.startsWith(`${key}-driver.`) ? 'driver' : 'office');

// ---------------------------------------------------------------- auth
export async function platformAntiforgery() {
  await request<void>(PLATFORM_PATHS.antiforgery);
}
export async function platformLogin(email: string, password: string) {
  await platformAntiforgery().catch(() => undefined);
  await request<void>(PLATFORM_PATHS.login, { method: 'POST', body: { email, password } });
  await platformAntiforgery().catch(() => undefined); // the token rotates after sign-in
}
export async function platformLogout() {
  await request<void>(PLATFORM_PATHS.logout, { method: 'POST' });
  await platformAntiforgery().catch(() => undefined);
}

export const platformKeys = {
  me: ['platform', 'me'] as const,
  tenants: ['platform', 'tenants'] as const,
  tenant: (key: string) => ['platform', 'tenants', key] as const,
  admins: ['platform', 'admins'] as const,
};

export const usePlatformMe = () => useQuery({ queryKey: platformKeys.me, queryFn: ({ signal }) => request<PlatformMe>(PLATFORM_PATHS.me, { signal }), staleTime: 5 * 60_000, retry: false });

export const useChangePlatformPassword = () =>
  useMutation({ mutationFn: (v: { currentPassword: string; newPassword: string }) => request<void>(PLATFORM_PATHS.changePassword, { method: 'POST', body: v }) });

// ---------------------------------------------------------------- tenants
export const useTenants = () => useQuery({ queryKey: platformKeys.tenants, queryFn: ({ signal }) => request<Tenant[]>(PLATFORM_PATHS.tenants, { signal }), placeholderData: keepPreviousData });
export const useTenant = (key: string) => useQuery({ queryKey: platformKeys.tenant(key), queryFn: ({ signal }) => request<Tenant>(PLATFORM_PATHS.tenant(key), { signal }) });

function useTenantMutation<V>(fn: (v: V) => Promise<Tenant>) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: fn,
    onSuccess: (t) => {
      qc.setQueryData(platformKeys.tenant(t.key), t);
      void qc.invalidateQueries({ queryKey: platformKeys.tenants, exact: true });
    },
  });
}
export const useCreateTenant = () => useTenantMutation((v: NewTenant) => request<Tenant>(PLATFORM_PATHS.tenants, { method: 'POST', body: v }));
export const useUpdateTenant = () => useTenantMutation(({ key, patch }: { key: string; patch: TenantPatch }) => request<Tenant>(PLATFORM_PATHS.tenant(key), { method: 'PATCH', body: patch }));
export const useTenantStatus = () =>
  useTenantMutation(({ key, action }: { key: string; action: 'activate' | 'deactivate' }) => request<Tenant>(PLATFORM_PATHS.tenantAction(key, action), { method: 'POST' }));

// ---------------------------------------------------------------- demo
export const useResetDemo = () => {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: () => request<DemoResetResult>(PLATFORM_PATHS.demoReset, { method: 'POST' }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: platformKeys.tenants }),
  });
};

// ---------------------------------------------------------------- platform admins
export const usePlatformAdmins = () => useQuery({ queryKey: platformKeys.admins, queryFn: ({ signal }) => request<PlatformAdmin[]>(PLATFORM_PATHS.admins, { signal }) });
export const useCreatePlatformAdmin = () => {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: NewPlatformAdmin) => request<PlatformAdmin>(PLATFORM_PATHS.admins, { method: 'POST', body: v }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: platformKeys.admins }),
  });
};

import { request } from './http';

/**
 * Per-user UI preferences on the server (`/api/me/preferences/{key}`; same route in the mocks).
 * Callers keep a local copy, so every failure here (unset key → 404, older backend, offline) resolves quietly.
 */
export async function loadPreference<T>(key: string): Promise<T | null> {
  try {
    const r = await request<{ key: string; value: T }>(`/api/me/preferences/${encodeURIComponent(key)}`);
    return r.value ?? null;
  } catch {
    return null;
  }
}

export async function storePreference(key: string, value: unknown): Promise<void> {
  try {
    await request(`/api/me/preferences/${encodeURIComponent(key)}`, { method: 'PUT', body: { value } });
  } catch {
    /* the local copy stays authoritative for this browser */
  }
}

/**
 * API mode. Mocks are the default (also in tests); the real backend is used only when the app is
 * built/served with VITE_API_MOCKS=false. Everything else (hooks, screens) stays the same.
 */
export const isRealApi: boolean = (import.meta.env?.VITE_API_MOCKS as string | undefined) === 'false';

/** The work day the screens open on: today in Belgrade for the real API, the fixed demo day for mocks. */
export const workToday = (): string => (isRealApi ? new Date().toLocaleDateString('en-CA', { timeZone: 'Europe/Belgrade' }) : '2026-12-01');

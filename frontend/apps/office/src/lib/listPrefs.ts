import { useEffect, useRef, useState } from 'react';
import { loadPreference, storePreference, type ViewScreen } from '@tms/api-client';
import type { Column } from '../components/list/ListTable';

// ---------------------------------------------------------------- per-user column prefs (this browser)
export interface ColumnPrefs {
  columns: string[];
  widths: Record<string, number>;
}
const prefsKey = (screen: ViewScreen) => `tms-columns-${screen}`;
export function readColumnPrefs(screen: ViewScreen, defaults: string[]): ColumnPrefs {
  try {
    const raw = JSON.parse(localStorage.getItem(prefsKey(screen)) ?? 'null') as ColumnPrefs | null;
    if (raw && Array.isArray(raw.columns)) return { columns: raw.columns, widths: raw.widths ?? {} };
  } catch {
    /* ignore */
  }
  return { columns: defaults, widths: {} };
}
/**
 * Column choice and widths per user: a local copy for an instant first paint, synced with the server
 * preference `columns.<screen>` (so it follows the user to other browsers) when the backend has it.
 */
export function useColumnPrefs(screen: ViewScreen, defaults: string[]) {
  const [prefs, setPrefsState] = useState<ColumnPrefs>(() => readColumnPrefs(screen, defaults));
  const touched = useRef(false);
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const writeLocal = (v: ColumnPrefs) => {
    try {
      localStorage.setItem(prefsKey(screen), JSON.stringify(v));
    } catch {
      /* ignore */
    }
  };

  useEffect(() => {
    let alive = true;
    void loadPreference<ColumnPrefs>(`columns.${screen}`).then((v) => {
      if (!alive || touched.current || !v || !Array.isArray(v.columns)) return;
      const next = { columns: v.columns, widths: v.widths ?? {} };
      setPrefsState(next);
      writeLocal(next);
    });
    return () => {
      alive = false;
      clearTimeout(timer.current);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- load once per screen
  }, [screen]);

  const setPrefs = (next: ColumnPrefs | ((p: ColumnPrefs) => ColumnPrefs)) =>
    setPrefsState((p) => {
      const v = typeof next === 'function' ? next(p) : next;
      touched.current = true;
      writeLocal(v);
      clearTimeout(timer.current);
      timer.current = setTimeout(() => void storePreference(`columns.${screen}`, v), 600);
      return v;
    });
  return [prefs, setPrefs] as const;
}

export const toolbarButton =
  'inline-flex h-9 items-center gap-1.5 rounded-lg border border-border bg-surface px-3 text-sm font-medium text-ink whitespace-nowrap hover:bg-surface-sunken aria-expanded:bg-surface-2';

/** Downloads rows as CSV (semicolon-separated, UTF-8 BOM so Excel opens Serbian characters correctly). */
export function downloadCsv<T>(name: string, columns: Column<T>[], rows: T[]) {
  const esc = (v: string) => (/[";\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v);
  const lines = [columns.map((c) => esc(c.label)).join(';'), ...rows.map((r) => columns.map((c) => esc(c.csv(r))).join(';'))];
  const blob = new Blob([`${String.fromCharCode(0xfeff)}${lines.join('\r\n')}`], { type: 'text/csv;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

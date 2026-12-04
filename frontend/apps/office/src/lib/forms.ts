/** ISO (UTC) ↔ <input type="datetime-local"> value in the browser's local zone. */
export function isoToLocalInput(iso: string | null | undefined): string {
  if (!iso) return '';
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
export function localInputToIso(v: string): string | null {
  if (!v) return null;
  const d = new Date(v);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

/** Parses "7.200" (sr) / "7,200" (en) / "7200" into a decimal string. */
export function parseLocaleNumber(v: string, locale: 'sr-Latn' | 'en'): string | null {
  const s = v.trim();
  if (!s) return null;
  const normalized = locale === 'en' ? s.replace(/,/g, '') : s.replace(/\./g, '').replace(',', '.');
  return Number.isFinite(Number(normalized)) ? normalized : null;
}

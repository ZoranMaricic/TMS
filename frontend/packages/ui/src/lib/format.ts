/**
 * Locale-aware formatting. Money arrives from the API as a decimal string + ISO currency
 * ({ amount: "1240.00", currency: "EUR" }) and is never converted to a float for arithmetic —
 * only for display.
 *   sr-Latn → "1.240,00 EUR"     en → "EUR 1,240.00"
 */
export type AppLocale = 'sr-Latn' | 'en';

export interface Money {
  amount: string;
  currency: string;
}

const intlLocale: Record<AppLocale, string> = { 'sr-Latn': 'sr-Latn-RS', en: 'en-GB' };

function nf(locale: AppLocale, opts: Intl.NumberFormatOptions): Intl.NumberFormat {
  return new Intl.NumberFormat(intlLocale[locale], opts);
}

export function toLocale(lang: string | undefined): AppLocale {
  return lang?.startsWith('en') ? 'en' : 'sr-Latn';
}

/** "1.240,00" / "1,240.00" — amount without currency. */
export function formatAmount(amount: string | number, locale: AppLocale, fractionDigits = 2): string {
  const value = typeof amount === 'number' ? amount : Number(amount);
  return nf(locale, { minimumFractionDigits: fractionDigits, maximumFractionDigits: fractionDigits, useGrouping: 'always' }).format(value);
}

/** "1.240,00 EUR" (sr) / "EUR 1,240.00" (en). Uses a normal space so text is predictable in UI and tests. */
export function formatMoney(money: Money, locale: AppLocale, fractionDigits = 2): string {
  const amount = formatAmount(money.amount, locale, fractionDigits);
  return locale === 'en' ? `${money.currency} ${amount}` : `${amount} ${money.currency}`;
}

/** Integer or decimal quantity: 7.200 / 7,200 */
export function formatNumber(value: number | string, locale: AppLocale, maxFractionDigits = 3): string {
  return nf(locale, { maximumFractionDigits: maxFractionDigits, useGrouping: 'always' }).format(Number(value));
}

function dtf(locale: AppLocale, opts: Intl.DateTimeFormatOptions, timeZone?: string): Intl.DateTimeFormat {
  return new Intl.DateTimeFormat(intlLocale[locale], { timeZone: timeZone ?? 'Europe/Belgrade', ...opts });
}

/** Short date: "30.11." (sr) / "30 Nov" (en) */
export function formatShortDate(iso: string, locale: AppLocale, timeZone?: string): string {
  const d = new Date(iso);
  if (locale === 'en') return dtf(locale, { day: 'numeric', month: 'short' }, timeZone).format(d);
  const parts = dtf(locale, { day: 'numeric', month: 'numeric' }, timeZone).formatToParts(d);
  const day = parts.find((p) => p.type === 'day')?.value;
  const month = parts.find((p) => p.type === 'month')?.value;
  return `${day}.${month}.`;
}

/** Long date: "1. decembar 2026." / "1 December 2026" */
export function formatLongDate(iso: string, locale: AppLocale, timeZone?: string): string {
  return dtf(locale, { day: 'numeric', month: 'long', year: 'numeric' }, timeZone).format(new Date(iso));
}

/** Weekday + day + month: "utorak, 1. decembar" / "Tuesday, 1 December" */
export function formatDayHeading(iso: string, locale: AppLocale, timeZone?: string): string {
  const s = dtf(locale, { weekday: 'long', day: 'numeric', month: 'long' }, timeZone).format(new Date(iso));
  return s.charAt(0).toUpperCase() + s.slice(1);
}

/** "14:00" in both locales (24h is standard in Serbia; en-GB also uses 24h). */
export function formatTime(iso: string, locale: AppLocale, timeZone?: string): string {
  return dtf(locale, { hour: '2-digit', minute: '2-digit', hour12: false }, timeZone).format(new Date(iso));
}

export function formatDateTime(iso: string, locale: AppLocale, timeZone?: string): string {
  return `${formatShortDate(iso, locale, timeZone)} ${formatTime(iso, locale, timeZone)}`;
}

/** "14:00–16:00" */
export function formatTimeRange(fromIso: string, toIso: string, locale: AppLocale, timeZone?: string): string {
  return `${formatTime(fromIso, locale, timeZone)}–${formatTime(toIso, locale, timeZone)}`;
}

/** Relative "12 s ago" style text via Intl.RelativeTimeFormat. */
export function formatRelative(fromMs: number, nowMs: number, locale: AppLocale): string {
  const sec = Math.round((fromMs - nowMs) / 1000);
  const rtf = new Intl.RelativeTimeFormat(intlLocale[locale], { numeric: 'always', style: 'short' });
  if (Math.abs(sec) < 60) return rtf.format(sec, 'second');
  const min = Math.round(sec / 60);
  if (Math.abs(min) < 60) return rtf.format(min, 'minute');
  return rtf.format(Math.round(min / 60), 'hour');
}

import { formatNumber, formatShortDate, formatTime, formatTimeRange, toLocale } from '@tms/ui';
import { useMemo } from 'react';
import { isRealApi } from '@tms/api-client';
import { useTranslation } from 'react-i18next';

/** Driver formatters. Deliberately no money formatting: drivers never see prices. */
export function useFormat() {
  const { i18n } = useTranslation();
  const locale = toLocale(i18n.language);
  return useMemo(
    () => ({
      locale,
      number: (n: string | number) => formatNumber(n, locale),
      date: (iso: string) => formatShortDate(iso, locale),
      time: (iso: string) => formatTime(iso, locale),
      timeRange: (a: string, b: string) => formatTimeRange(a, b, locale),
    }),
    [locale],
  );
}

/** Mocks use the fixed demo calendar (today = 1 Dec 2026); the real API uses the device clock. */
export function dayKind(iso: string, now = isRealApi ? new Date() : new Date('2026-12-01T12:00:00+01:00')): 'today' | 'tomorrow' | 'other' {
  const d = new Date(iso);
  const key = (x: Date) => x.toLocaleDateString('en-CA', { timeZone: 'Europe/Belgrade' });
  if (key(d) === key(now)) return 'today';
  const tmr = new Date(now.getTime() + 86_400_000);
  return key(d) === key(tmr) ? 'tomorrow' : 'other';
}

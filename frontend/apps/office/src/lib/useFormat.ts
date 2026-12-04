import {
  formatAmount,
  formatDateTime,
  formatDayHeading,
  formatLongDate,
  formatMoney,
  formatNumber,
  formatRelative,
  formatShortDate,
  formatTime,
  formatTimeRange,
  toLocale,
  type Money,
} from '@tms/ui';
import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';

/** Locale-bound formatters for the current UI language. */
export function useFormat() {
  const { i18n } = useTranslation();
  const locale = toLocale(i18n.language);
  return useMemo(
    () => ({
      locale,
      money: (m: Money, digits?: number) => formatMoney(m, locale, digits),
      amount: (a: string | number, digits?: number) => formatAmount(a, locale, digits),
      number: (n: string | number) => formatNumber(n, locale),
      date: (iso: string) => formatShortDate(iso, locale),
      longDate: (iso: string) => formatLongDate(iso, locale),
      day: (iso: string) => formatDayHeading(iso, locale),
      time: (iso: string) => formatTime(iso, locale),
      dateTime: (iso: string) => formatDateTime(iso, locale),
      timeRange: (a: string, b: string) => formatTimeRange(a, b, locale),
      relative: (fromMs: number, nowMs: number) => formatRelative(fromMs, nowMs, locale),
    }),
    [locale],
  );
}

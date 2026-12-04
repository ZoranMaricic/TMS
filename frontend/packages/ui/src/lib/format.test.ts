import { describe, expect, it } from 'vitest';
import { formatAmount, formatMoney, formatNumber, formatShortDate, formatTime, formatLongDate } from './format';

describe('formatMoney', () => {
  it('formats Serbian Latin with dot grouping and code after the amount', () => {
    expect(formatMoney({ amount: '1240.00', currency: 'EUR' }, 'sr-Latn')).toBe('1.240,00 EUR');
  });
  it('formats English with code before the amount', () => {
    expect(formatMoney({ amount: '1240.00', currency: 'EUR' }, 'en')).toBe('EUR 1,240.00');
  });
  it('keeps negative and small values', () => {
    expect(formatMoney({ amount: '-620', currency: 'EUR' }, 'sr-Latn')).toBe('-620,00 EUR');
    expect(formatAmount('0', 'en')).toBe('0.00');
  });
});

describe('formatNumber / dates', () => {
  it('groups thousands for quantities', () => {
    expect(formatNumber(7200, 'sr-Latn')).toBe('7.200');
    expect(formatNumber(7200, 'en')).toBe('7,200');
  });
  it('formats dates per locale in Belgrade time', () => {
    const iso = '2026-11-30T07:10:00Z';
    expect(formatShortDate(iso, 'sr-Latn')).toBe('30.11.');
    expect(formatShortDate(iso, 'en')).toBe('30 Nov');
    expect(formatTime(iso, 'sr-Latn')).toBe('08:10');
    expect(formatLongDate('2026-12-01T10:00:00Z', 'sr-Latn')).toMatch(/^1\. decembar 2026/);
    expect(formatLongDate('2026-12-01T10:00:00Z', 'en')).toBe('1 December 2026');
  });
});

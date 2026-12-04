import type { Msg } from '@tms/api-client';
import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { useFormat } from './useFormat';

const TIMESTAMP = /^\d{4}-\d{2}-\d{2}T/;
const DATE_ONLY = /^\d{4}-\d{2}-\d{2}$/;
const MONEY_KEYS = new Set(['open', 'total', 'received', 'amount', 'openAmount', 'unallocated', 'orderTotal', 'advances', 'allocated', 'remaining']);
/** Param keys whose value is an enum code translated under `enum.<group>.<value>`. */
const ENUM_KEYS: Record<string, string> = {
  unit: 'unit',
  resourceType: 'resourceType',
  conflictKind: 'conflictKind',
  document: 'document',
  typeCode: 'documentType',
  stopKind: 'stopKind',
  kind: 'docKind',
  invoiceKind: 'invoiceKind',
  entity: 'entity',
};
/** Comma-separated list params. */
const LIST_KEYS: Record<string, string> = { kinds: 'docKind', missing: 'docKind', pending: 'docKind', problems: 'problem', failed: 'precondition', reasons: 'blockReason', trips: 'tripRef' };
const COUNT_KEYS = ['count', 'days', 'daysLeft'];

/**
 * Translates backend messages ({ code, params }, see backend/MESSAGE-CODES.md) in the current language.
 * Params arrive as strings; this formats timestamps/dates, money (+ currency), enum codes and lists,
 * and derives `range` (from–to), `ago` (relative time) and `count` (for plurals).
 */
export function useMessage() {
  const { t } = useTranslation();
  const f = useFormat();

  const params = useCallback(
    (raw: Record<string, string>, now = Date.now()) => {
      const out: Record<string, string | number> = {};
      for (const [k, v] of Object.entries(raw)) {
        if (v === '' || v == null) {
          out[k] = '';
          continue;
        }
        if (ENUM_KEYS[k]) out[k] = t(`enum.${ENUM_KEYS[k]}.${v}`, { defaultValue: v, conflictTrip: raw.conflictTrip ?? '' });
        else if (LIST_KEYS[k]) out[k] = v.split(',').filter(Boolean).map((x) => t(`enum.${LIST_KEYS[k]}.${x}`, { defaultValue: x })).join(', ');
        else if (MONEY_KEYS.has(k) && raw.currency) out[k] = f.money({ amount: v, currency: raw.currency });
        else if (TIMESTAMP.test(v)) out[k] = f.dateTime(v);
        else if (DATE_ONLY.test(v)) out[k] = f.date(`${v}T12:00:00Z`);
        else out[k] = v;
      }
      if (raw.from && raw.to && TIMESTAMP.test(raw.from) && TIMESTAMP.test(raw.to)) out.range = `${f.date(raw.from)} ${f.timeRange(raw.from, raw.to)}`;
      else if (raw.from && TIMESTAMP.test(raw.from)) out.range = f.dateTime(raw.from);
      if (raw.at && TIMESTAMP.test(raw.at)) out.ago = f.relative(new Date(raw.at).getTime(), now);
      if (out.count === undefined) for (const k of COUNT_KEYS) if (raw[k] !== undefined && !Number.isNaN(Number(raw[k]))) out.count = Number(raw[k]);
      if (typeof out.count === 'string') out.count = Number(out.count);
      return out;
    },
    [t, f],
  );

  /** t(`${ns}.${code}`) with formatted params; `suffix` selects a sub-key (e.g. "title"). */
  return useCallback(
    (m: Msg | null | undefined, ns: string, suffix?: string) => {
      if (!m) return '';
      const key = `${ns}.${m.code}${suffix ? `.${suffix}` : ''}`;
      return t(key, { ...params(m.params), defaultValue: t(`${ns}.unknown`, { defaultValue: '' }) });
    },
    [t, params],
  );
}

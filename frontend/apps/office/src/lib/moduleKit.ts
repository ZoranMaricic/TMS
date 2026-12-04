import { errorProps, useCodeListItems, type TextOrMsg } from '@tms/api-client';
import { useTranslation } from 'react-i18next';
import { useMessage } from './useMessage';

export const card = 'min-w-0 overflow-hidden rounded-xl border border-border bg-surface';
export const table = 'w-full border-collapse text-left text-[13.5px]';
export const th = 'label-caps h-10 border-b border-border px-4 text-xs font-semibold whitespace-nowrap';
export const td = 'border-b border-border-subtle px-4 py-3 align-top';
export const tfootCell = 'border-t border-border bg-surface-2 px-4 py-3 font-semibold';
export const num = 'tabular text-right whitespace-nowrap';

export interface Kpi {
  label: string;
  value: string;
  sub?: string;
  tone?: 'warn' | 'danger' | 'success' | 'accent';
}

/** Country name in the UI language (Intl), e.g. HU → Mađarska / Hungary. */
export function useCountry() {
  const { i18n } = useTranslation();
  const names = new Intl.DisplayNames([i18n.language === 'en' ? 'en' : 'sr-Latn'], { type: 'region' });
  return (code: string) => names.of(code) ?? code;
}

/** Days from the mock/work "today" to an ISO date (negative = past). */
export const daysUntil = (iso: string, today: string) => Math.round((Date.parse(`${iso}T12:00:00Z`) - Date.parse(`${today}T12:00:00Z`)) / 86_400_000);

/** Translated text for a failed request: common:errors.<code> with params, generic text otherwise. */
export function useErrorText() {
  const { t } = useTranslation();
  return (e: unknown) => {
    const p = errorProps(e);
    return t(`common:errors.${p.code ?? 'unknown'}`, { ...(p.params ?? {}), defaultValue: t('common:errors.unknown') });
  };
}

/** A server note that is either a message code (translated under modmsg.*) or text a user typed. */
export function useNoteText() {
  const msg = useMessage();
  return (n: TextOrMsg | null | undefined) => (n == null ? '' : typeof n === 'string' ? n : msg(n, 'modmsg'));
}

/** Code-list item name by code (falls back to the code), e.g. documentTypes D10 → "CMR polisa osiguranja". */
export function useCodeName(list: string) {
  const items = useCodeListItems(list);
  return (code: string) => items.data?.find((i) => i.code === code)?.name ?? code;
}

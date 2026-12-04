import { errorProps, usePlatformMe } from '@tms/api-client';
import { toLocale } from '@tms/ui';
import { useTranslation } from 'react-i18next';

export const card = 'min-w-0 overflow-hidden rounded-xl border border-border bg-surface';
export const table = 'w-full border-collapse text-left text-[13.5px]';
export const th = 'label-caps h-10 border-b border-border px-4 text-xs font-semibold whitespace-nowrap';
export const td = 'border-b border-border-subtle px-4 py-3 align-top';

/** Domain company addresses are built on ({key}.<suffix>, {key}-driver.<suffix>), as the server reports it. */
export function useHostSuffix(): string {
  return usePlatformMe().data?.tenantHostSuffix || 'svercer.com';
}
/** Link for a company host: http for local *.localhost hosts, https otherwise. */
export const hostUrl = (host: string) => (host === 'localhost' || host.endsWith('.localhost') ? `http://${host}` : `https://${host}`);
/** The ProblemDetails code of a failed request, '' when there is none. */
export const errorCode = (e: unknown) => errorProps(e).code ?? '';

/** Translated text for a failed request: common:errors.<code> with params, a generic text otherwise. */
export function useErrorText() {
  const { t } = useTranslation();
  return (e: unknown) => {
    const p = errorProps(e);
    return t(`common:errors.${p.code ?? 'unknown'}`, { ...(p.params ?? {}), defaultValue: t('common:errors.unknown') });
  };
}

export function useDate() {
  const { i18n } = useTranslation();
  const f = new Intl.DateTimeFormat(toLocale(i18n.language), { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'Europe/Belgrade' });
  return (iso: string) => f.format(new Date(iso));
}

export type Strength = 'empty' | 'weak' | 'fair' | 'strong';
/** Rough password strength for the hint (the server's minimum is 8 characters: weak_password; we ask for a bit more). */
export function passwordStrength(p: string): Strength {
  if (!p) return 'empty';
  const classes = [/[a-z]/, /[A-Z]/, /\d/, /[^a-zA-Z0-9]/].filter((r) => r.test(p)).length;
  if (p.length < 10 || classes < 2) return 'weak';
  if (p.length >= 14 && classes >= 3) return 'strong';
  return 'fair';
}
/** 18 random characters without look-alikes (0/O, 1/l/I), with at least a digit and a symbol. */
export function generatePassword(length = 18): string {
  const letters = 'abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ';
  const digits = '23456789';
  const symbols = '-_.!#%+';
  const all = letters + digits + symbols;
  const pick = (set: string) => {
    const b = new Uint32Array(1);
    crypto.getRandomValues(b);
    return set[b[0]! % set.length]!;
  };
  const out = [pick(digits), pick(symbols), ...Array.from({ length: length - 2 }, () => pick(all))];
  for (let i = out.length - 1; i > 0; i--) {
    const b = new Uint32Array(1);
    crypto.getRandomValues(b);
    const j = b[0]! % (i + 1);
    [out[i], out[j]] = [out[j]!, out[i]!];
  }
  return out.join('');
}
/** Suggested key from a company name: "Petrović Trans d.o.o." → "petrovic-trans". */
export function keyFromName(name: string): string {
  return name
    .toLowerCase()
    .replace(/đ/g, 'dj')
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .replace(/(^|\s)(d\.?o\.?o\.?|a\.?d\.?|doo|ad|ltd|gmbh|eood|dooel)(?=\s|$)/g, ' ')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 30)
    .replace(/-+$/, '');
}

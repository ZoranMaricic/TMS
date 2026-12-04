import { en } from './en.ts';
import { sr, type Messages } from './sr.ts';

export type Lang = 'sr' | 'en';
export type { Messages };

export const LANGS: readonly Lang[] = ['sr', 'en'];
export const DEFAULT_LANG: Lang = 'sr';
export const messages: Record<Lang, Messages> = { sr, en };

export function isLang(value: unknown): value is Lang {
  return typeof value === 'string' && (LANGS as readonly string[]).includes(value);
}

/** Replaces `{name}` placeholders in a message. */
export function format(template: string, values: Record<string, string>): string {
  return template.replace(/\{(\w+)\}/g, (_, key: string) => values[key] ?? `{${key}}`);
}

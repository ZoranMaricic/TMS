import type { Page } from '@playwright/test';

export const COMBOS = [
  { lang: 'sr-Latn', theme: 'light' },
  { lang: 'sr-Latn', theme: 'dark' },
  { lang: 'en', theme: 'light' },
  { lang: 'en', theme: 'dark' },
] as const;
export type Combo = (typeof COMBOS)[number];

/** Seeds language + theme the same way the app persists them, before any script runs. */
export async function seedPrefs(page: Page, { lang, theme }: Combo) {
  await page.addInitScript(
    ([l, t]) => {
      localStorage.setItem('tms-lang', l);
      localStorage.setItem('tms-theme', t);
    },
    [lang, theme] as const,
  );
}

export const shot = (app: string, name: string, c: Combo) => `screenshots/${app}/${name}--${c.lang}--${c.theme}.png`;

import { readFileSync } from 'node:fs';
import { tr } from '../test/tr';

const load = (p: string) => JSON.parse(readFileSync(new URL(`../${p}`, import.meta.url), 'utf8')) as object;
const LOCALES = {
  common: { 'sr-Latn': load('packages/ui/src/i18n/locales/sr-Latn.json'), en: load('packages/ui/src/i18n/locales/en.json') },
  office: { 'sr-Latn': load('apps/office/src/locales/sr-Latn.json'), en: load('apps/office/src/locales/en.json') },
  driver: { 'sr-Latn': load('apps/driver/src/locales/sr-Latn.json'), en: load('apps/driver/src/locales/en.json') },
};

/** Translation lookup for specs: t('office', 'en', 'overview.title'). */
export function t(ns: keyof typeof LOCALES, lang: Combo['lang'], key: string, params?: Record<string, string | number>) {
  return tr(LOCALES[ns][lang], lang, key, params);
}

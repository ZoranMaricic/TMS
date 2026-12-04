import { commonEn, commonSr } from '@tms/ui';
import { dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { flatten, stripPlural, usedKeys } from '../../../test/i18nKeys';
import en from './locales/en.json';
import sr from './locales/sr-Latn.json';

const src = dirname(fileURLToPath(import.meta.url));
const keySet = (o: object) => new Set(flatten(o as never).map(stripPlural));

describe('driver translations', () => {
  const srKeys = keySet(sr);
  const enKeys = keySet(en);
  const commonSrKeys = keySet(commonSr);
  const commonEnKeys = keySet(commonEn);

  it('sr-Latn and en define the same keys', () => {
    expect([...srKeys].filter((k) => !enKeys.has(k))).toEqual([]);
    expect([...enKeys].filter((k) => !srKeys.has(k))).toEqual([]);
    expect([...keySet(commonSr)].filter((k) => !commonEnKeys.has(k))).toEqual([]);
  });

  it('every static t() key used in the source exists in both languages', () => {
    const { exact, prefixes } = usedKeys(src);
    const missing = exact.filter((k) => {
      if (k.startsWith('common:')) return !commonSrKeys.has(k.slice(7)) || !commonEnKeys.has(k.slice(7));
      return !(srKeys.has(k) && enKeys.has(k)) && !(commonSrKeys.has(k) && commonEnKeys.has(k));
    });
    expect(missing).toEqual([]);
    const missingPrefixes = prefixes.filter((p) => {
      const pre = p.replace(/^common:/, '');
      const pool = p.startsWith('common:') ? commonSrKeys : srKeys;
      return ![...pool].some((k) => k.startsWith(pre));
    });
    expect(missingPrefixes).toEqual([]);
  });
});

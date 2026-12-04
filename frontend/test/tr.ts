/**
 * Resolves a translation from a locale JSON the same way i18next does (plurals + {{interpolation}}),
 * so tests assert through keys instead of hard-coding UI text in one language.
 */
type Dict = { [k: string]: string | Dict };

export function tr(dict: object, lang: 'sr-Latn' | 'en', key: string, params: Record<string, string | number> = {}): string {
  const path = key.split('.');
  const leafParent = path.slice(0, -1).reduce<Dict | undefined>((d, k) => (d?.[k] as Dict | undefined), dict as Dict);
  const leaf = path.at(-1)!;
  let value = leafParent?.[leaf];
  if (value === undefined && typeof params.count === 'number') {
    const form = new Intl.PluralRules(lang === 'en' ? 'en' : 'sr-Latn').select(params.count);
    value = leafParent?.[`${leaf}_${form}`] ?? leafParent?.[`${leaf}_other`];
  }
  if (typeof value !== 'string') throw new Error(`Missing translation ${lang}:${key}`);
  return value.replace(/\{\{(\w+)\}\}/g, (_, p: string) => String(params[p] ?? ''));
}

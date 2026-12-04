import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';

type Json = { [k: string]: string | Json };

export function flatten(obj: Json, prefix = ''): string[] {
  return Object.entries(obj).flatMap(([k, v]) => (typeof v === 'string' ? [`${prefix}${k}`] : flatten(v, `${prefix}${k}.`)));
}

const PLURAL = /_(zero|one|two|few|many|other)$/;
export const stripPlural = (k: string) => k.replace(PLURAL, '');

function walk(dir: string): string[] {
  return readdirSync(dir).flatMap((f) => {
    const p = join(dir, f);
    if (statSync(p).isDirectory()) return walk(p);
    return /\.(tsx?|ts)$/.test(f) && !/\.test\./.test(f) ? [p] : [];
  });
}

/** Static translation keys used as t('…') in source (template-literal keys are checked by prefix). */
export function usedKeys(srcDir: string): { exact: string[]; prefixes: string[] } {
  const exact = new Set<string>();
  const prefixes = new Set<string>();
  for (const file of walk(srcDir)) {
    const s = readFileSync(file, 'utf8');
    for (const m of s.matchAll(/\bt\(\s*'([^']+)'/g)) exact.add(m[1]!);
    for (const m of s.matchAll(/\bt\(\s*`([^`$]+)\$\{/g)) prefixes.add(m[1]!);
  }
  return { exact: [...exact], prefixes: [...prefixes] };
}

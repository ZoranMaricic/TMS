import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { contrast } from '../lib/contrast';

const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), 'tokens.css'), 'utf8');

function block(selector: string): Record<string, string> {
  const start = css.indexOf(`${selector} {`);
  const body = css.slice(start, css.indexOf('}', start));
  return Object.fromEntries([...body.matchAll(/--([\w-]+):\s*(#[0-9a-f]{6})/gi)].map((m) => [m[1], m[2]]));
}

const light = block(':root');
const dark = { ...light, ...block('.dark') };

// [foreground, background, minimum ratio]
const TEXT = 4.5;
const UI = 3;
const pairs: [string, string, number][] = [
  ['ink', 'bg', TEXT],
  ['ink', 'surface', TEXT],
  ['muted', 'surface', TEXT],
  ['muted', 'bg', TEXT],
  ['link', 'surface', TEXT],
  ['primary-fg', 'primary', TEXT],
  ['primary-ink', 'primary-soft', TEXT],
  ['warn-ink', 'surface', TEXT],
  ['warn-ink', 'warn-soft', TEXT],
  ['warn-ink-strong', 'warn-soft', TEXT],
  ['disabled-fg', 'disabled-bg', TEXT],
  ['chrome-ink', 'chrome', TEXT],
  ['chrome-muted', 'chrome', TEXT],
  ['online-ink', 'chrome', TEXT],
  ['tooltip-fg', 'tooltip-bg', TEXT],
  ['chart-fg', 'chart-1', TEXT],
  ['chart-fg', 'chart-2', TEXT],
  ['chart-fg', 'chart-3', 4.5],
  ['ink', 'hatch-a', TEXT],
  ['muted', 'hatch-a', TEXT],
  ['focus', 'surface', UI],
  ['status-done', 'surface', UI],
  ['status-progress', 'surface', UI],
  ['status-problem', 'surface', UI],
  ['status-empty-border', 'surface', UI],
  ['hatch-border', 'surface', UI],
  ['hatch-bar-a', 'surface', UI],
  ['danger-ink', 'surface', TEXT],
  ['danger-ink', 'danger-soft', TEXT],
  ['success-ink', 'success-soft', TEXT],
  ['info-ink', 'info-soft', TEXT],
  ['warn-ink', 'surface-2', TEXT],
  ['muted', 'surface-2', TEXT],
  ['primary-ink', 'surface', TEXT],
  ['danger', 'surface', UI],
  ['success', 'surface', UI],
  ['info', 'surface', UI],
  ['chart-3', 'surface', UI],
  ['input-border', 'surface', UI],
];

describe.each([
  ['light', light],
  ['dark', dark],
])('%s palette contrast', (_name, palette) => {
  it.each(pairs)('%s on %s ≥ %s:1', (fg, bg, min) => {
    expect(palette[fg], fg).toBeDefined();
    expect(palette[bg], bg).toBeDefined();
    expect(contrast(palette[fg]!, palette[bg]!)).toBeGreaterThanOrEqual(min);
  });
});

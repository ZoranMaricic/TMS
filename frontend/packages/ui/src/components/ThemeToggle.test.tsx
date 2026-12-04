import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import { THEME_INIT_SNIPPET } from '../theme/init';
import { tr } from '../../../../test/tr';
import sr from '../i18n/locales/sr-Latn.json';
import { ThemeToggle } from './ThemeToggle';

const name = (v: 'light' | 'dark' | 'system') => tr(sr, 'sr-Latn', `theme.${v}`);

function mockSystemDark(dark: boolean) {
  vi.spyOn(window, 'matchMedia').mockImplementation(
    (q: string) =>
      ({
        matches: dark && q.includes('dark'),
        media: q,
        addEventListener: () => {},
        removeEventListener: () => {},
      }) as unknown as MediaQueryList,
  );
}

describe('ThemeToggle', () => {
  it('defaults to system and follows the OS preference', () => {
    mockSystemDark(true);
    renderWithProviders(<ThemeToggle />);
    expect(screen.getByRole('radio', { name: name('system') })).toHaveAttribute('aria-checked', 'true');
    expect(document.documentElement).toHaveClass('dark');
    expect(document.documentElement.style.colorScheme).toBe('dark');
  });

  it('switches to dark and light, persisting the choice', async () => {
    mockSystemDark(false);
    renderWithProviders(<ThemeToggle />);
    await userEvent.click(screen.getByRole('radio', { name: name('dark') }));
    expect(document.documentElement).toHaveClass('dark');
    expect(localStorage.getItem('tms-theme')).toBe('dark');
    await userEvent.click(screen.getByRole('radio', { name: name('light') }));
    expect(document.documentElement).not.toHaveClass('dark');
    expect(localStorage.getItem('tms-theme')).toBe('light');
  });

  it('restores the stored preference on start', () => {
    mockSystemDark(false);
    localStorage.setItem('tms-theme', 'dark');
    renderWithProviders(<ThemeToggle />);
    expect(screen.getByRole('radio', { name: name('dark') })).toHaveAttribute('aria-checked', 'true');
    expect(document.documentElement).toHaveClass('dark');
  });

  it('supports arrow keys (radiogroup pattern)', async () => {
    mockSystemDark(false);
    renderWithProviders(<ThemeToggle />);
    screen.getByRole('radio', { name: name('system') }).focus();
    await userEvent.keyboard('{ArrowLeft}');
    expect(screen.getByRole('radio', { name: name('dark') })).toHaveAttribute('aria-checked', 'true');
  });

  it('the no-flash snippet applies the stored theme before React and matches both index.html files', () => {
    localStorage.setItem('tms-theme', 'dark');
    mockSystemDark(false);
    new Function(THEME_INIT_SNIPPET)();
    expect(document.documentElement).toHaveClass('dark');
    for (const app of ['office', 'driver']) {
      const html = readFileSync(join(dirname(fileURLToPath(import.meta.url)), `../../../../apps/${app}/index.html`), 'utf8');
      expect(html, app).toContain(THEME_INIT_SNIPPET);
    }
  });
});

export type ThemeChoice = 'light' | 'dark' | 'system';

const STORAGE_KEY = 'tms-site-theme';
const media = window.matchMedia('(prefers-color-scheme: dark)');

export function readThemeChoice(): ThemeChoice {
  try {
    const value = localStorage.getItem(STORAGE_KEY);
    if (value === 'light' || value === 'dark' || value === 'system') return value;
  } catch {
    /* storage unavailable: fall back to system */
  }
  return 'system';
}

export function applyTheme(choice: ThemeChoice): void {
  const dark = choice === 'dark' || (choice === 'system' && media.matches);
  document.documentElement.classList.toggle('dark', dark);
  document.querySelectorAll<HTMLButtonElement>('[data-theme-choice]').forEach((btn) => {
    btn.setAttribute('aria-pressed', String(btn.dataset.themeChoice === choice));
  });
}

export function saveThemeChoice(choice: ThemeChoice): void {
  try {
    localStorage.setItem(STORAGE_KEY, choice);
  } catch {
    /* ignore */
  }
}

/** Re-applies the theme when the OS setting changes while "system" is chosen. */
export function watchSystemTheme(getChoice: () => ThemeChoice): void {
  media.addEventListener('change', () => {
    if (getChoice() === 'system') applyTheme('system');
  });
}

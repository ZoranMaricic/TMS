import './styles/tokens.css';
import './styles/base.css';
import './styles/site.css';
import './styles/mockups.css';

import { DEFAULT_LANG, format, isLang, messages, type Lang } from './i18n/index.ts';
import { renderPage } from './render/page.ts';
import { applyTheme, readThemeChoice, saveThemeChoice, watchSystemTheme, type ThemeChoice } from './theme.ts';

const LANG_KEY = 'tms-site-lang';
const app = document.getElementById('app')!;

let themeChoice: ThemeChoice = readThemeChoice();
let lang: Lang = initialLang();

function initialLang(): Lang {
  const fromUrl = new URLSearchParams(location.search).get('lang');
  if (isLang(fromUrl)) return fromUrl;
  try {
    const saved = localStorage.getItem(LANG_KEY);
    if (isLang(saved)) return saved;
  } catch {
    /* ignore */
  }
  return DEFAULT_LANG;
}

function applyLang(next: Lang, rerender: boolean): void {
  lang = next;
  const m = messages[next];
  document.documentElement.lang = m.meta.htmlLang;
  document.title = m.meta.title;
  document.querySelector('meta[name="description"]')?.setAttribute('content', m.meta.description);
  if (rerender) app.innerHTML = renderPage(next);
  applyTheme(themeChoice);
}

function setMenu(open: boolean): void {
  const btn = document.getElementById('menu-toggle');
  if (!btn) return;
  btn.setAttribute('aria-expanded', String(open));
  document.body.classList.toggle('menu-open', open);
  const label = btn.querySelector('.menu-label');
  if (label) label.textContent = (open ? btn.dataset.labelClose : btn.dataset.labelOpen) ?? '';
}

function fieldLabel(input: HTMLElement): string {
  const label = document.querySelector<HTMLLabelElement>(`label[for="${input.id}"]`);
  return label?.firstChild?.textContent?.trim() ?? input.id;
}

function validateForm(form: HTMLFormElement): HTMLElement | null {
  let firstInvalid: HTMLElement | null = null;
  form.querySelectorAll<HTMLInputElement>('input[required]').forEach((input) => {
    const errorEl = document.getElementById(`${input.id}-err`);
    let message = '';
    if (!input.value.trim()) {
      message = format(form.dataset.errorRequired ?? '', { field: fieldLabel(input) });
    } else if (input.type === 'email' && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(input.value.trim())) {
      message = form.dataset.errorEmail ?? '';
    }
    input.setAttribute('aria-invalid', String(Boolean(message)));
    if (errorEl) errorEl.textContent = message;
    if (message && !firstInvalid) firstInvalid = input;
  });
  return firstInvalid;
}

function onSubmit(form: HTMLFormElement): void {
  const status = document.getElementById('form-status')!;
  const firstInvalid = validateForm(form);
  if (firstInvalid) {
    status.className = 'form-status is-error';
    status.textContent = form.dataset.errorSummary ?? '';
    (firstInvalid as HTMLElement).focus();
    return;
  }
  // Showcase only: nothing is sent anywhere.
  const tpl = document.getElementById('form-success') as HTMLTemplateElement;
  status.className = 'form-status is-success';
  status.replaceChildren(tpl.content.cloneNode(true));
  form.reset();
  status.focus();
}

// Event delegation on the app root survives re-renders on language change.
app.addEventListener('click', (event) => {
  const target = event.target as HTMLElement;

  const themeBtn = target.closest<HTMLButtonElement>('[data-theme-choice]');
  if (themeBtn) {
    themeChoice = themeBtn.dataset.themeChoice as ThemeChoice;
    saveThemeChoice(themeChoice);
    applyTheme(themeChoice);
    return;
  }

  const langBtn = target.closest<HTMLButtonElement>('#lang-toggle');
  if (langBtn && isLang(langBtn.dataset.lang)) {
    const next = langBtn.dataset.lang;
    try {
      localStorage.setItem(LANG_KEY, next);
    } catch {
      /* ignore */
    }
    const url = new URL(location.href);
    url.searchParams.delete('lang');
    history.replaceState(null, '', url);
    applyLang(next, true);
    document.getElementById('lang-toggle')?.focus();
    return;
  }

  if (target.closest('#menu-toggle')) {
    setMenu(!document.body.classList.contains('menu-open'));
    return;
  }

  if (target.closest('.site-nav a')) setMenu(false);
});

app.addEventListener('submit', (event) => {
  const form = event.target as HTMLFormElement;
  if (form.id !== 'demo-form') return;
  event.preventDefault();
  onSubmit(form);
});

document.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && document.body.classList.contains('menu-open')) {
    setMenu(false);
    document.getElementById('menu-toggle')?.focus();
  }
});

window.matchMedia('(min-width: 960px)').addEventListener('change', (e) => {
  if (e.matches) setMenu(false);
});

watchSystemTheme(() => themeChoice);
applyLang(lang, lang !== DEFAULT_LANG);

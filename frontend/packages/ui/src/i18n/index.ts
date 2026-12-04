import i18next, { type Resource, type i18n as I18n } from 'i18next';
import { initReactI18next } from 'react-i18next';
import commonEn from './locales/en.json';
import commonSr from './locales/sr-Latn.json';

export const SUPPORTED_LANGUAGES = ['sr-Latn', 'en'] as const;
export type Language = (typeof SUPPORTED_LANGUAGES)[number];
export const DEFAULT_LANGUAGE: Language = 'sr-Latn';
export const LANGUAGE_STORAGE_KEY = 'tms-lang';

export function readStoredLanguage(): Language {
  try {
    const v = localStorage.getItem(LANGUAGE_STORAGE_KEY);
    if (v && (SUPPORTED_LANGUAGES as readonly string[]).includes(v)) return v as Language;
  } catch {
    /* storage unavailable */
  }
  return DEFAULT_LANGUAGE;
}

function applyHtmlLang(lng: string) {
  if (typeof document !== 'undefined') document.documentElement.lang = lng;
}

export interface CreateI18nOptions {
  /** App namespace name, e.g. "office" or "driver". Becomes the default namespace. */
  namespace: string;
  resources: Record<Language, Record<string, unknown>>;
  language?: Language;
}

/**
 * Creates and initialises an i18next instance with the shared `common` namespace
 * plus the app namespace. Persists language changes and keeps <html lang> in sync.
 */
export function createI18n({ namespace, resources, language }: CreateI18nOptions): I18n {
  const instance = i18next.createInstance();
  const res: Resource = {
    'sr-Latn': { common: commonSr, [namespace]: resources['sr-Latn'] },
    en: { common: commonEn, [namespace]: resources.en },
  };
  const lng = language ?? readStoredLanguage();
  void instance.use(initReactI18next).init({
    resources: res,
    lng,
    fallbackLng: DEFAULT_LANGUAGE,
    supportedLngs: [...SUPPORTED_LANGUAGES],
    ns: ['common', namespace],
    defaultNS: namespace,
    fallbackNS: 'common',
    interpolation: { escapeValue: false },
    // optional backend params may be absent: render nothing instead of the raw {{placeholder}}
    missingInterpolationHandler: () => '',
    returnNull: false,
    initAsync: false,
  });
  applyHtmlLang(lng);
  instance.on('languageChanged', (l) => {
    applyHtmlLang(l);
    try {
      localStorage.setItem(LANGUAGE_STORAGE_KEY, l);
    } catch {
      /* ignore */
    }
  });
  return instance;
}

export { commonEn, commonSr };

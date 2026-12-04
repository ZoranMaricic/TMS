import { createI18n } from '@tms/ui';
import en from './locales/en.json';
import sr from './locales/sr-Latn.json';

export const i18n = createI18n({ namespace: 'driver', resources: { 'sr-Latn': sr, en } });

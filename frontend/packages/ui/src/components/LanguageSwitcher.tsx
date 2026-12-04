import { useTranslation } from 'react-i18next';
import { SUPPORTED_LANGUAGES, type Language } from '../i18n';
import { Segmented } from './Segmented';

const SHORT: Record<Language, string> = { 'sr-Latn': 'SR', en: 'EN' };

export function LanguageSwitcher({ tone, compact, className }: { tone?: 'surface' | 'chrome'; compact?: boolean; className?: string }) {
  const { t, i18n } = useTranslation('common');
  const current = (SUPPORTED_LANGUAGES as readonly string[]).includes(i18n.language) ? (i18n.language as Language) : 'sr-Latn';
  return (
    <Segmented
      label={t('language.label')}
      value={current}
      options={SUPPORTED_LANGUAGES.map((l) => ({ value: l, label: t(`language.${l}`), short: compact ? SHORT[l] : undefined }))}
      onChange={(l) => void i18n.changeLanguage(l)}
      tone={tone}
      className={className}
      testId="language-switcher"
    />
  );
}

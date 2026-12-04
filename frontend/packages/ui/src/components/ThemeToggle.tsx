import { useTranslation } from 'react-i18next';
import { useTheme, type ThemePreference } from '../theme/ThemeProvider';
import { Segmented } from './Segmented';

export function ThemeToggle({ tone, compact, className }: { tone?: 'surface' | 'chrome'; compact?: boolean; className?: string }) {
  const { t } = useTranslation('common');
  const { preference, setPreference } = useTheme();
  const icons: Record<ThemePreference, string> = { light: '☀', dark: '☾', system: '◑' };
  const opts = (['light', 'dark', 'system'] as const).map((v) => ({
    value: v,
    label: t(`theme.${v}`),
    short: compact ? icons[v] : undefined,
  }));
  return (
    <Segmented
      label={t('theme.label')}
      value={preference}
      options={opts}
      onChange={setPreference}
      tone={tone}
      className={className}
      testId="theme-toggle"
    />
  );
}

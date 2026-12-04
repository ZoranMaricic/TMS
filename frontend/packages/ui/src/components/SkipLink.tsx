import { useTranslation } from 'react-i18next';

export function SkipLink({ target = 'main' }: { target?: string }) {
  const { t } = useTranslation('common');
  return (
    <a
      href={`#${target}`}
      className="absolute top-3 -left-[9999px] z-50 rounded-lg bg-surface px-3.5 py-2.5 font-semibold text-ink focus:left-3"
    >
      {t('skipLink')}
    </a>
  );
}

import { Card, CardTitle, LanguageSwitcher, ThemeToggle } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { CompanySettings } from '../components/CompanySettings';
import { PageHeader } from '../components/PageHeader';
import { useMe } from '@tms/api-client';
import { Link } from 'react-router';

export function SettingsPage() {
  const { t } = useTranslation();
  const me = useMe();
  return (
    <>
      <title>{`${t('common:settings.title')} · TMS`}</title>
      <PageHeader title={t('common:settings.title')} />
      <Card className="flex max-w-xl flex-col gap-5">
        <CardTitle>{t('common:settings.appearance')}</CardTitle>
        <div className="flex flex-col gap-2">
          <span className="text-[13px] font-medium" id="lang-label">
            {t('common:language.label')}
          </span>
          <LanguageSwitcher />
          <span className="text-xs text-muted">{t('common:settings.languageHint')}</span>
        </div>
        <div className="flex flex-col gap-2">
          <span className="text-[13px] font-medium">{t('common:theme.label')}</span>
          <ThemeToggle />
          <span className="text-xs text-muted">{t('common:settings.themeHint')}</span>
        </div>
      </Card>
      {me.data?.permissions.includes('finance.read') && <CompanySettings />}
      <Card className="flex max-w-xl flex-col gap-2">
        <CardTitle>{t('settings.shortcuts')}</CardTitle>
        <dl className="m-0 grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-[13px]">
          {(['search', 'newOrder', 'confirmPlan'] as const).map((k) => (
            <div key={k} className="contents">
              <dt>
                <kbd className="rounded border border-border px-1.5 text-xs">{t(`settings.keys.${k}`)}</kbd>
              </dt>
              <dd className="m-0 text-muted">{t(`settings.actions.${k}`)}</dd>
            </div>
          ))}
        </dl>
      </Card>
      {(import.meta.env.DEV || import.meta.env.VITE_PLATFORM_ADMIN === 'true') && (
        <p className="m-0 text-xs text-muted">
          <Link to="/platform">{t('platform.link')}</Link>
        </p>
      )}
    </>
  );
}

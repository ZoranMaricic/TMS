import { request } from '@tms/api-client';
import { Button, LanguageSwitcher, ThemeToggle, useToast } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { BottomBar, ScreenHeader } from '../components/ScreenHeader';

export function SettingsPage() {
  const { t } = useTranslation();
  const toast = useToast();
  return (
    <>
      <title>{`${t('common:settings.title')} · TMS`}</title>
      <ScreenHeader back="/" backLabel={t('backToTrips')} title={t('common:settings.title')} />
      <main id="main" className="flex flex-1 flex-col gap-5 px-4 py-4">
        <section className="flex flex-col gap-2">
          <h2 className="m-0 text-[13px] font-semibold">{t('common:language.label')}</h2>
          <LanguageSwitcher className="[&>button]:min-h-12 [&>button]:text-[15px]" />
          <p className="m-0 text-xs text-muted">{t('common:settings.languageHint')}</p>
        </section>
        <section className="flex flex-col gap-2">
          <h2 className="m-0 text-[13px] font-semibold">{t('common:theme.label')}</h2>
          <ThemeToggle className="[&>button]:min-h-12 [&>button]:text-[15px]" />
          <p className="m-0 text-xs text-muted">{t('common:settings.themeHint')}</p>
        </section>
      </main>
      <BottomBar>
        <Button
          variant="secondary"
          size="touch"
          onClick={() =>
            void request('/api/auth/logout', { method: 'POST' })
              .then(() => toast(t('loggedOut')))
              .catch(() => toast(t('send.notSentTitle'), 'error'))
          }
        >
          {t('logout')}
        </Button>
      </BottomBar>
    </>
  );
}

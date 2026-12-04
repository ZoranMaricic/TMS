import { isApiError, platformLogin, usePlatformMe } from '@tms/api-client';
import { ErrorState, LanguageSwitcher, LoginForm, PageSkeleton, SkipLink, ThemeToggle } from '@tms/ui';
import { useQueryClient } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';

/** Platform admin sign-in: shown while /api/platform/auth/me answers 401. Company users can't sign in here. */
export function AuthGate({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const me = usePlatformMe();
  if (me.isPending) return <PageSkeleton rows={2} className="mx-auto mt-16 max-w-sm" />;
  if (me.isError && isApiError(me.error) && me.error.status === 401) {
    return (
      <>
        <SkipLink />
        <div className="flex min-h-screen flex-col bg-bg text-sm text-ink">
          <header className="flex items-center justify-between gap-3 px-6 py-4">
            <span className="font-display text-[15px] font-bold">{t('layout.product')}</span>
            <div className="flex gap-2">
              <LanguageSwitcher compact />
              <ThemeToggle compact />
            </div>
          </header>
          <main id="main" className="flex-1 px-4">
            <title>{`${t('signIn.title')} · ${t('layout.product')}`}</title>
            <LoginForm
              title={t('signIn.title')}
              onSubmit={async (email, password) => {
                await platformLogin(email, password);
                await qc.invalidateQueries();
              }}
            />
            <p className="mx-auto mt-4 max-w-sm text-center text-[13px] text-muted">{t('signIn.hint')}</p>
          </main>
        </div>
      </>
    );
  }
  if (me.isError) return <ErrorState className="m-8" requestId={null} onRetry={() => void me.refetch()} />;
  return <>{children}</>;
}

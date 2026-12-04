import { SkipLink, useOnlineStatus } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { useDriverMe } from '@tms/api-client';
import { Outlet } from 'react-router';
import { AuthGate } from './AuthGate';

export function DriverShell() {
  const { t } = useTranslation();
  const online = useOnlineStatus();
  const me = useDriverMe();
  return (
    <div className="mx-auto flex min-h-dvh w-full max-w-[480px] flex-col bg-bg text-ink shadow-[0_0_0_1px_var(--border)]">
      <SkipLink />
      {!online && (
        <div role="status" className="sticky top-0 z-30 bg-offline px-4 py-2 text-center text-[13px] font-semibold text-[#1c1917]" data-testid="offline-banner">
          {t('offline.banner')}
        </div>
      )}
      <AuthGate me={me}>
        <Outlet />
      </AuthGate>
    </div>
  );
}

import { useMe } from '@tms/api-client';
import { EmptyState, NoPermission } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '../components/PageHeader';

/** Fleet workspace is outside the 11 designed screens; it demonstrates the no-permission state. */
export function FleetPage() {
  const { t } = useTranslation();
  const me = useMe();
  const allowed = me.data?.permissions.includes('fleet.read');
  return (
    <>
      <title>{`${t('nav.fleet')} · TMS`}</title>
      <PageHeader title={t('nav.fleet')} subtitle={t('fleet.subtitle')} />
      {me.isPending ? null : allowed ? (
        <EmptyState title={t('fleet.emptyTitle')} body={t('fleet.emptyBody')} />
      ) : (
        <NoPermission permission={t('permissions.fleetRead')} />
      )}
    </>
  );
}

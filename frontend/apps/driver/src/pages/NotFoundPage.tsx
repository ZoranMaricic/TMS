import { NotFound } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ScreenHeader } from '../components/ScreenHeader';

export function NotFoundPage() {
  const { t } = useTranslation();
  return (
    <>
      <ScreenHeader back="/" backLabel={t('backToTrips')} title="TMS" />
      <main id="main" className="p-4">
        <NotFound action={<Link to="/">{t('backToTrips')}</Link>} />
      </main>
    </>
  );
}

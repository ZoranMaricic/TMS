import { NotFound } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';

export function NotFoundPage() {
  const { t } = useTranslation();
  return <NotFound action={<Link to="/">{t('layout.backToOverview')}</Link>} />;
}

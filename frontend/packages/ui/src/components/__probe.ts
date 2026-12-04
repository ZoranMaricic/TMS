import { useTranslation } from 'react-i18next';
import { formatMoney, toLocale } from '../lib/format';

/** Test helper: formats a fixed amount in the current language. */
export function useFormatProbe() {
  const { i18n } = useTranslation();
  return formatMoney({ amount: '1240.00', currency: 'EUR' }, toLocale(i18n.language));
}

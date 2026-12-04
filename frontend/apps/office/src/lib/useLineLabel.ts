import type { PriceLine } from '@tms/api-client';
import { useTranslation } from 'react-i18next';

export function useLineLabel() {
  const { t } = useTranslation();
  return (line: Pick<PriceLine, 'kind' | 'params' | 'description'>) => line.description ?? t(`lines.${line.kind}`, line.params);
}

import { isApiError } from '@tms/api-client';
import { ErrorState, NoPermission, NotFound, PageSkeleton } from '@tms/ui';
import type { UseQueryResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';

/**
 * Renders the designed loading (skeleton), error (with request id), not-found and no-permission
 * states for a query, or the children with data.
 */
export function QueryState<T>({
  query,
  children,
  permission,
  skeletonRows,
}: {
  query: UseQueryResult<T>;
  children: (data: T) => ReactNode;
  permission?: string;
  skeletonRows?: number;
}) {
  const { t } = useTranslation();
  if (query.isPending) return <PageSkeleton rows={skeletonRows} />;
  if (query.isError) {
    const err = query.error;
    if (isApiError(err)) {
      if (err.isNotFound) return <NotFound action={<Link to="/">{t('layout.backToOverview')}</Link>} />;
      if (err.isForbidden) return <NoPermission permission={permission ?? t('permissions.unknown')} />;
      return <ErrorState requestId={err.requestId} code={err.problem.code} params={err.problem.params} onRetry={() => void query.refetch()} />;
    }
    return <ErrorState onRetry={() => void query.refetch()} />;
  }
  return <>{children(query.data as T)}</>;
}

import { isApiError } from '@tms/api-client';
import { ErrorState, NotFound, Skeleton } from '@tms/ui';
import type { UseQueryResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';

export function DriverSkeleton() {
  const { t } = useTranslation();
  return (
    <div className="flex flex-col gap-3 p-4" role="status" aria-live="polite">
      <span className="sr-only">{t('common:states.loading')}</span>
      <Skeleton className="h-44 rounded-[14px]" />
      <Skeleton className="h-16 rounded-xl" />
      <Skeleton className="h-16 rounded-xl" />
    </div>
  );
}

export function QueryState<T>({ query, children }: { query: UseQueryResult<T>; children: (data: T) => ReactNode }) {
  const { t } = useTranslation();
  if (query.isPending) return <DriverSkeleton />;
  if (query.isError) {
    const e = query.error;
    if (isApiError(e) && e.isNotFound)
      return (
        <div className="p-4">
          <NotFound action={<Link to="/">{t('backToTrips')}</Link>} />
        </div>
      );
    return (
      <div className="p-4">
        <ErrorState requestId={isApiError(e) ? e.requestId : null} code={isApiError(e) ? e.problem.code : undefined} params={isApiError(e) ? e.problem.params : undefined} onRetry={() => void query.refetch()} />
      </div>
    );
  }
  return <>{children(query.data as T)}</>;
}

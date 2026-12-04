import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { cn } from '../lib/cn';
import { Button } from './Button';

export function Skeleton({ className, ...props }: React.HTMLAttributes<HTMLDivElement>) {
  return <div aria-hidden="true" className={cn('animate-pulse rounded-md bg-surface-2', className)} {...props} />;
}

/** Page-level skeleton: a few blocks shaped like the real layout; announces loading politely. */
export function PageSkeleton({ rows = 3, className }: { rows?: number; className?: string }) {
  const { t } = useTranslation('common');
  return (
    <div className={cn('flex flex-col gap-4', className)} role="status" aria-live="polite">
      <span className="sr-only">{t('states.loading')}</span>
      <Skeleton className="h-8 w-72" />
      <Skeleton className="h-4 w-96 max-w-full" />
      <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
        {Array.from({ length: 4 }, (_, i) => (
          <Skeleton key={i} className="h-24 rounded-xl" />
        ))}
      </div>
      {Array.from({ length: rows }, (_, i) => (
        <Skeleton key={i} className="h-40 rounded-xl" />
      ))}
    </div>
  );
}

export function EmptyState({ title, body, action, className }: { title: string; body?: string; action?: ReactNode; className?: string }) {
  return (
    <div className={cn('flex flex-col items-center gap-2 rounded-xl border border-dashed border-border-strong px-6 py-10 text-center', className)}>
      <p className="m-0 font-semibold">{title}</p>
      {body && <p className="m-0 max-w-md text-[13px] text-muted">{body}</p>}
      {action && <div className="mt-2">{action}</div>}
    </div>
  );
}

export function ErrorState({
  title,
  body,
  requestId,
  code,
  params,
  onRetry,
  className,
}: {
  title?: string;
  body?: string;
  requestId?: string | null;
  /** Backend error code (+ params): translated under common:errors.<code>, generic text otherwise. */
  code?: string;
  params?: Record<string, string>;
  onRetry?: () => void;
  className?: string;
}) {
  const { t } = useTranslation('common');
  const [copied, setCopied] = useState(false);
  return (
    <div role="alert" className={cn('flex flex-col gap-2 rounded-xl border border-warn-border bg-warn-soft px-5 py-4 text-warn-ink-strong', className)}>
      <p className="m-0 font-semibold">{title ?? t('states.errorTitle')}</p>
      <p className="m-0 text-[13px]">{body ?? (code ? t(`errors.${code}`, { ...params, defaultValue: t('states.errorBody') }) : t('states.errorBody'))}</p>
      <div className="flex flex-wrap items-center gap-2">
        {requestId && (
          <>
            <code className="rounded bg-surface px-2 py-1 text-xs text-ink" data-testid="request-id">
              {t('states.requestId', { id: requestId })}
            </code>
            <Button
              variant="secondary"
              size="sm"
              onClick={() => {
                void navigator.clipboard?.writeText(requestId).then(() => setCopied(true));
              }}
            >
              {copied ? t('states.copied') : t('states.copyRequestId')}
            </Button>
          </>
        )}
        {onRetry && (
          <Button variant="warn" size="sm" onClick={onRetry}>
            {t('retry')}
          </Button>
        )}
      </div>
    </div>
  );
}

export function NoPermission({ permission, className }: { permission: string; className?: string }) {
  const { t } = useTranslation('common');
  return (
    <div className={cn('flex flex-col gap-1 rounded-xl border border-border bg-surface px-5 py-6', className)} role="note">
      <p className="m-0 font-semibold">
        <span aria-hidden="true">🔒 </span>
        {t('states.noPermissionTitle')}
      </p>
      <p className="m-0 text-[13px] text-muted">{t('states.noPermissionBody', { permission })}</p>
    </div>
  );
}

export function NotFound({ className, action }: { className?: string; action?: ReactNode }) {
  const { t } = useTranslation('common');
  return <EmptyState className={className} title={t('states.notFoundTitle')} body={t('states.notFoundBody')} action={action} />;
}

/** Full-page notice on the hosts of a deactivated company (the server answers 403 tenant_deactivated to every request). */
export function CompanyDeactivated({ company, className }: { company?: string; className?: string }) {
  const { t } = useTranslation('common');
  return (
    <main id="main" className={cn('flex-1 px-4', className)}>
      <div role="alert" className="mx-auto mt-16 flex w-full max-w-sm flex-col gap-2 rounded-xl border border-border bg-surface p-6">
        <h1 className="m-0 font-display text-2xl font-semibold">{t('states.deactivatedTitle')}</h1>
        <p className="m-0 text-[14px] text-muted">{company ? t('states.deactivatedBodyNamed', { company }) : t('errors.tenant_deactivated')}</p>
      </div>
    </main>
  );
}

import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { cn } from '../lib/cn';
import { Button } from './Button';

/**
 * Shown on 409/422. Never clears the user's input: the form stays as typed; the banner names the cause
 * (segment/resource/field) and offers to load the newer version for comparison.
 */
export function ConflictBanner({
  title,
  children,
  onReload,
  onDismiss,
  requestId,
  actions,
  className,
}: {
  title?: string;
  children?: ReactNode;
  onReload?: () => void;
  onDismiss?: () => void;
  requestId?: string | null;
  actions?: ReactNode;
  className?: string;
}) {
  const { t } = useTranslation('common');
  return (
    <div
      role="alert"
      className={cn(
        'flex flex-wrap items-center justify-between gap-2.5 rounded-lg border border-warn-border bg-warn-soft px-3 py-2.5 text-[13px] text-warn-ink-strong',
        className,
      )}
    >
      <div className="flex min-w-0 flex-col gap-0.5">
        <strong>{title ?? t('conflict.title')}</strong>
        <span>{children ?? t('conflict.body')}</span>
        {requestId && <span className="text-xs opacity-80">{t('states.requestId', { id: requestId })}</span>}
      </div>
      <div className="flex flex-wrap gap-1.5">
        {actions}
        {onReload && (
          <Button variant="warn" size="md" onClick={onReload}>
            {t('conflict.reload')}
          </Button>
        )}
        {onDismiss && (
          <Button variant="warn" size="md" onClick={onDismiss}>
            {t('conflict.dismiss')}
          </Button>
        )}
      </div>
    </div>
  );
}

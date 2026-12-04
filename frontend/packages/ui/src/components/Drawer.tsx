import { Dialog as D } from 'radix-ui';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { cn } from '../lib/cn';

/**
 * Side panel (modal dialog anchored right). Focus is trapped while open and returns to the trigger
 * on close; Escape and the backdrop close it.
 */
export function Drawer({
  open,
  onOpenChange,
  title,
  header,
  footer,
  children,
  className,
  testId,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  /** accessible name */
  title: string;
  header?: ReactNode;
  footer?: ReactNode;
  children: ReactNode;
  className?: string;
  testId?: string;
}) {
  const { t } = useTranslation('common');
  return (
    <D.Root open={open} onOpenChange={onOpenChange}>
      <D.Portal>
        <D.Overlay className="fixed inset-0 z-40 bg-overlay" />
        <D.Content
          data-testid={testId}
          aria-describedby={undefined}
          className={cn(
            'fixed top-2 right-2 bottom-2 z-50 flex w-[min(480px,calc(100vw-16px))] flex-col overflow-hidden rounded-[14px] bg-surface text-ink shadow-drawer outline-none',
            className,
          )}
        >
          <div className="flex items-start gap-3 border-b border-border-subtle px-5 pt-5 pb-4">
            <div className="min-w-0 flex-1">
              <D.Title className={cn('m-0', header ? 'sr-only' : 'text-lg font-semibold')}>{title}</D.Title>
              {header}
            </div>
            <D.Close
              aria-label={t('closePanel', { name: title })}
              className="inline-flex h-9 w-9 flex-none items-center justify-center rounded-lg border-0 bg-transparent text-muted hover:bg-surface-2 hover:text-ink"
            >
              <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
                <path d="M18 6 6 18M6 6l12 12" />
              </svg>
            </D.Close>
          </div>
          <div className="flex flex-1 flex-col gap-[22px] overflow-y-auto px-5 pt-[18px] pb-6">{children}</div>
          {footer && <div className="flex flex-wrap gap-2 border-t border-border-subtle px-5 py-3.5">{footer}</div>}
        </D.Content>
      </D.Portal>
    </D.Root>
  );
}

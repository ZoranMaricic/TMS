import { useOnlineStatus } from '@tms/ui';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';

export function OnlineIndicator() {
  const { t } = useTranslation();
  const online = useOnlineStatus();
  return (
    <span className={`flex items-center gap-1.5 text-xs ${online ? 'text-online-ink' : 'text-chrome-muted'}`}>
      <span aria-hidden="true" className={`h-2 w-2 rounded-full ${online ? 'bg-online' : 'border border-chrome-muted'}`} />
      {online ? t('online') : t('offline.short')}
    </span>
  );
}

/** Dark header: optional back button (44×44), centred title/subtitle, online state. */
export function ScreenHeader({ title, subtitle, back, backLabel, right }: { title: string; subtitle?: string; back?: string; backLabel?: string; right?: ReactNode }) {
  return (
    <header className="flex items-center justify-between gap-2 bg-chrome px-4 py-3.5 text-chrome-strong">
      {back ? (
        <Link
          to={back}
          aria-label={backLabel}
          className="flex h-11 w-11 shrink-0 items-center justify-center rounded-[10px] bg-chrome-2 text-lg text-chrome-strong hover:text-chrome-strong"
        >
          <span aria-hidden="true">‹</span>
        </Link>
      ) : null}
      <div className={`flex min-w-0 flex-col ${back ? 'items-center text-center' : ''}`}>
        <h1 className={`m-0 truncate font-semibold ${back ? 'text-base' : 'text-lg'}`}>{title}</h1>
        {subtitle && <span className="truncate text-xs text-chrome-muted">{subtitle}</span>}
      </div>
      <div className="flex min-w-11 shrink-0 justify-end">{right ?? <OnlineIndicator />}</div>
    </header>
  );
}

/** Thumb-zone bottom area that holds the one primary action. */
export function BottomBar({ children }: { children: ReactNode }) {
  return <div className="sticky bottom-0 z-20 flex flex-col gap-1.5 border-t border-border bg-surface px-4 pt-3 pb-[max(24px,env(safe-area-inset-bottom))]">{children}</div>;
}

export function StopProgress({ index, count, className }: { index: number; count: number; className?: string }) {
  const { t } = useTranslation();
  return (
    <div role="img" aria-label={t('stopOf', { index, count })} className={`grid gap-1 ${className ?? ''}`} style={{ gridTemplateColumns: `repeat(${count}, minmax(0, 1fr))` }}>
      {Array.from({ length: count }, (_, i) => (
        <span key={i} className={`h-1.5 rounded-[3px] ${i + 1 < index ? 'bg-status-done' : i + 1 === index ? 'bg-status-problem' : 'bg-status-empty'}`} />
      ))}
    </div>
  );
}

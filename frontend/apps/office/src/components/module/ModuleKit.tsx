/** Building blocks shared by the office module screens (carrier network, code lists, banks, payroll, VAT, excise). */
import { errorProps, isModuleMissing } from '@tms/api-client';
import { cn, EmptyState, ErrorState, PageSkeleton, Skeleton } from '@tms/ui';
import type { UseQueryResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { card, type Kpi } from '../../lib/moduleKit';


/** Loading, error and "the server does not have this module yet" states around one query. */
export function QueryGate<T>({ query, children, rows = 4 }: { query: UseQueryResult<T>; children: (data: T) => ReactNode; rows?: number }) {
  const { t } = useTranslation();
  if (query.isPending) return <PageSkeleton rows={rows} />;
  if (query.isError) {
    if (isModuleMissing(query.error)) return <EmptyState title={t('modules.missingTitle')} body={t('modules.missingBody')} />;
    return <ErrorState {...errorProps(query.error)} onRetry={() => void query.refetch()} />;
  }
  return <>{children(query.data)}</>;
}

const toneText = { warn: 'text-warn-ink', danger: 'text-danger-ink', success: 'text-success-ink', accent: 'text-primary-ink' } as const;

export function KpiStrip({ label, items }: { label: string; items: Kpi[] }) {
  return (
    <ul aria-label={label} className={cn(card, 'm-0 grid list-none grid-cols-1 p-0 sm:grid-cols-2', items.length >= 5 ? 'xl:grid-cols-5' : items.length === 3 ? 'xl:grid-cols-3' : 'xl:grid-cols-4')} data-testid="module-kpis">
      {items.map((k) => (
        <li key={k.label} className="flex min-w-0 flex-col gap-1 border-b border-border-subtle px-5 py-4 last:border-b-0 sm:border-r sm:border-b-0 sm:last:border-r-0">
          <span className="label-caps">{k.label}</span>
          <span className={cn('tabular font-display text-[22px] leading-7 font-semibold', k.tone && toneText[k.tone])}>{k.value}</span>
          {k.sub && <span className="text-[13px] text-muted">{k.sub}</span>}
        </li>
      ))}
    </ul>
  );
}

/** Placeholder of the same height while the KPI query loads, so the page doesn't jump when the figures arrive. */
export function KpiStripSkeleton({ count = 4 }: { count?: number }) {
  return (
    <div aria-hidden="true" className={cn(card, 'grid grid-cols-1 sm:grid-cols-2', count === 3 ? 'xl:grid-cols-3' : 'xl:grid-cols-4')}>
      {Array.from({ length: count }, (_, i) => (
        <div key={i} className="flex flex-col gap-2 px-5 py-4">
          <Skeleton className="h-3 w-24" />
          <Skeleton className="h-6 w-16" />
          <Skeleton className="h-3 w-32" />
        </div>
      ))}
    </div>
  );
}

/** Filter chips (one pressed at a time), each with an optional count. */
export function Chips<K extends string>({ label, value, items, onChange }: { label: string; value: K; items: { key: K; label: string; count?: number }[]; onChange: (k: K) => void }) {
  return (
    <div role="group" aria-label={label} className="flex flex-wrap gap-1.5">
      {items.map((it) => {
        const on = it.key === value;
        return (
          <button
            key={it.key}
            type="button"
            aria-pressed={on}
            onClick={() => onChange(it.key)}
            className={cn(
              'inline-flex h-8 items-center gap-1.5 rounded-full border px-3 text-[13px] font-medium',
              on ? 'border-primary bg-primary-soft text-primary-ink' : 'border-border bg-surface text-ink hover:bg-surface-sunken',
            )}
          >
            {it.label}
            {it.count !== undefined && <b className="tabular font-semibold">{it.count}</b>}
          </button>
        );
      })}
    </div>
  );
}

export function ModuleHeader({ title, badge, subtitle, actions }: { title: string; badge?: ReactNode; subtitle?: ReactNode; actions?: ReactNode }) {
  return (
    <header className="flex flex-wrap items-start justify-between gap-4">
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-center gap-2.5">
          <h1 className="m-0 font-display text-[28px] leading-[34px] font-semibold">{title}</h1>
          {badge}
        </div>
        {subtitle && <p className="mt-1 mb-0 max-w-[760px] text-muted">{subtitle}</p>}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </header>
  );
}

export function KeyValues({ items }: { items: [string, ReactNode][] }) {
  return (
    <dl className="m-0 grid grid-cols-[minmax(120px,40%)_1fr] gap-x-4 gap-y-2 text-[13.5px]">
      {items.map(([k, v]) => (
        <div key={k} className="contents">
          <dt className="text-muted">{k}</dt>
          <dd className="m-0 min-w-0 break-words">{v}</dd>
        </div>
      ))}
    </dl>
  );
}

const noteTone = { warn: 'border-warn-border bg-warn-soft text-warn-ink', danger: 'border-danger-border bg-danger-soft text-danger-ink', info: 'border-border bg-info-soft text-info-ink' } as const;
export function Note({ tone = 'warn', title, children, testId }: { tone?: keyof typeof noteTone; title?: string; children: ReactNode; testId?: string }) {
  return (
    <div role="note" className={cn('flex flex-col gap-1 rounded-lg border px-3.5 py-2.5 text-[13.5px]', noteTone[tone])} data-testid={testId}>
      {title && <b>{title}</b>}
      {children}
    </div>
  );
}

export function SectionTitle({ children }: { children: ReactNode }) {
  return <h3 className="label-caps m-0 mt-2">{children}</h3>;
}


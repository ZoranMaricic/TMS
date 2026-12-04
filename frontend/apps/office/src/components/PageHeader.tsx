import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';

export interface Crumb {
  label: string;
  to?: string;
}

export function Breadcrumbs({ items }: { items: Crumb[] }) {
  const { t } = useTranslation();
  return (
    <nav aria-label={t('layout.breadcrumb')} className="text-[13px] text-muted">
      <ol className="m-0 flex list-none flex-wrap gap-1 p-0">
        {items.map((c, i) => (
          <li key={i} className="flex gap-1">
            {c.to ? <Link to={c.to}>{c.label}</Link> : <span aria-current="page">{c.label}</span>}
            {i < items.length - 1 && <span aria-hidden="true">/</span>}
          </li>
        ))}
      </ol>
    </nav>
  );
}

export function PageHeader({
  crumbs,
  title,
  badge,
  subtitle,
  actions,
  align = 'end',
}: {
  crumbs?: Crumb[];
  title: ReactNode;
  badge?: ReactNode;
  subtitle?: ReactNode;
  actions?: ReactNode;
  align?: 'end' | 'start';
}) {
  return (
    <>
      {crumbs && <Breadcrumbs items={crumbs} />}
      <div className={`flex flex-wrap justify-between gap-3 ${align === 'end' ? 'items-end' : 'items-start'}`}>
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2.5">
            <h1 className="m-0 font-display text-[28px] leading-[34px] font-semibold">{title}</h1>
            {badge}
          </div>
          {subtitle && <p className="mt-1 mb-0 text-muted">{subtitle}</p>}
        </div>
        {actions && <div className="flex flex-wrap items-start gap-2">{actions}</div>}
      </div>
    </>
  );
}

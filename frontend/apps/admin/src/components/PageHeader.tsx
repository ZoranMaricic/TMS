import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';

export interface Crumb {
  label: string;
  to?: string;
}

export function PageHeader({ crumbs, title, badge, subtitle, actions }: { crumbs?: Crumb[]; title: ReactNode; badge?: ReactNode; subtitle?: ReactNode; actions?: ReactNode }) {
  const { t } = useTranslation();
  return (
    <>
      {crumbs && (
        <nav aria-label={t('layout.breadcrumb')} className="text-[13px] text-muted">
          <ol className="m-0 flex list-none flex-wrap gap-1 p-0">
            {crumbs.map((c, i) => (
              <li key={i} className="flex gap-1">
                {c.to ? <Link to={c.to}>{c.label}</Link> : <span aria-current="page">{c.label}</span>}
                {i < crumbs.length - 1 && <span aria-hidden="true">/</span>}
              </li>
            ))}
          </ol>
        </nav>
      )}
      <div className="flex flex-wrap items-end justify-between gap-3">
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

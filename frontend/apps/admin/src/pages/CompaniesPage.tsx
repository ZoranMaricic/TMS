import { errorProps, useTenants, type Tenant } from '@tms/api-client';
import { Button, EmptyState, ErrorState, Input, PageSkeleton, Pill } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useSearchParams } from 'react-router';
import { Icon } from '../components/Icon';
import { PageHeader } from '../components/PageHeader';
import { ICON } from '../lib/icons';
import { card, hostUrl, table, td, th, useDate } from '../lib/ui';

const norm = (s: string) => s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '');

export function CompaniesPage() {
  const { t } = useTranslation();
  const date = useDate();
  const tenants = useTenants();
  const [params, setParams] = useSearchParams();
  const [q, setQ] = useState(params.get('q') ?? '');
  const search = (v: string) => {
    setQ(v);
    setParams((p) => {
      const n = new URLSearchParams(p);
      if (v) n.set('q', v);
      else n.delete('q');
      return n;
    }, { replace: true });
  };
  const list = tenants.data ?? [];
  const needle = norm(q.trim());
  const rows = needle ? list.filter((x) => norm(`${x.name} ${x.key} ${x.hosts.join(' ')}`).includes(needle)) : list;
  const active = list.filter((x) => x.status === 'active').length;

  return (
    <>
      <title>{`${t('companies.title')} · ${t('layout.product')}`}</title>
      <PageHeader
        title={t('companies.title')}
        subtitle={tenants.data ? t('companies.subtitle', { count: list.length, active }) : undefined}
        actions={
          <Button asChild>
            <Link to="/companies/new">
              <Icon d={ICON.plus} />
              {t('companies.new')}
            </Link>
          </Button>
        }
      />
      {tenants.isPending ? (
        <PageSkeleton rows={4} />
      ) : tenants.isError ? (
        <ErrorState {...errorProps(tenants.error)} onRetry={() => void tenants.refetch()} />
      ) : (
        <>
          <div role="search" className="flex max-w-md items-center gap-2">
            <label htmlFor="company-search" className="sr-only">
              {t('companies.searchLabel')}
            </label>
            <Input id="company-search" type="search" placeholder={t('companies.searchPlaceholder')} value={q} onChange={(e) => search(e.target.value)} className="flex-1" />
          </div>
          <p role="status" className="sr-only">
            {needle ? t('companies.found', { count: rows.length }) : ''}
          </p>
          {rows.length === 0 ? (
            <EmptyState title={needle ? t('companies.noMatch', { q }) : t('companies.empty')} body={needle ? t('companies.noMatchBody') : t('companies.emptyBody')} />
          ) : (
            <div className={`${card} overflow-x-auto`}>
              <table className={table}>
                <caption className="sr-only">{t('companies.title')}</caption>
                <thead>
                  <tr>
                    <th scope="col" className={th}>{t('companies.cols.company')}</th>
                    <th scope="col" className={th}>{t('companies.cols.hosts')}</th>
                    <th scope="col" className={th}>{t('companies.cols.status')}</th>
                    <th scope="col" className={`${th} text-right`}>{t('companies.cols.users')}</th>
                    <th scope="col" className={th}>{t('companies.cols.created')}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((x) => (
                    <Row key={x.key} x={x} created={date(x.createdAt)} />
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </>
  );
}

function Row({ x, created }: { x: Tenant; created: string }) {
  const { t } = useTranslation();
  return (
    <tr data-testid="company-row">
      <th scope="row" className={`${td} font-normal`}>
        <Link to={`/companies/${encodeURIComponent(x.key)}`} className="font-semibold">
          {x.name}
        </Link>
        <div className="id-mono text-[12.5px] text-muted">{x.key}</div>
      </th>
      <td className={td}>
        <ul className="m-0 flex list-none flex-col gap-0.5 p-0">
          {x.hosts.map((h) => (
            <li key={h}>
              <a href={hostUrl(h)} target="_blank" rel="noreferrer" className="id-mono text-[12.5px]">
                {h}
                <span className="sr-only"> {t('newWindow')}</span>
              </a>
            </li>
          ))}
        </ul>
      </td>
      <td className={td}>
        <Pill tone={x.status === 'active' ? 'success' : 'muted'}>{t(`status.${x.status}`)}</Pill>
      </td>
      <td className={`${td} tabular text-right`}>{x.userCount ?? '—'}</td>
      <td className={`${td} whitespace-nowrap`}>{created}</td>
    </tr>
  );
}

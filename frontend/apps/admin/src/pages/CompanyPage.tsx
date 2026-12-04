import { errorProps, HOST_PATTERN, hostKind, isApiError, useTenant, useTenantStatus, useUpdateTenant, type Tenant } from '@tms/api-client';
import { Button, Card, CardTitle, Dialog, ErrorState, Field, Input, NotFound, PageSkeleton, Pill, Textarea, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { CopyButton } from '../components/CopyButton';
import { PageHeader } from '../components/PageHeader';
import { errorCode, hostUrl, useDate, useErrorText } from '../lib/ui';

/** Hosts in the order shown: office, driver, then any extra host. */
const sortHosts = (key: string, hosts: string[]) => [...hosts].sort((a, b) => rank(key, a) - rank(key, b) || a.localeCompare(b));
const rank = (key: string, h: string) => (hostKind(key, h) === 'driver' ? 1 : h.startsWith(`${key}.`) ? 0 : 2);

export function CompanyPage() {
  const { t } = useTranslation();
  const { key = '' } = useParams();
  const tenant = useTenant(key);
  if (tenant.isPending) return <PageSkeleton rows={3} />;
  if (tenant.isError) {
    if (isApiError(tenant.error) && tenant.error.status === 404) return <NotFound action={<Link to="/">{t('nav.companies')}</Link>} />;
    return <ErrorState {...errorProps(tenant.error)} onRetry={() => void tenant.refetch()} />;
  }
  return <Company key={`${tenant.data.name}|${tenant.data.hosts.join(',')}`} x={tenant.data} />;
}

function Company({ x }: { x: Tenant }) {
  const { t } = useTranslation();
  const date = useDate();
  const toast = useToast();
  const errText = useErrorText();
  const update = useUpdateTenant();
  const [name, setName] = useState(x.name);
  const shown = sortHosts(x.key, x.hosts);
  const [hosts, setHosts] = useState(shown.join('\n'));
  const [errs, setErrs] = useState<{ name?: string; hosts?: string; form?: string }>({});
  const [confirm, setConfirm] = useState<null | 'activate' | 'deactivate'>(null);
  const active = x.status === 'active';
  const hostList = hosts
    .split(/[\s,]+/)
    .map((h) => h.trim().toLowerCase())
    .filter(Boolean);
  const dirty = name.trim() !== x.name || [...hostList].sort().join('\n') !== [...x.hosts].sort().join('\n');

  return (
    <>
      <title>{`${x.name} · ${t('layout.product')}`}</title>
      <PageHeader
        crumbs={[{ label: t('companies.title'), to: '/' }, { label: x.name }]}
        title={x.name}
        badge={<Pill tone={active ? 'success' : 'muted'}>{t(`status.${x.status}`)}</Pill>}
        subtitle={<span className="id-mono">{x.key}</span>}
      />
      <div className="grid max-w-5xl grid-cols-1 gap-[18px] lg:grid-cols-[1fr_340px]">
        <div className="flex min-w-0 flex-col gap-[18px]">
          <Card className="flex flex-col gap-3">
            <CardTitle>{t('company.addresses')}</CardTitle>
            <dl className="m-0 grid grid-cols-1 gap-x-4 gap-y-2 sm:grid-cols-[max-content_1fr]" data-testid="company-hosts">
              {shown.map((h) => (
                <div key={h} className="contents">
                  <dt className="text-[13px] text-muted sm:pt-1.5">{rank(x.key, h) === 0 ? t('newCompany.office') : rank(x.key, h) === 1 ? t('newCompany.driver') : t('company.extraHost')}</dt>
                  <dd className="m-0 flex min-w-0 flex-wrap items-center gap-2">
                    <a href={hostUrl(h)} target="_blank" rel="noreferrer" className="id-mono break-all">
                      {hostUrl(h)}
                      <span className="sr-only"> {t('newWindow')}</span>
                    </a>
                    <CopyButton value={hostUrl(h)} what={h} />
                  </dd>
                </div>
              ))}
            </dl>
          </Card>

          <Card>
            <CardTitle>{t('company.edit')}</CardTitle>
            <form
              noValidate
              className="mt-3 flex flex-col gap-3"
              onSubmit={(e) => {
                e.preventDefault();
                const bad = hostList.find((h) => !HOST_PATTERN.test(h));
                const next = {
                  name: name.trim() ? undefined : t('newCompany.nameRequired'),
                  hosts: !hostList.length ? t('common:errors.hosts_required') : bad ? t('common:errors.invalid_host', { host: bad }) : undefined,
                };
                setErrs(next);
                if (next.name || next.hosts) return;
                update.mutate(
                  { key: x.key, patch: { name: name.trim(), hosts: hostList } },
                  {
                    onSuccess: () => toast(t('company.saved', { name: name.trim() }), 'success'),
                    onError: (err) => {
                      const code = errorCode(err);
                      if (['host_taken', 'invalid_host', 'hosts_required'].includes(code)) setErrs({ hosts: errText(err) });
                      else if (code === 'name_required') setErrs({ name: errText(err) });
                      else setErrs({ form: errText(err) });
                    },
                  },
                );
              }}
            >
              <Field label={t('newCompany.name')} error={errs.name}>
                {(p) => <Input {...p} value={name} onChange={(e) => setName(e.target.value)} />}
              </Field>
              <Field label={t('company.hosts')} hint={t('company.hostsHint', { key: x.key })} error={errs.hosts}>
                {(p) => <Textarea {...p} rows={3} className="id-mono" spellCheck={false} value={hosts} onChange={(e) => setHosts(e.target.value)} />}
              </Field>
              {errs.form && (
                <p role="alert" className="m-0 rounded-lg border border-danger-border bg-danger-soft px-3 py-2.5 text-danger-ink">
                  {errs.form}
                </p>
              )}
              <div className="flex gap-2">
                <Button type="submit" size="md" aria-disabled={!dirty || update.isPending || undefined} onClick={(e) => !dirty && e.preventDefault()}>
                  {t('company.save')}
                </Button>
                {dirty && (
                  <Button type="button" variant="secondary" size="md" onClick={() => {
                      setName(x.name);
                      setHosts(shown.join('\n'));
                      setErrs({});
                    }}>
                    {t('company.discard')}
                  </Button>
                )}
              </div>
            </form>
          </Card>
        </div>

        <div className="flex min-w-0 flex-col gap-[18px]">
          <Card>
            <CardTitle>{t('company.details')}</CardTitle>
            <dl className="mt-3 mb-0 grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-[13.5px]">
              <dt className="text-muted">{t('company.key')}</dt>
              <dd className="id-mono m-0">{x.key}</dd>
              <dt className="text-muted">{t('company.database')}</dt>
              <dd className="id-mono m-0 break-all">{x.databaseName}</dd>
              <dt className="text-muted">{t('companies.cols.users')}</dt>
              <dd className="tabular m-0">{x.userCount == null ? '—' : t('company.usersActive', { active: x.activeUserCount ?? 0, count: x.userCount })}</dd>
              <dt className="text-muted">{t('companies.cols.created')}</dt>
              <dd className="m-0">{date(x.createdAt)}</dd>
              {x.deactivatedAt && (
                <>
                  <dt className="text-muted">{t('company.deactivatedAt')}</dt>
                  <dd className="m-0">{date(x.deactivatedAt)}</dd>
                </>
              )}
            </dl>
          </Card>
          <Card className="flex flex-col gap-3">
            <CardTitle>{t('company.access')}</CardTitle>
            <p className="m-0 text-[13px] text-muted">{active ? t('company.activeHint') : t('company.deactivatedHint')}</p>
            <Button type="button" variant={active ? 'warn' : 'primary'} size="md" className="self-start" onClick={() => setConfirm(active ? 'deactivate' : 'activate')}>
              {active ? t('company.deactivate') : t('company.activate')}
            </Button>
          </Card>
        </div>
      </div>
      {confirm && <StatusDialog x={x} action={confirm} onClose={() => setConfirm(null)} />}
    </>
  );
}

function StatusDialog({ x, action, onClose }: { x: Tenant; action: 'activate' | 'deactivate'; onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const errText = useErrorText();
  const status = useTenantStatus();
  const [err, setErr] = useState<string | undefined>();
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t(`company.${action}Title`, { name: x.name })} description={t(`company.${action}Body`, { name: x.name })}>
      {err && (
        <p role="alert" className="mt-3 mb-0 text-danger-ink">
          {err}
        </p>
      )}
      <div className="mt-4 flex justify-end gap-2">
        <Button type="button" variant="secondary" size="sm" onClick={onClose}>
          {t('common:cancel')}
        </Button>
        <Button
          type="button"
          size="sm"
          variant={action === 'deactivate' ? 'warn' : 'primary'}
          aria-disabled={status.isPending || undefined}
          onClick={() =>
            !status.isPending &&
            status.mutate(
              { key: x.key, action },
              {
                onSuccess: () => {
                  toast(t(`company.${action}d`, { name: x.name }), 'success');
                  onClose();
                },
                onError: (e) => setErr(errText(e)),
              },
            )
          }
        >
          {t(`company.${action}`)}
        </Button>
      </div>
    </Dialog>
  );
}

import { hostKind, tenantHosts, tenantKeyProblem, useCreateTenant, useTenants, type Tenant } from '@tms/api-client';
import { Button, Card, CardTitle, Field, Input } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { CopyButton } from '../components/CopyButton';
import { Icon } from '../components/Icon';
import { PageHeader } from '../components/PageHeader';
import { PasswordField } from '../components/PasswordField';
import { ICON } from '../lib/icons';
import { errorCode, hostUrl, keyFromName, passwordStrength, useErrorText, useHostSuffix } from '../lib/ui';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
type Errs = Partial<Record<'name' | 'key' | 'email' | 'displayName' | 'password' | 'form', string>>;
/** Which form field a server error belongs to (anything else shows above the buttons). */
const FIELD_BY_CODE: Record<string, keyof Errs | undefined> = {
  invalid_tenant_key: 'key',
  tenant_key_reserved: 'key',
  tenant_exists: 'key',
  name_required: 'name',
  invalid_email: 'email',
  email_taken: 'email',
  weak_password: 'password',
};

export function NewCompanyPage() {
  const { t } = useTranslation();
  const errText = useErrorText();
  const tenants = useTenants();
  const create = useCreateTenant();
  const [v, setV] = useState({ name: '', key: '', email: '', displayName: '', password: '' });
  const [keyTouched, setKeyTouched] = useState(false);
  const [generated, setGenerated] = useState(false);
  const [errs, setErrs] = useState<Errs>({});
  const [done, setDone] = useState<{ tenant: Tenant; email: string; password: string | null } | null>(null);

  const existing = (tenants.data ?? []).map((x) => x.key);
  const keyProblem = v.key ? tenantKeyProblem(v.key, existing) : null;
  const keyMsg = (p: ReturnType<typeof tenantKeyProblem>) => (p ? t(`common:errors.${p}`, { key: v.key, defaultValue: t('newCompany.keyRequired') }) : undefined);
  const suffix = useHostSuffix();
  const hosts = tenantHosts(v.key || t('newCompany.keyPlaceholder'), suffix);

  const startOver = () => {
    setDone(null);
    setV({ name: '', key: '', email: '', displayName: '', password: '' });
    setGenerated(false);
    setKeyTouched(false);
  };
  if (done) return <Created {...done} onAnother={startOver} />;

  return (
    <>
      <title>{`${t('newCompany.title')} · ${t('layout.product')}`}</title>
      <PageHeader crumbs={[{ label: t('companies.title'), to: '/' }, { label: t('newCompany.title') }]} title={t('newCompany.title')} subtitle={t('newCompany.subtitle')} />
      <form
        noValidate
        className="flex max-w-3xl flex-col gap-[18px]"
        onSubmit={(e) => {
          e.preventDefault();
          const next: Errs = {
            name: v.name.trim() ? undefined : t('newCompany.nameRequired'),
            key: v.key ? keyMsg(keyProblem) : t('newCompany.keyRequired'),
            email: EMAIL.test(v.email.trim()) ? undefined : t('newCompany.emailInvalid'),
            displayName: v.displayName.trim() ? undefined : t('newCompany.adminNameRequired'),
            password: !v.password || passwordStrength(v.password) === 'weak' ? t('password.tooWeak') : undefined,
          };
          setErrs(next);
          if (Object.values(next).some(Boolean)) {
            const first = (['name', 'key', 'email', 'displayName', 'password'] as const).find((k) => next[k]);
            document.querySelector<HTMLElement>(`[data-field="${first}"] input`)?.focus();
            return;
          }
          create.mutate(
            { key: v.key, name: v.name.trim(), hosts: null, admin: { email: v.email.trim(), displayName: v.displayName.trim(), password: v.password } },
            {
              onSuccess: (tenant) => setDone({ tenant, email: v.email.trim(), password: generated ? v.password : null }),
              onError: (x) => {
                const text = errText(x);
                const field = FIELD_BY_CODE[errorCode(x)];
                setErrs({ [field ?? 'form']: text });
                if (field) document.querySelector<HTMLElement>(`[data-field="${field}"] input`)?.focus();
              },
            },
          );
        }}
      >
        <Card className="flex flex-col gap-3">
          <CardTitle>{t('newCompany.company')}</CardTitle>
          <div data-field="name">
            <Field label={t('newCompany.name')} error={errs.name}>
              {(p) => (
                <Input
                  {...p}
                  autoComplete="organization"
                  value={v.name}
                  onChange={(e) => {
                    const name = e.target.value;
                    setV({ ...v, name, key: keyTouched ? v.key : keyFromName(name) });
                    setErrs({ ...errs, name: undefined, key: keyTouched ? errs.key : undefined });
                  }}
                />
              )}
            </Field>
          </div>
          <div data-field="key">
            <Field label={t('newCompany.key')} error={errs.key ?? (keyTouched ? keyMsg(keyProblem) : undefined)} hint={t('newCompany.keyHint')}>
              {(p) => (
                <Input
                  {...p}
                  className="id-mono"
                  autoCapitalize="none"
                  spellCheck={false}
                  maxLength={30}
                  value={v.key}
                  onChange={(e) => {
                    setKeyTouched(true);
                    setV({ ...v, key: e.target.value.toLowerCase() });
                    setErrs({ ...errs, key: undefined });
                  }}
                />
              )}
            </Field>
          </div>
          <div className="rounded-lg bg-surface-2 px-3 py-2.5 text-[13px]" aria-live="polite">
            <div className="mb-1 font-medium">{t('newCompany.addresses')}</div>
            <dl className="m-0 grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5">
              <dt className="text-muted">{t('newCompany.office')}</dt>
              <dd className="id-mono m-0 break-all">{hosts.office}</dd>
              <dt className="text-muted">{t('newCompany.driver')}</dt>
              <dd className="id-mono m-0 break-all">{hosts.driver}</dd>
            </dl>
            {!v.key || keyProblem ? <p className="mt-1 mb-0 text-[12.5px] text-muted">{t('newCompany.addressesPending')}</p> : null}
          </div>
        </Card>

        <Card className="flex flex-col gap-3">
          <CardTitle>{t('newCompany.admin')}</CardTitle>
          <p className="m-0 text-[13px] text-muted">{t('newCompany.adminHint')}</p>
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
            <div data-field="email">
              <Field label={t('newCompany.email')} error={errs.email}>
                {(p) => <Input {...p} type="email" autoComplete="off" value={v.email} onChange={(e) => (setV({ ...v, email: e.target.value }), setErrs({ ...errs, email: undefined }))} />}
              </Field>
            </div>
            <div data-field="displayName">
              <Field label={t('newCompany.adminName')} error={errs.displayName}>
                {(p) => <Input {...p} autoComplete="off" value={v.displayName} onChange={(e) => (setV({ ...v, displayName: e.target.value }), setErrs({ ...errs, displayName: undefined }))} />}
              </Field>
            </div>
          </div>
          <div data-field="password">
            <PasswordField
              label={t('newCompany.password')}
              value={v.password}
              onChange={(x) => (setV({ ...v, password: x }), setErrs({ ...errs, password: undefined }))}
              error={errs.password}
              generated={generated}
              onGenerated={setGenerated}
            />
          </div>
        </Card>

        {errs.form && (
          <p role="alert" className="m-0 rounded-lg border border-danger-border bg-danger-soft px-3 py-2.5 text-danger-ink">
            {errs.form}
          </p>
        )}
        <div className="flex gap-2">
          <Button type="submit" aria-disabled={create.isPending || undefined}>
            {create.isPending ? t('newCompany.creating') : t('newCompany.submit')}
          </Button>
          <Button asChild variant="secondary">
            <Link to="/">{t('common:cancel')}</Link>
          </Button>
        </div>
      </form>
    </>
  );
}

function Created({ tenant, email, password, onAnother }: { tenant: Tenant; email: string; password: string | null; onAnother: () => void }) {
  const { t } = useTranslation();
  const office = tenant.hosts.find((h) => hostKind(tenant.key, h) === 'office') ?? '';
  const driver = tenant.hosts.find((h) => hostKind(tenant.key, h) === 'driver') ?? '';
  return (
    <>
      <title>{`${t('newCompany.createdTitle', { name: tenant.name })} · ${t('layout.product')}`}</title>
      <PageHeader crumbs={[{ label: t('companies.title'), to: '/' }, { label: tenant.name }]} title={t('newCompany.createdTitle', { name: tenant.name })} />
      <Card className="flex max-w-3xl flex-col gap-4" data-testid="company-created">
        <p role="status" className="m-0 flex items-center gap-2 font-medium text-success-ink">
          <Icon d={ICON.check} />
          {t('newCompany.createdBody', { name: tenant.name })}
        </p>
        <dl className="m-0 grid grid-cols-1 gap-3 sm:grid-cols-[180px_1fr]">
          {[
            { label: t('newCompany.office'), host: office },
            { label: t('newCompany.driver'), host: driver },
          ]
            .filter((x) => x.host)
            .map((x) => (
              <div key={x.label} className="contents">
                <dt className="text-muted">{x.label}</dt>
                <dd className="m-0 flex flex-wrap items-center gap-2">
                  <a href={hostUrl(x.host)} target="_blank" rel="noreferrer" className="id-mono break-all">
                    {hostUrl(x.host)}
                    <span className="sr-only"> {t('newWindow')}</span>
                  </a>
                  <CopyButton value={hostUrl(x.host)} what={x.label} />
                </dd>
              </div>
            ))}
          <dt className="text-muted">{t('newCompany.firstAdmin')}</dt>
          <dd className="m-0">{email}</dd>
          {password && (
            <>
              <dt className="text-muted">{t('newCompany.password')}</dt>
              <dd className="m-0 flex flex-col gap-1">
                <span className="flex flex-wrap items-center gap-2">
                  <code className="id-mono rounded bg-surface-2 px-2 py-1" data-testid="generated-password">
                    {password}
                  </code>
                  <CopyButton value={password} what={t('newCompany.password')} showLabel />
                </span>
                <span className="text-[12.5px] text-warn-ink">{t('newCompany.passwordOnce')}</span>
              </dd>
            </>
          )}
        </dl>
        <p className="m-0 rounded-lg bg-surface-2 px-3 py-2.5 text-[13px] text-muted">{t('newCompany.httpsNote')}</p>
        <div className="flex flex-wrap gap-2">
          <Button asChild>
            <Link to={`/companies/${encodeURIComponent(tenant.key)}`}>{t('newCompany.openCompany')}</Link>
          </Button>
          <Button type="button" variant="secondary" onClick={onAnother}>
            {t('newCompany.another')}
          </Button>
        </div>
      </Card>
    </>
  );
}

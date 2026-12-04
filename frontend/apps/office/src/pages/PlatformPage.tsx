import { errorProps, isApiError, useCreateTenant, usePlatformTenants } from '@tms/api-client';
import { Button, Card, CardTitle, ErrorState, Field, Input, LanguageSwitcher, SkipLink, ThemeToggle, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '../components/PageHeader';

const KEY = 'tms-platform-key';
const readKey = () => {
  try {
    return sessionStorage.getItem(KEY) ?? '';
  } catch {
    return '';
  }
};

/** Platform administration (outside any company): list companies, create a company with its first admin. */
export function PlatformPage() {
  const { t } = useTranslation();
  const toast = useToast();
  const [key, setKey] = useState(readKey);
  const [draftKey, setDraftKey] = useState('');
  const tenants = usePlatformTenants(key);
  const create = useCreateTenant(key);
  const [form, setForm] = useState({ key: '', name: '', hosts: '', email: '', displayName: '', password: '' });
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [k]: e.target.value });
  const badKey = tenants.isError && isApiError(tenants.error) && tenants.error.status === 401;

  return (
    <>
      <title>{`${t('platform.title')} · TMS`}</title>
      <PageHeader title={t('platform.title')} subtitle={t('platform.subtitle')} />
      {!key || badKey ? (
        <Card className="flex max-w-md flex-col gap-3">
          <CardTitle>{t('platform.signIn')}</CardTitle>
          <form
            className="flex flex-col gap-3"
            onSubmit={(e) => {
              e.preventDefault();
              try {
                sessionStorage.setItem(KEY, draftKey);
              } catch {
                /* ignore */
              }
              setKey(draftKey);
            }}
          >
            <Field label={t('platform.key')} error={badKey ? t('common:errors.platform_key_invalid') : undefined} hint={t('platform.keyHint')}>
              {(p) => <Input {...p} type="password" autoComplete="off" value={draftKey} onChange={(e) => setDraftKey(e.target.value)} />}
            </Field>
            <Button type="submit" aria-disabled={!draftKey}>
              {t('platform.continue')}
            </Button>
          </form>
        </Card>
      ) : (
        <>
          <Card className="flex max-w-3xl flex-col gap-3">
            <CardTitle>{t('platform.companies')}</CardTitle>
            {tenants.isError ? (
              <ErrorState {...errorProps(tenants.error)} />
            ) : (
              <ul className="m-0 flex list-none flex-col gap-2 p-0" data-testid="tenants">
                {(tenants.data ?? []).map((tn) => (
                  <li key={tn.id} className="rounded-lg border border-border px-3 py-2 text-[13px]">
                    <span className="font-semibold">{tn.name}</span> · <code>{tn.key}</code>
                    <div className="text-xs text-muted">{t('platform.tenantMeta', { db: tn.databaseName, hosts: tn.hosts.join(', ') })}</div>
                  </li>
                ))}
              </ul>
            )}
          </Card>
          <Card className="flex max-w-3xl flex-col gap-3">
            <CardTitle>{t('platform.create')}</CardTitle>
            <form
              className="grid grid-cols-1 gap-3 md:grid-cols-2"
              onSubmit={(e) => {
                e.preventDefault();
                create.mutate(
                  {
                    key: form.key.trim(),
                    name: form.name.trim(),
                    hosts: form.hosts.split(/[\s,]+/).filter(Boolean),
                    admin: { email: form.email.trim(), displayName: form.displayName.trim(), password: form.password },
                  },
                  {
                    onSuccess: (tn) => {
                      toast(t('platform.created', { name: tn.name }));
                      setForm({ key: '', name: '', hosts: '', email: '', displayName: '', password: '' });
                    },
                  },
                );
              }}
            >
              <Field label={t('platform.fields.key')} hint={t('platform.fields.keyHint')}>{(p) => <Input {...p} value={form.key} onChange={set('key')} />}</Field>
              <Field label={t('platform.fields.name')}>{(p) => <Input {...p} value={form.name} onChange={set('name')} />}</Field>
              <Field label={t('platform.fields.hosts')} hint={t('platform.fields.hostsHint')} className="md:col-span-2">
                {(p) => <Input {...p} value={form.hosts} onChange={set('hosts')} />}
              </Field>
              <Field label={t('platform.fields.adminEmail')}>{(p) => <Input {...p} type="email" value={form.email} onChange={set('email')} />}</Field>
              <Field label={t('platform.fields.adminName')}>{(p) => <Input {...p} value={form.displayName} onChange={set('displayName')} />}</Field>
              <Field label={t('platform.fields.adminPassword')} hint={t('platform.fields.passwordHint')}>
                {(p) => <Input {...p} type="password" autoComplete="new-password" value={form.password} onChange={set('password')} />}
              </Field>
              {create.isError && <ErrorState className="md:col-span-2" {...errorProps(create.error)} />}
              <div className="md:col-span-2 flex gap-2">
                <Button type="submit" aria-disabled={create.isPending}>
                  {create.isPending ? t('platform.creating') : t('platform.createButton')}
                </Button>
                <Button
                  variant="secondary"
                  onClick={() => {
                    try {
                      sessionStorage.removeItem(KEY);
                    } catch {
                      /* ignore */
                    }
                    setKey('');
                  }}
                >
                  {t('platform.signOut')}
                </Button>
              </div>
            </form>
          </Card>
        </>
      )}
    </>
  );
}

/** Minimal frame for the platform page (no company sidebar, no company sign-in). */
export function PlatformShell() {
  return (
    <>
      <SkipLink />
      <div className="min-h-screen bg-bg text-sm text-ink">
        <header className="flex flex-wrap items-center justify-between gap-3 bg-chrome px-6 py-3 text-chrome-strong">
          <span className="font-display font-semibold">TMS · Platform</span>
          <div className="flex gap-2">
            <LanguageSwitcher tone="chrome" compact />
            <ThemeToggle tone="chrome" compact />
          </div>
        </header>
        <main id="main" className="mx-auto flex max-w-4xl flex-col gap-[18px] px-4 pt-5 pb-10 md:px-8">
          <PlatformPage />
        </main>
      </div>
    </>
  );
}

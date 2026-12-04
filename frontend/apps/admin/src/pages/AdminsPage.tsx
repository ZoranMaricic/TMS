import { errorProps, useCreatePlatformAdmin, usePlatformAdmins, usePlatformMe } from '@tms/api-client';
import { Button, Dialog, ErrorState, Field, Input, PageSkeleton, Pill, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ChangePasswordDialog } from '../components/ChangePasswordDialog';
import { CopyButton } from '../components/CopyButton';
import { Icon } from '../components/Icon';
import { PageHeader } from '../components/PageHeader';
import { PasswordField } from '../components/PasswordField';
import { ICON } from '../lib/icons';
import { card, errorCode, passwordStrength, table, td, th, useDate, useErrorText } from '../lib/ui';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export function AdminsPage() {
  const { t } = useTranslation();
  const date = useDate();
  const admins = usePlatformAdmins();
  const me = usePlatformMe();
  const [adding, setAdding] = useState(false);
  const [pwd, setPwd] = useState(false);
  return (
    <>
      <title>{`${t('admins.title')} · ${t('layout.product')}`}</title>
      <PageHeader
        title={t('admins.title')}
        subtitle={t('admins.subtitle')}
        actions={
          <>
            <Button type="button" variant="secondary" onClick={() => setPwd(true)}>
              <Icon d={ICON.key} className="text-muted" />
              {t('password.change')}
            </Button>
            <Button type="button" onClick={() => setAdding(true)}>
              <Icon d={ICON.plus} />
              {t('admins.add')}
            </Button>
          </>
        }
      />
      {admins.isPending ? (
        <PageSkeleton rows={3} />
      ) : admins.isError ? (
        <ErrorState {...errorProps(admins.error)} onRetry={() => void admins.refetch()} />
      ) : (
        <div className={`${card} max-w-4xl overflow-x-auto`}>
          <table className={table}>
            <caption className="sr-only">{t('admins.title')}</caption>
            <thead>
              <tr>
                <th scope="col" className={th}>{t('admins.cols.name')}</th>
                <th scope="col" className={th}>{t('admins.cols.email')}</th>
                <th scope="col" className={th}>{t('admins.cols.created')}</th>
                <th scope="col" className={th}>{t('admins.cols.lastSignIn')}</th>
              </tr>
            </thead>
            <tbody>
              {admins.data.map((a) => (
                <tr key={a.id} data-testid="admin-row">
                  <th scope="row" className={`${td} font-semibold`}>
                    <span className="flex flex-wrap items-center gap-2">
                      {a.displayName}
                      {a.id === me.data?.id && <Pill tone="info">{t('admins.you')}</Pill>}
                    </span>
                  </th>
                  <td className={td}>{a.email}</td>
                  <td className={`${td} whitespace-nowrap`}>{date(a.createdAt)}</td>
                  <td className={`${td} whitespace-nowrap`}>
                    {a.lastLoginAt ? date(a.lastLoginAt) : <span className="text-muted">{t('admins.never')}</span>}
                    {a.lockedUntil && new Date(a.lockedUntil) > new Date() && (
                      <Pill tone="warn" className="ml-2">
                        {t('admins.locked')}
                      </Pill>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {adding && <AddAdminDialog onClose={() => setAdding(false)} />}
      {pwd && <ChangePasswordDialog onClose={() => setPwd(false)} />}
    </>
  );
}

function AddAdminDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const errText = useErrorText();
  const create = useCreatePlatformAdmin();
  const [v, setV] = useState({ email: '', displayName: '', password: '' });
  const [generated, setGenerated] = useState(false);
  const [errs, setErrs] = useState<{ email?: string; displayName?: string; password?: string }>({});
  const [created, setCreated] = useState<{ email: string; password: string | null } | null>(null);
  if (created)
    return (
      <Dialog open onOpenChange={(o) => !o && onClose()} title={t('admins.addedTitle')} description={t('admins.addedBody', { email: created.email })}>
        {created.password && (
          <div className="mt-3 flex flex-col gap-1">
            <span className="flex flex-wrap items-center gap-2">
              <code className="id-mono rounded bg-surface-2 px-2 py-1">{created.password}</code>
              <CopyButton value={created.password} what={t('newCompany.password')} showLabel />
            </span>
            <span className="text-[12.5px] text-warn-ink">{t('newCompany.passwordOnce')}</span>
          </div>
        )}
        <div className="mt-4 flex justify-end">
          <Button type="button" size="sm" onClick={onClose}>
            {t('admins.done')}
          </Button>
        </div>
      </Dialog>
    );
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('admins.addTitle')} description={t('admins.addHint')}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          const next = {
            email: EMAIL.test(v.email.trim()) ? undefined : t('newCompany.emailInvalid'),
            displayName: v.displayName.trim() ? undefined : t('newCompany.adminNameRequired'),
            password: !v.password || passwordStrength(v.password) === 'weak' ? t('password.tooWeak') : undefined,
          };
          setErrs(next);
          if (next.email || next.displayName || next.password) return;
          create.mutate(
            { email: v.email.trim(), displayName: v.displayName.trim(), password: v.password },
            {
              onSuccess: () => {
                toast(t('admins.added', { email: v.email.trim() }), 'success');
                setCreated({ email: v.email.trim(), password: generated ? v.password : null });
              },
              onError: (x) => {
                const code = errorCode(x);
                setErrs(code === 'weak_password' ? { password: errText(x) } : code === 'name_required' ? { displayName: errText(x) } : { email: errText(x) });
              },
            },
          );
        }}
      >
        <Field label={t('newCompany.email')} error={errs.email}>
          {(p) => <Input {...p} type="email" autoComplete="off" value={v.email} onChange={(e) => setV({ ...v, email: e.target.value })} />}
        </Field>
        <Field label={t('newCompany.adminName')} error={errs.displayName}>
          {(p) => <Input {...p} autoComplete="off" value={v.displayName} onChange={(e) => setV({ ...v, displayName: e.target.value })} />}
        </Field>
        <PasswordField label={t('newCompany.password')} value={v.password} onChange={(x) => setV({ ...v, password: x })} error={errs.password} generated={generated} onGenerated={setGenerated} />
        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" size="sm" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={create.isPending || undefined}>
            {t('admins.addSubmit')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

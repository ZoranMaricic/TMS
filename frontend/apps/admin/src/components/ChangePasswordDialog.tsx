import { useChangePlatformPassword } from '@tms/api-client';
import { Button, Dialog, Field, Input, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { errorCode, passwordStrength, useErrorText } from '../lib/ui';
import { PasswordField } from './PasswordField';

/** Change the signed-in platform admin's own password (current + new + repeat). */
export function ChangePasswordDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const errText = useErrorText();
  const change = useChangePlatformPassword();
  const [v, setV] = useState({ current: '', next: '', repeat: '' });
  const [generated, setGenerated] = useState(false);
  const [errs, setErrs] = useState<{ current?: string; next?: string; repeat?: string }>({});
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('password.changeTitle')} description={t('password.changeHint')}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          const next = {
            current: v.current ? undefined : t('password.currentRequired'),
            next: passwordStrength(v.next) === 'weak' || !v.next ? t('password.tooWeak') : undefined,
            repeat: !generated && v.repeat !== v.next ? t('password.mismatch') : undefined,
          };
          setErrs(next);
          if (next.current || next.next || next.repeat) return;
          change.mutate(
            { currentPassword: v.current, newPassword: v.next },
            {
              onSuccess: () => {
                toast(t('password.changed'), 'success');
                onClose();
              },
              onError: (x) => {
                const text = errText(x);
                setErrs(errorCode(x) === 'current_password_invalid' ? { current: text } : { next: text });
              },
            },
          );
        }}
      >
        <Field label={t('password.current')} error={errs.current}>
          {(p) => <Input {...p} type="password" autoComplete="current-password" value={v.current} onChange={(e) => setV({ ...v, current: e.target.value })} />}
        </Field>
        <PasswordField label={t('password.new')} value={v.next} onChange={(x) => setV({ ...v, next: x, repeat: generated ? x : v.repeat })} error={errs.next} generated={generated} onGenerated={setGenerated} />
        {!generated && (
          <Field label={t('password.repeat')} error={errs.repeat}>
            {(p) => <Input {...p} type="password" autoComplete="new-password" value={v.repeat} onChange={(e) => setV({ ...v, repeat: e.target.value })} />}
          </Field>
        )}
        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" size="sm" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={change.isPending || undefined}>
            {t('password.save')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Button } from './Button';
import { Field, Input } from './Field';

/** Sign-in form used in real-API mode when the session is missing (401). */
export function LoginForm({ onSubmit, title }: { onSubmit: (email: string, password: string) => Promise<void>; title?: string }) {
  const { t, i18n } = useTranslation('common');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await onSubmit(email, password);
    } catch (e) {
      // ApiError-like: { problem: { code, params } } (423 account_locked, 429 too_many_requests, 401 …)
      const problem = (e as { problem?: { code?: string; params?: Record<string, string> } }).problem;
      const params = { ...problem?.params };
      if (params.lockedUntil) params.lockedUntil = new Date(params.lockedUntil).toLocaleTimeString(i18n.language, { hour: '2-digit', minute: '2-digit' });
      setError(problem?.code ? t(`errors.${problem.code}`, { ...params, defaultValue: t('auth.failed') }) : t('auth.failed'));
    } finally {
      setBusy(false);
    }
  };
  return (
    <form onSubmit={(e) => void submit(e)} className="mx-auto mt-16 flex w-full max-w-sm flex-col gap-4 rounded-xl border border-border bg-surface p-6" noValidate>
      <h1 className="m-0 font-display text-2xl font-semibold">{title ?? t('auth.title')}</h1>
      <Field label={t('auth.email')}>{(p) => <Input {...p} type="email" autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} required />}</Field>
      <Field label={t('auth.password')} error={error ?? undefined}>
        {(p) => <Input {...p} type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />}
      </Field>
      <Button type="submit" size="xl" aria-disabled={busy}>
        {busy ? t('auth.signingIn') : t('auth.submit')}
      </Button>
    </form>
  );
}

import { usePlatformMe, useResetDemo } from '@tms/api-client';
import { Button, Card, CardTitle, Field, Input, toLocale, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '../components/PageHeader';
import { useErrorText } from '../lib/ui';

/** The word to type before the demo company is reset (same in both languages: it is the company key). */
const CONFIRM_WORD = 'demo';

export function DemoPage() {
  const { t, i18n } = useTranslation();
  const toast = useToast();
  const errText = useErrorText();
  const reset = useResetDemo();
  const enabled = usePlatformMe().data?.demoResetEnabled ?? false;
  const [word, setWord] = useState('');
  const [err, setErr] = useState<string | undefined>();
  return (
    <>
      <title>{`${t('demo.title')} · ${t('layout.product')}`}</title>
      <PageHeader title={t('demo.title')} subtitle={t('demo.subtitle')} />
      <Card className="flex max-w-2xl flex-col gap-3">
        <CardTitle>{t('demo.resetTitle')}</CardTitle>
        <ul className="m-0 flex list-disc flex-col gap-1 pl-5 text-[13.5px]">
          <li>{t('demo.point1')}</li>
          <li>{t('demo.point2')}</li>
          <li>{t('demo.point3')}</li>
        </ul>
        {!enabled && (
          <p role="status" className="m-0 rounded-lg bg-surface-2 px-3 py-2.5 text-[13.5px] text-muted">
            {t('demo.disabled')}
          </p>
        )}
        <form
          hidden={!enabled}
          noValidate
          className="flex flex-col gap-3"
          onSubmit={(e) => {
            e.preventDefault();
            if (word.trim().toLowerCase() !== CONFIRM_WORD) return setErr(t('demo.confirmMismatch', { word: CONFIRM_WORD }));
            reset.mutate(undefined, {
              onSuccess: (r) => {
                setWord('');
                setErr(undefined);
                toast(t('demo.done', { seconds: new Intl.NumberFormat(toLocale(i18n.language), { maximumFractionDigits: 1 }).format(r.durationMs / 1000) }), 'success');
              },
              onError: (x) => setErr(errText(x)),
            });
          }}
        >
          <Field label={t('demo.confirmLabel', { word: CONFIRM_WORD })} error={err}>
            {(p) => <Input {...p} className="id-mono max-w-xs" autoComplete="off" autoCapitalize="none" spellCheck={false} value={word} onChange={(e) => (setWord(e.target.value), setErr(undefined))} />}
          </Field>
          <Button type="submit" variant="warn" size="md" className="self-start" aria-disabled={reset.isPending || undefined}>
            {reset.isPending ? t('demo.resetting') : t('demo.reset')}
          </Button>
        </form>
      </Card>
    </>
  );
}

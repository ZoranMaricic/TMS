import { errorProps, newIdempotencyKey, useCancelOrder, useOrderProcess } from '@tms/api-client';
import { Button, Card, CardTitle, cn, Dialog, ErrorState, Field, Skeleton, Textarea, useToast } from '@tms/ui';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useFormat } from '../lib/useFormat';
import { useMessage } from '../lib/useMessage';

const stepTone = { done: 'bg-status-done', compensated: 'bg-status-neutral', failed: 'bg-status-problem' } as const;
const stepSymbol = { done: '✓', compensated: '↺', failed: '!' } as const;

/** Order-to-cash process (saga): current state, steps (incl. compensations) and "Cancel order". */
export function OrderProcessPanel({ order, canCancel }: { order: string; canCancel: boolean }) {
  const { t } = useTranslation();
  const f = useFormat();
  const msg = useMessage();
  const toast = useToast();
  const process = useOrderProcess(order);
  const cancel = useCancelOrder(order);
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState('');
  const key = useRef(newIdempotencyKey());
  const state = process.data?.state;
  const finished = state === 'cancelled' || state === 'paid';

  return (
    <Card aria-labelledby="process-title" className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <CardTitle id="process-title">{t('process.title')}</CardTitle>
        {state && (
          <span className={cn('text-[13px] font-semibold', state === 'cancelled' || state === 'cancellationFailed' ? 'text-warn-ink' : 'text-primary-ink')} data-testid="process-state">
            {t(`process.state.${state}`)}
          </span>
        )}
      </div>
      {process.isPending ? (
        <Skeleton className="h-16" />
      ) : process.isError ? (
        <ErrorState {...errorProps(process.error)} onRetry={() => void process.refetch()} />
      ) : (
        <ol className="m-0 flex list-none flex-col gap-2 p-0">
          {process.data.steps.map((s, i) => (
            <li key={`${s.code}-${i}`} className="flex gap-2.5 text-[13px]">
              <span aria-hidden="true" className={cn('mt-0.5 flex h-4 w-4 shrink-0 items-center justify-center rounded-full text-[10px] font-bold text-primary-fg', stepTone[s.status])}>
                {stepSymbol[s.status]}
              </span>
              <div>
                <div className="font-medium">
                  {msg({ code: s.code, params: s.params }, 'process.step')}
                  <span className="sr-only"> · {t(`process.stepStatus.${s.status}`)}</span>
                </div>
                <div className="text-xs text-muted">
                  {f.dateTime(s.at)}
                  {s.status !== 'done' ? ` · ${t(`process.stepStatus.${s.status}`)}` : ''}
                </div>
              </div>
            </li>
          ))}
        </ol>
      )}
      {process.data?.cancellationReason && <p className="m-0 text-xs text-muted">{t('history.reason', { reason: process.data.cancellationReason })}</p>}
      {canCancel && !finished && (
        <div>
          <Button variant="warn" size="md" onClick={() => setOpen(true)}>
            {t('process.cancel')}
          </Button>
        </div>
      )}
      <Dialog open={open} onOpenChange={setOpen} title={t('process.cancelTitle', { order })} description={t('process.cancelBody')}>
        <form
          className="mt-3 flex flex-col gap-3"
          onSubmit={(e) => {
            e.preventDefault();
            cancel.mutate(
              { reason: reason.trim(), idempotencyKey: key.current },
              {
                onSuccess: (p) => {
                  setOpen(false);
                  key.current = newIdempotencyKey();
                  toast(p.state === 'cancelled' ? t('process.cancelled', { order }) : t('process.cancelFailed'), p.state === 'cancelled' ? 'success' : 'error');
                },
              },
            );
          }}
        >
          <Field label={t('process.reason')}>{(p) => <Textarea {...p} rows={3} value={reason} onChange={(e) => setReason(e.target.value)} />}</Field>
          {cancel.isError && <ErrorState {...errorProps(cancel.error)} />}
          <div className="flex gap-2">
            <Button type="submit" variant="warn" aria-disabled={cancel.isPending}>
              {cancel.isPending ? t('process.cancelling') : t('process.confirmCancel')}
            </Button>
            <Button variant="secondary" onClick={() => setOpen(false)}>
              {t('common:cancel')}
            </Button>
          </div>
        </form>
      </Dialog>
    </Card>
  );
}

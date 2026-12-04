import { isApiError, useDriverMe, useDriverStop, useReportStopEvent, type DriverStop, type StopEventType } from '@tms/api-client';
import { Button, ErrorState, useOnlineStatus, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { QueryState } from '../components/QueryState';
import { BottomBar, ScreenHeader, StopProgress } from '../components/ScreenHeader';
import { dayKind, useFormat } from '../lib/useFormat';
import { useIdempotencyKey } from '../lib/useIdempotencyKey';

/** Event label key, specialised for loading vs unloading stops. */
function eventKey(type: StopEventType, stop: Pick<DriverStop, 'kind'>): string {
  if (type === 'loadingCompleted' || type === 'unloadingCompleted') return stop.kind === 'loading' ? 'loadingCompleted' : 'unloadingCompleted';
  return type;
}

function nextAfter(stop: DriverStop): StopEventType | null {
  const done = stop.kind === 'loading' ? 'loadingCompleted' : 'unloadingCompleted';
  const order: StopEventType[] = ['arrived', done, 'departed'];
  return stop.nextEvent ? (order[order.indexOf(stop.nextEvent) + 1] ?? null) : null;
}

function StopView({ stop }: { stop: DriverStop }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const online = useOnlineStatus();
  const me = useDriverMe();
  const report = useReportStopEvent(stop.id);
  const key = useIdempotencyKey();
  const [lastSent, setLastSent] = useState<string | null>(null);
  const next = stop.nextEvent;
  const day = dayKind(stop.window.from);
  const failed = report.isError && isApiError(report.error) && report.error.isNetwork;
  const doc = stop.documents.find((d) => d.status === 'received');

  const send = () => {
    if (!next || !online || report.isPending) return;
    // Retries reuse the key; the server answers with the original result (no duplicate event).
    report.mutate(
      { type: next, occurredAt: new Date().toISOString(), idempotencyKey: key.get() },
      {
        onSuccess: () => {
          key.reset();
          setLastSent(t(`events.${eventKey(next, stop)}.done`));
          toast(t('send.received'));
        },
      },
    );
  };

  const followUp = nextAfter(stop);
  return (
    <>
      <StopProgress index={stop.seq} count={stop.count} className="px-4 pt-2.5" />
      <main id="main" className="flex flex-1 flex-col gap-3 px-4 py-3.5">
        <section aria-labelledby="stop-title" className="flex flex-col gap-2 rounded-[14px] border border-border bg-surface p-4">
          <span className="text-xs font-bold tracking-[.05em] text-warn-ink uppercase">
            {t(`kind.${stop.kind}`)}
            {stop.secondaryKind ? ` · ${t(`kind.${stop.secondaryKind}`)}` : ''}
          </span>
          <h2 id="stop-title" className="m-0 font-display text-2xl leading-tight font-semibold">
            {stop.address}
          </h2>
          <span className="text-[15px]">
            {day === 'other' ? f.date(stop.window.from) : t(`day.${day}`)} {f.timeRange(stop.window.from, stop.window.to)}
          </span>
          <span className="text-[13px] text-muted">{t('stop.contact', { name: stop.contact.name, ramp: stop.contact.ramp })}</span>
          <div className="mt-1.5 grid grid-cols-2 gap-2">
            <Button asChild variant="soft" size="touch">
              <a href={stop.navigationUrl} target="_blank" rel="noreferrer">
                {t('stop.navigate')}
              </a>
            </Button>
            <Button asChild variant="soft" size="touch">
              <a href={me.data ? `tel:${me.data.dispatcherPhone.replace(/\s/g, '')}` : `tel:${stop.contact.phone.replace(/\s/g, '')}`}>{t('stop.callDispatcher')}</a>
            </Button>
          </div>
        </section>
        <section aria-labelledby="cargo-title" className="flex flex-col gap-1.5 rounded-[14px] border border-border bg-surface px-4 py-3.5">
          <h2 id="cargo-title" className="m-0 text-xs font-bold tracking-[.05em] text-muted uppercase">
            {t('stop.cargo')}
          </h2>
          <span className="text-[17px] font-semibold">
            {t('pallets', { count: stop.cargo.pallets })} · {stop.cargo.weightKg ? `${f.number(stop.cargo.weightKg)} kg` : t('stop.weightUnknown')}
          </span>
          <span className="text-[13px] text-muted">
            {t('stop.order', { order: stop.cargo.orderNumber })}
            {stop.cargo.handoverTrip ? ` · ${t('stop.handover', { trip: stop.cargo.handoverTrip })}` : ''}
          </span>
        </section>
        <section aria-labelledby="instr-title" className="flex flex-col gap-1.5 rounded-[14px] border border-border bg-surface px-4 py-3.5">
          <h2 id="instr-title" className="m-0 text-xs font-bold tracking-[.05em] text-muted uppercase">
            {t('stop.instructions')}
          </h2>
          <p className="m-0 text-sm leading-[1.45]">{stop.instructions}</p>
        </section>
        <nav aria-label={t('stop.reportLabel')} className="grid grid-cols-3 gap-2">
          {(
            [
              { to: 'document', type: 'POD', label: t('stop.document'), hint: doc ? t('stop.docSent', { type: t(`docTypes.${doc.type}`) }) : t('stop.documentHint') },
              { to: 'problem', type: 'damage', label: t('stop.problem'), hint: t('stop.problemHint') },
              { to: 'receipt', type: 'receipt', label: t('stop.receipt'), hint: t('stop.receiptHint') },
            ] as const
          ).map((b) => (
            <Link
              key={b.to}
              to={`/stops/${stop.id}/document?type=${b.type}`}
              className="flex h-16 min-h-12 flex-col items-center justify-center gap-0.5 rounded-xl border border-primary-border bg-surface text-[13px] font-semibold text-ink hover:text-ink"
            >
              {b.label}
              <span className={`text-[11px] font-medium ${b.to === 'document' && doc ? 'text-primary-ink' : 'text-muted'}`}>{b.hint}</span>
            </Link>
          ))}
        </nav>
        {report.isError && !failed && <ErrorState requestId={isApiError(report.error) ? report.error.requestId : null} />}
      </main>
      <BottomBar>
        {failed && (
          <p role="alert" className="m-0 text-center text-[13px] font-semibold text-warn-ink">
            {t('send.notSentInline')}
          </p>
        )}
        {next ? (
          <>
            <Button
              size="action"
              onClick={send}
              aria-disabled={!online || report.isPending}
              aria-describedby="next-hint"
              data-testid="stop-action"
              data-idempotency-key={key.peek() ?? undefined}
            >
              {report.isPending ? t('send.sending') : failed ? t('send.retryAction', { action: t(`events.${eventKey(next, stop)}.action`) }) : t(`events.${eventKey(next, stop)}.action`)}
            </Button>
            <span id="next-hint" className="text-center text-xs text-muted" aria-live="polite">
              {!online
                ? t('offline.actionsDisabled')
                : lastSent
                  ? `✓ ${lastSent} · ${followUp ? t('stop.nextStep', { step: t(`events.${eventKey(followUp, stop)}.step`) }) : ''}`
                  : followUp
                    ? t('stop.nextStep', { step: t(`events.${eventKey(followUp, stop)}.step`) })
                    : t('stop.lastStep')}
            </span>
          </>
        ) : (
          <Button asChild size="action" variant="secondary">
            <Link to={`/trips/${stop.tripId}`}>✓ {t('stop.completed')}</Link>
          </Button>
        )}
      </BottomBar>
    </>
  );
}

export function StopPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const query = useDriverStop(id);
  const s = query.data;
  return (
    <>
      <title>{`${t('trip.title', { trip: s?.tripNumber ?? '' })} · TMS`}</title>
      <ScreenHeader
        back={s ? `/trips/${s.tripId}` : '/'}
        backLabel={t('stop.backToTrip')}
        title={s ? t('trip.title', { trip: s.tripNumber }) : '…'}
        subtitle={s ? t('stopOf', { index: s.seq, count: s.count }) : undefined}
      />
      <QueryState query={query}>{(stop) => <StopView stop={stop} />}</QueryState>
    </>
  );
}

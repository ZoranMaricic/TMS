import { isApiError, useAcknowledgeTrip, useDriverTrip, type DriverTrip } from '@tms/api-client';
import { Button, cn, ErrorState, useOnlineStatus, useToast } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { QueryState } from '../components/QueryState';
import { BottomBar, ScreenHeader } from '../components/ScreenHeader';
import { useFormat } from '../lib/useFormat';
import { useIdempotencyKey } from '../lib/useIdempotencyKey';

function TripView({ trip }: { trip: DriverTrip }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const online = useOnlineStatus();
  const ack = useAcknowledgeTrip(trip.id);
  const key = useIdempotencyKey();
  const needsAck = trip.acknowledgedVersion < trip.currentVersion;
  const current = trip.stops.find((s) => s.status === 'current');

  const acknowledge = () => {
    if (!online) return;
    ack.mutate(
      { version: trip.currentVersion, idempotencyKey: key.get() },
      {
        onSuccess: () => {
          key.reset();
          toast(t('trip.acknowledged', { version: trip.currentVersion }));
        },
      },
    );
  };

  return (
    <>
      <main id="main" className="flex flex-1 flex-col gap-3 px-4 py-3.5">
        {needsAck && trip.planChange && (
          <div role="alert" className="flex flex-col gap-1 rounded-[10px] border border-warn-border bg-warn-soft px-3.5 py-3 text-warn-ink-strong">
            <strong>{t('trips.planChanged', { trip: trip.number })}</strong>
            <span className="text-[13px]">{t('trips.planChangedBody', { version: trip.planChange.version, reason: trip.planChange.note ?? t(`reasons.${trip.planChange.reason}`) })}</span>
          </div>
        )}
        <ol className="m-0 flex list-none flex-col p-0" aria-label={t('trip.stopsLabel')}>
          {trip.stops.map((s, i) => (
            <li key={s.id} className="relative flex gap-3 pb-4">
              {i < trip.stops.length - 1 && (
                <span aria-hidden="true" className={cn('absolute top-6 left-[11px] h-full w-0.5', s.status === 'done' ? 'bg-status-done' : 'bg-status-empty')} />
              )}
              <span
                aria-hidden="true"
                className={cn(
                  'z-10 mt-1 flex h-6 w-6 shrink-0 items-center justify-center rounded-full text-xs font-bold',
                  s.status === 'done' ? 'bg-status-done text-primary-fg' : s.status === 'current' ? 'bg-status-problem text-[#1c1917]' : 'border-2 border-status-empty-border bg-surface text-muted',
                )}
              >
                {s.status === 'done' ? '✓' : s.seq}
              </span>
              <Link
                to={`/stops/${s.id}`}
                className={cn(
                  'flex min-h-12 flex-1 flex-col rounded-xl border px-3.5 py-2.5 text-ink hover:text-ink',
                  s.status === 'current' ? 'border-2 border-primary bg-surface' : 'border-border bg-surface',
                )}
                aria-current={s.status === 'current' ? 'step' : undefined}
              >
                <span className="text-xs font-bold tracking-[.05em] text-muted uppercase">
                  {t(`kind.${s.kind}`)} · {t(`stopStatus.${s.status}`)}
                </span>
                <span className="font-semibold">{s.place}</span>
                <span className="text-[13px] text-muted">
                  {f.date(s.window.from)} {f.timeRange(s.window.from, s.window.to)}
                </span>
              </Link>
            </li>
          ))}
        </ol>
        {ack.isError && (
          <ErrorState
            title={isApiError(ack.error) && ack.error.isNetwork ? t('send.notSentTitle') : undefined}
            body={isApiError(ack.error) && ack.error.isNetwork ? t('send.notSentBody') : undefined}
            requestId={isApiError(ack.error) ? ack.error.requestId : null}
          />
        )}
      </main>
      <BottomBar>
        {needsAck ? (
          <>
            <Button
              size="action"
              onClick={acknowledge}
              aria-disabled={!online || ack.isPending}
              aria-describedby={!online ? 'ack-offline' : undefined}
              data-idempotency-key={key.peek() ?? undefined}
            >
              {ack.isPending ? t('send.sending') : ack.isError ? t('send.retry') : t('trip.acknowledge')}
            </Button>
            <span id="ack-offline" className="text-center text-xs text-muted">
              {!online ? t('offline.actionsDisabled') : t('trip.acknowledgeHint', { version: trip.currentVersion })}
            </span>
          </>
        ) : current ? (
          <Button asChild size="action">
            <Link to={`/stops/${current.id}`}>{t('trips.openNextStop')}</Link>
          </Button>
        ) : (
          <span className="text-center text-[13px] text-muted">{t('trip.allDone')}</span>
        )}
      </BottomBar>
    </>
  );
}

export function TripPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const query = useDriverTrip(id);
  return (
    <>
      <title>{`${t('trip.title', { trip: id })} · TMS`}</title>
      <ScreenHeader
        back="/"
        backLabel={t('backToTrips')}
        title={t('trip.title', { trip: query.data?.number ?? id })}
        subtitle={query.data ? `${query.data.vehicle} · ${t('trips.stops', { count: query.data.stopCount })}` : undefined}
      />
      <QueryState query={query}>{(trip) => <TripView trip={trip} />}</QueryState>
    </>
  );
}

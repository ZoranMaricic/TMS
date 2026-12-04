import { useDriverMe, useDriverTrips, type DriverTripCard } from '@tms/api-client';
import { Button } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { QueryState } from '../components/QueryState';
import { ScreenHeader, StopProgress } from '../components/ScreenHeader';
import { dayKind, useFormat } from '../lib/useFormat';

function TripRow({ trip }: { trip: DriverTripCard }) {
  const { t } = useTranslation();
  const f = useFormat();
  const day = dayKind(trip.startAt);
  return (
    <li>
      <Link
        to={`/trips/${trip.id}`}
        className="flex min-h-12 items-center justify-between rounded-xl border border-border bg-surface px-3.5 py-3 text-ink hover:text-ink"
      >
        <div>
          <div className="font-semibold">
            {trip.number} · {trip.status === 'completed' ? f.date(trip.startAt) : `${day === 'other' ? f.date(trip.startAt) : t(`day.${day}`)} ${f.time(trip.startAt)}`}
          </div>
          <div className="text-[13px] text-muted">
            {trip.status === 'completed'
              ? `${t('trips.completed')} · ${t('trips.documentsSent', { count: trip.documentsSent })}`
              : `${trip.route.join(' → ')} · ${t('trips.stops', { count: trip.stopCount })}`}
          </div>
        </div>
        <span aria-hidden="true" className="text-faint">
          ›
        </span>
      </Link>
    </li>
  );
}

export function TripsPage() {
  const { t } = useTranslation();
  const f = useFormat();
  const me = useDriverMe();
  const trips = useDriverTrips();
  return (
    <>
      <title>{`${t('trips.title')} · TMS`}</title>
      <ScreenHeader title={t('trips.title')} subtitle={me.data ? `${me.data.name} · ${me.data.company}` : ''} />
      <main id="main" className="flex flex-1 flex-col gap-3 px-4 py-3.5">
        <QueryState query={trips}>
          {(data) => (
            <>
              {data.current?.planChange && (
                <Link
                  to={`/trips/${data.current.id}`}
                  role="alert"
                  className="flex flex-col gap-1 rounded-[10px] border border-warn-border bg-warn-soft px-3.5 py-3 text-warn-ink-strong hover:text-warn-ink-strong"
                >
                  <strong>{t('trips.planChanged', { trip: data.current.number })}</strong>
                  <span className="text-[13px]">{t('trips.planChangedBody', { version: data.current.planChange.version, reason: data.current.planChange.note ?? t(`reasons.${data.current.planChange.reason}`) })}</span>
                </Link>
              )}
              {data.current ? (
                <section aria-labelledby="current-title" className="flex flex-col gap-2 rounded-[14px] border-2 border-primary bg-surface p-4">
                  <span className="text-xs font-bold tracking-[.05em] text-primary-ink">{t('trips.todayInProgress')}</span>
                  <h2 id="current-title" className="m-0 font-display text-[22px] font-semibold">
                    {data.current.number} · {data.current.vehicle}
                  </h2>
                  {data.current.nextStop && (
                    <span className="text-sm">
                      {t('trips.next')}{' '}
                      <strong>
                        {data.current.nextStop.place}, {t(`kind.${data.current.nextStop.kind}`).toLowerCase()}
                      </strong>{' '}
                      · {f.timeRange(data.current.nextStop.window.from, data.current.nextStop.window.to)}
                    </span>
                  )}
                  <StopProgress index={data.current.stopIndex} count={data.current.stopCount} />
                  <span className="text-xs text-muted">
                    {t('stopOf', { index: data.current.stopIndex, count: data.current.stopCount })} · {t('trips.onBoard', { count: data.current.palletsOnBoard })}
                  </span>
                  <Button asChild size="touch" className="mt-1 h-[52px] rounded-xl text-base font-bold">
                    <Link to={data.current.planChange || !data.current.nextStop ? `/trips/${data.current.id}` : `/stops/${data.current.nextStop.id}`}>
                      {data.current.planChange ? t('trips.reviewPlan') : t('trips.openNextStop')}
                    </Link>
                  </Button>
                </section>
              ) : (
                <div className="rounded-[14px] border border-dashed border-border-strong px-4 py-8 text-center">
                  <p className="m-0 font-semibold">{t('trips.noCurrent')}</p>
                  <p className="m-0 mt-1 text-[13px] text-muted">{t('trips.noCurrentBody')}</p>
                </div>
              )}
              <h2 className="mt-1.5 mb-0 text-sm text-muted">{t('trips.upcoming')}</h2>
              {data.upcoming.length ? (
                <ul className="m-0 flex list-none flex-col gap-2 p-0">
                  {data.upcoming.map((tr) => (
                    <TripRow key={tr.id} trip={tr} />
                  ))}
                </ul>
              ) : (
                <p className="m-0 text-[13px] text-muted">{t('trips.noUpcoming')}</p>
              )}
              <h2 className="mt-1.5 mb-0 text-sm text-muted">{t('trips.recent')}</h2>
              <ul className="m-0 flex list-none flex-col gap-2 p-0">
                {data.recent.map((tr) => (
                  <TripRow key={tr.id} trip={tr} />
                ))}
              </ul>
            </>
          )}
        </QueryState>
      </main>
      <div className="flex items-center justify-between gap-2 border-t border-border bg-surface px-4 pt-3 pb-5 text-[13px]">
        <a href={me.data ? `tel:${me.data.dispatcherPhone.replace(/\s/g, '')}` : undefined} className="flex min-h-12 items-center">
          {t('help')}
        </a>
        <div className="flex gap-2">
          <Button asChild variant="secondary" size="xl" className="min-h-12">
            <Link to="/settings">{t('settings')}</Link>
          </Button>
        </div>
      </div>
    </>
  );
}

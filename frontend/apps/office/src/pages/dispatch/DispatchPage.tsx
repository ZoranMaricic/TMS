import { errorProps,
  isApiError,
  isRealApi,
  newIdempotencyKey,
  useAssignLot,
  useConfirmTrip,
  useDispatchPlan,
  useReorderStops,
  useReplaceVehicle,
  useSplitLot,
  type DispatchPlan,
  type PlanProblem,
} from '@tms/api-client';
import { Button, ConflictBanner, EmptyState, ErrorState, Kbd, useHotkeys, useNow, useToast } from '@tms/ui';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { Breadcrumbs } from '../../components/PageHeader';
import { QueryState } from '../../components/QueryState';
import { useFormat } from '../../lib/useFormat';
import { reorderForLot } from '../../lib/dispatch';
import { LotCard } from './LotCard';
import { ResourcesPanel } from './ResourcesPanel';
import { ConfirmedTripCard, DraftTripCard, NewTripDropZone, type TripActions } from './TripCard';

/** The planner opens on tomorrow. Mocks use the fixed demo calendar (today = 1 Dec 2026). */
const DEFAULT_DATE = isRealApi ? new Date(Date.now() + 86_400_000).toLocaleDateString('en-CA', { timeZone: 'Europe/Belgrade' }) : '2026-12-02';

function shiftDate(date: string, days: number) {
  const d = new Date(`${date}T12:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

type ConfirmPhase = 'idle' | 'pending' | 'checking' | 'slow';

function Planner({ plan, date, dataUpdatedAt }: { plan: DispatchPlan; date: string; dataUpdatedAt: number }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const now = useNow(1000);
  const [params] = useSearchParams();
  const highlightTrip = params.get('trip');
  const highlightResource = params.get('resource');
  const assign = useAssignLot(date);
  const reorder = useReorderStops(date);
  const replaceVehicle = useReplaceVehicle(date);
  const confirm = useConfirmTrip(date);
  const split = useSplitLot(date);
  const drafts = plan.trips.filter((tr) => tr.status === 'draft');
  const confirmed = plan.trips.filter((tr) => tr.status !== 'draft');
  const [activeId, setActiveId] = useState<string | null>(null);
  const active = drafts.find((d) => d.id === activeId) ?? drafts.find((d) => d.number === highlightTrip) ?? drafts.find((d) => d.stops.length) ?? null;
  const [phase, setPhase] = useState<ConfirmPhase>('idle');
  const [serverConflicts, setServerConflicts] = useState<{ tripId: string; conflicts: PlanProblem[]; requestId: string | null } | null>(null);
  const keyRef = useRef<{ tripId: string; version: number; key: string } | null>(null);
  const timers = useRef<number[]>([]);
  const mutationError = assign.error ?? reorder.error ?? replaceVehicle.error ?? split.error;

  useEffect(() => () => timers.current.forEach(clearTimeout), []);

  const editing = assign.isPending || reorder.isPending || replaceVehicle.isPending || split.isPending;
  const clearConflicts = () => setServerConflicts(null);

  const actions: TripActions = {
    onDropLot: (tripId, lotId) => {
      clearConflicts();
      assign.mutate({ tripId, lotId }, { onSuccess: () => toast(t('dispatch.toast.assigned')) });
    },
    onMoveLot: (lotId, toTripNumber) => {
      const to = plan.trips.find((tr) => tr.number === toTripNumber);
      if (!to) return;
      clearConflicts();
      assign.mutate({ tripId: to.id, lotId }, { onSuccess: () => toast(t('dispatch.toast.moved', { trip: toTripNumber })) });
    },
    onReorderForLot: (trip, lotId) => {
      clearConflicts();
      reorder.mutate({ tripId: trip.id, stopIds: reorderForLot(trip, lotId) }, { onSuccess: () => toast(t('dispatch.toast.reordered')) });
    },
    onReplaceVehicle: (trip, vehicleId) => {
      clearConflicts();
      replaceVehicle.mutate({ tripId: trip.id, vehicleId }, { onSuccess: () => toast(t('dispatch.toast.vehicleReplaced')) });
    },
    onSelect: (trip) => setActiveId(trip.id),
  };

  const runConfirm = () => {
    if (!active || confirm.isPending || editing) return;
    // Same Idempotency-Key for retries of the same version ("Proveri rezultat").
    if (!keyRef.current || keyRef.current.tripId !== active.id || keyRef.current.version !== active.version) {
      keyRef.current = { tripId: active.id, version: active.version, key: newIdempotencyKey() };
    }
    setPhase('pending');
    setServerConflicts(null);
    timers.current.forEach(clearTimeout);
    timers.current = [window.setTimeout(() => setPhase((p) => (p === 'pending' ? 'checking' : p)), 300), window.setTimeout(() => setPhase((p) => (p === 'checking' ? 'slow' : p)), 10_000)];
    const tripNumber = active.number;
    confirm.mutate(
      { tripId: active.id, version: active.version, idempotencyKey: keyRef.current.key },
      {
        onSuccess: (res) => {
          keyRef.current = null;
          toast(t('dispatch.toast.confirmed', { trip: tripNumber, version: res.version }));
        },
        onError: (e) => {
          if (isApiError(e) && e.isConflict) {
            keyRef.current = null; // the draft must change before trying again
            setServerConflicts({ tripId: active.id, conflicts: e.problem.problems ?? [], requestId: e.requestId });
          }
        },
        onSettled: () => {
          timers.current.forEach(clearTimeout);
          setPhase('idle');
        },
      },
    );
  };

  useHotkeys({ p: runConfirm });

  const problemCount = active?.problems.length ?? 0;
  const confirmLabel =
    phase === 'checking' ? t('dispatch.confirm.checking') : phase === 'slow' ? t('dispatch.confirm.slow') : t('dispatch.confirm.button');

  return (
    <>
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <Breadcrumbs items={[{ label: t('nav.dispatch'), to: '/dispatch' }, { label: t('dispatch.crumb') }]} />
          <h1 className="mt-0.5 mb-0 font-display text-[28px] font-semibold">{t('dispatch.title', { date: f.longDate(`${date}T12:00:00Z`).replace(/ \d{4}\.?$/, '') })}</h1>
        </div>
        <DateNav date={date} updated={t('common:lastUpdated', { relative: f.relative(dataUpdatedAt, now) })} />
      </div>

      {active ? (
        <div
          role="region"
          aria-label={t('common:draft.title')}
          className="hatch-banner flex flex-wrap items-center justify-between gap-3 rounded-[10px] border border-dashed border-[color:var(--hatch-border)] px-4 py-3"
        >
          <div className="flex flex-col gap-0.5">
            <span className="font-semibold">
              {t('common:draft.title')} · {active.number}
            </span>
            <span className="text-[13px] text-muted">{t('dispatch.draftBody')}</span>
          </div>
          <div className="flex flex-wrap items-center gap-2.5">
            <span className={problemCount ? 'text-[13px] font-semibold text-warn-ink' : 'text-[13px] text-primary-ink'} aria-live="polite" id="confirm-problems">
              {problemCount ? `! ${t('dispatch.problemsToResolve', { count: problemCount })}` : `✓ ${t('dispatch.noProblems')}`}
            </span>
            {phase === 'slow' ? (
              <Button onClick={runConfirm} aria-describedby="confirm-problems">
                {t('dispatch.confirm.checkResult')}
              </Button>
            ) : (
              <Button onClick={runConfirm} aria-disabled={phase !== 'idle' || editing} aria-describedby="confirm-problems" aria-keyshortcuts="P" data-testid="confirm-plan">
                {confirmLabel}
                <Kbd onPrimary className="ml-1">
                  P
                </Kbd>
              </Button>
            )}
          </div>
        </div>
      ) : (
        drafts.length === 0 &&
        plan.lots.length === 0 &&
        confirmed.length > 0 && (
          <div role="status" className="rounded-[10px] border border-primary-border bg-primary-soft px-4 py-3 text-primary-ink">
            ✓ {t('dispatch.allConfirmed')}
          </div>
        )
      )}

      {serverConflicts && (
        <ConflictBanner title={t('dispatch.confirm.rejectedTitle')} requestId={serverConflicts.requestId} onDismiss={clearConflicts}>
          {serverConflicts.conflicts.length ? t('dispatch.confirm.rejectedBody', { count: serverConflicts.conflicts.length }) : t('common:conflict.body')}
        </ConflictBanner>
      )}
      {confirm.isError && !serverConflicts && <ErrorState {...errorProps(confirm.error)} onRetry={runConfirm} />}
      {mutationError && <ErrorState {...errorProps(mutationError)} />}

      <div className="grid grid-cols-1 items-start gap-3.5 xl:grid-cols-[minmax(240px,1fr)_minmax(0,2fr)_minmax(240px,1fr)]">
        <section aria-labelledby="lots-title" className="flex flex-col gap-2.5 rounded-xl border border-border bg-surface p-3.5">
          <div className="flex items-center justify-between">
            <h2 id="lots-title" className="m-0 text-[15px] font-semibold">
              {t('dispatch.lots.title')}
            </h2>
            <span className="text-xs text-muted">{t('dispatch.lots.count', { count: plan.lots.length })}</span>
          </div>
          {plan.lots.length === 0 ? (
            <EmptyState title={t('dispatch.lots.emptyTitle')} body={t('dispatch.lots.emptyBody')} />
          ) : (
            <>
              <p className="m-0 text-xs text-muted">{t('dispatch.lots.hint')}</p>
              {plan.lots.map((lot) => (
                <LotCard
                  key={lot.id}
                  lot={lot}
                  trips={plan.trips}
                  busy={editing}
                  onAssign={(tripId) => actions.onDropLot(tripId, lot.id)}
                  onSplit={(pallets, massKg) =>
                    split.mutate({ lotId: lot.id, lotRef: lot.lotRef, pallets, massKg }, { onSuccess: () => toast(t('dispatch.toast.split', { order: lot.orderNumber })) })
                  }
                />
              ))}
            </>
          )}
        </section>

        <section aria-labelledby="trips-title" className="flex flex-col gap-3.5">
          <h2 id="trips-title" className="sr-only">
            {t('dispatch.trips')}
          </h2>
          {drafts.map((trip) => (
            <DraftTripCard
              key={trip.id}
              trip={trip}
              plan={plan}
              actions={actions}
              active={trip.id === active?.id && drafts.length > 1}
              serverConflicts={serverConflicts?.tripId === trip.id ? serverConflicts.conflicts : null}
            />
          ))}
          {confirmed.map((trip) => (
            <ConfirmedTripCard key={trip.id} trip={trip} highlight={trip.number === highlightTrip} />
          ))}
          <NewTripDropZone onDrop={(lotId) => actions.onDropLot(null, lotId)} />
        </section>

        <ResourcesPanel resources={plan.resources} dayStart={plan.dayStart} dayEnd={plan.dayEnd} date={date} highlight={highlightResource} />
      </div>
    </>
  );
}

function DateNav({ date, updated }: { date: string; updated: string }) {
  const { t } = useTranslation();
  const f = useFormat();
  const [, setParams] = useSearchParams();
  const go = (d: string) => setParams(d === DEFAULT_DATE ? {} : { date: d });
  const prev = shiftDate(date, -1);
  const next = shiftDate(date, 1);
  return (
    <div className="flex flex-wrap items-center gap-2">
      <span className="text-[13px] text-muted">{updated}</span>
      <Button variant="secondary" className="font-normal" onClick={() => go(prev)} aria-label={t('dispatch.prevDay', { date: f.date(`${prev}T12:00:00Z`) })}>
        ‹ {f.date(`${prev}T12:00:00Z`)}
      </Button>
      <Button variant="secondary" className="font-normal" onClick={() => go(next)} aria-label={t('dispatch.nextDay', { date: f.date(`${next}T12:00:00Z`) })}>
        {f.date(`${next}T12:00:00Z`)} ›
      </Button>
    </div>
  );
}

export function DispatchPage() {
  const { t } = useTranslation();
  const [params] = useSearchParams();
  const date = params.get('date') ?? DEFAULT_DATE;
  const query = useDispatchPlan(date);
  return (
    <>
      <title>{`${t('dispatch.crumb')} · TMS`}</title>
      <QueryState query={query}>{(plan) => <Planner plan={plan} date={date} dataUpdatedAt={query.dataUpdatedAt} />}</QueryState>
    </>
  );
}

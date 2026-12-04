import type { DispatchPlan, PlanProblem, Trip } from '@tms/api-client';
import { Badge, Button, cn } from '@tms/ui';
import { useState, type DragEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useFormat } from '../../lib/useFormat';
import { useMessage } from '../../lib/useMessage';
import { VehicleMenu } from './AssignMenu';
import { CapacityChart } from './CapacityChart';
import { LOT_MIME } from './LotCard';

export interface TripActions {
  onDropLot: (tripId: string | null, lotId: string) => void;
  onReorderForLot: (trip: Trip, lotId: string) => void;
  onMoveLot: (lotId: string, toTripNumber: string) => void;
  onReplaceVehicle: (trip: Trip, vehicleId: string) => void;
  onSelect: (trip: Trip) => void;
}

function useLotDrop(onDrop: (lotId: string) => void) {
  const [over, setOver] = useState(false);
  return {
    over,
    props: {
      onDragOver: (e: DragEvent) => {
        if (e.dataTransfer.types.includes(LOT_MIME)) {
          e.preventDefault();
          e.dataTransfer.dropEffect = 'move';
          setOver(true);
        }
      },
      onDragLeave: () => setOver(false),
      onDrop: (e: DragEvent) => {
        setOver(false);
        const id = e.dataTransfer.getData(LOT_MIME);
        if (id) {
          e.preventDefault();
          onDrop(id);
        }
      },
    },
  };
}

function ProblemAlert({ problem, trip, plan, actions }: { problem: PlanProblem; trip: Trip; plan: DispatchPlan; actions: TripActions }) {
  const { t } = useTranslation();
  const msg = useMessage();
  const lot = problem.lotId ? plan.lots.find((l) => l.id === problem.lotId) : undefined;
  const capacity = problem.code === 'segment_capacity_exceeded' || problem.code === 'segment_mass_exceeded';
  const vehicle = (problem.code === 'resource_conflict' && problem.params.resourceType === 'vehicle') || problem.code === 'vehicle_missing';
  return (
    <div role="alert" className="flex flex-wrap items-center justify-between gap-2.5 rounded-lg border border-warn-border bg-warn-soft px-3 py-2.5">
      <span className="text-[13px] text-warn-ink-strong">
        <strong>{msg(problem, 'problem')}</strong>{' '}
        {capacity && lot && t('dispatch.problem.capacityHint', { order: lot.orderNumber.replace('2026-', '') })}
        {problem.code === 'resource_conflict' && t('dispatch.problem.resourceHint')}
      </span>
      <div className="flex flex-wrap gap-1.5">
        {capacity && problem.lotId && (
          <>
            <Button variant="warn" size="md" onClick={() => actions.onReorderForLot(trip, problem.lotId!)}>
              {t('dispatch.problem.reorder')}
            </Button>
            {problem.moveToTrip && (
              <Button variant="warn" size="md" onClick={() => actions.onMoveLot(problem.lotId!, problem.moveToTrip!)}>
                {t('dispatch.problem.moveTo', { trip: problem.moveToTrip })}
              </Button>
            )}
          </>
        )}
        {vehicle && (
          <VehicleMenu
            trip={trip}
            resources={plan.resources}
            onPick={(v) => actions.onReplaceVehicle(trip, v)}
            label={problem.code === 'vehicle_missing' ? t('dispatch.vehicle.assign') : t('dispatch.vehicle.replace')}
          />
        )}
      </div>
    </div>
  );
}

export function DraftTripCard({
  trip,
  plan,
  actions,
  active,
  serverConflicts,
}: {
  trip: Trip;
  plan: DispatchPlan;
  actions: TripActions;
  active: boolean;
  serverConflicts?: PlanProblem[] | null;
}) {
  const { t } = useTranslation();
  const f = useFormat();
  const drop = useLotDrop((lotId) => actions.onDropLot(trip.id, lotId));
  return (
    <article
      aria-labelledby={`trip-${trip.id}`}
      data-testid={`trip-${trip.number}`}
      {...drop.props}
      onClick={() => actions.onSelect(trip)}
      className={cn(
        'flex flex-col gap-3 rounded-xl border-2 border-dashed bg-surface px-4 py-3.5',
        drop.over ? 'border-primary bg-primary-soft' : 'border-[color:var(--hatch-border)]',
        active && 'ring-2 ring-primary-border ring-offset-2 ring-offset-bg',
      )}
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <h3 id={`trip-${trip.id}`} className="m-0 text-[15px] font-semibold">
            {trip.number}
          </h3>
          <Badge variant="info" size="sm">
            ▨ {t('common:draft.badge')}
          </Badge>
          {trip.problems.length > 0 && (
            <span className="text-xs font-semibold text-warn-ink">! {t('dispatch.problemsCount', { count: trip.problems.length })}</span>
          )}
        </div>
        <span className="text-[13px] text-muted">
          {[trip.vehicle?.plate ?? t('dispatch.trip.noVehicle'), trip.driver?.name, t('dispatch.trip.capacity', { count: trip.capacityPallets })].filter(Boolean).join(' · ')}
        </span>
      </div>
      {trip.stops.length === 0 ? (
        <p className="m-0 rounded-lg border border-dashed border-border-strong px-3 py-4 text-center text-[13px] text-muted">{t('dispatch.trip.emptyDraft')}</p>
      ) : (
        <ol className="m-0 grid list-none gap-2 p-0" style={{ gridTemplateColumns: `repeat(${Math.min(trip.stops.length, 4)}, minmax(0, 1fr))` }}>
          {trip.stops.map((s) => (
            <li key={s.id} className="rounded-lg border border-border px-2.5 py-2 text-[13px]">
              <div className="font-semibold">
                {s.code} · {t(`dispatch.stop.${s.type}`)}
              </div>
              <div className="text-muted">
                {s.place} · {f.time(s.at)}
              </div>
              <div className="tabular">
                {s.palletsDelta > 0 ? '+' : '−'}
                {t('dispatch.stop.pallets', { count: Math.abs(s.palletsDelta) })} · {s.orderNumber.replace('2026-', '')}
              </div>
            </li>
          ))}
        </ol>
      )}
      <CapacityChart stops={trip.stops} limit={trip.capacityPallets} />
      {(serverConflicts?.length ? serverConflicts : trip.problems).map((p) => (
        // keyed by content, not index: a refetch that removes an earlier problem must not remount (and close) an open menu
        <ProblemAlert key={`${p.code}-${JSON.stringify(p.params)}`} problem={p} trip={trip} plan={plan} actions={actions} />
      ))}
    </article>
  );
}

export function ConfirmedTripCard({ trip, highlight }: { trip: Trip; highlight?: boolean }) {
  const { t } = useTranslation();
  const f = useFormat();
  return (
    <article
      aria-labelledby={`trip-${trip.id}`}
      data-testid={`trip-${trip.number}`}
      className={cn('flex flex-wrap items-center justify-between gap-2 rounded-xl border border-border bg-surface px-4 py-3.5', highlight && 'ring-2 ring-primary')}
    >
      <div className="flex flex-wrap items-center gap-2">
        <h3 id={`trip-${trip.id}`} className="m-0 text-[15px] font-semibold">
          {trip.number}
        </h3>
        <Badge variant="solid" size="sm">
          ✓ {t('dispatch.trip.confirmed')}
        </Badge>
        <span className="text-[13px] text-muted">
          {trip.route.join(' → ')} · {trip.carrier ? t('dispatch.trip.carrier', { name: trip.carrier.name }) : `${trip.vehicle?.plate ?? ''} · ${trip.driver?.name ?? ''}`} ·{' '}
          {t('dispatch.stop.pallets', { count: trip.pallets })}
        </span>
      </div>
      <span className="text-[13px] text-muted">
        {trip.status === 'inProgress' && trip.eta
          ? t('dispatch.trip.onTheWay', { eta: f.time(trip.eta) })
          : trip.driverAcknowledged
            ? `✓ ${t('dispatch.trip.driverSaw')}`
            : t('dispatch.trip.awaitingDriver')}
      </span>
    </article>
  );
}

export function NewTripDropZone({ onDrop }: { onDrop: (lotId: string) => void }) {
  const { t } = useTranslation();
  const drop = useLotDrop(onDrop);
  return (
    <div
      {...drop.props}
      className={cn(
        'rounded-xl border-2 border-dashed p-[18px] text-center text-[13px] text-muted',
        drop.over ? 'border-primary bg-primary-soft text-primary-ink' : 'border-border-strong',
      )}
    >
      {t('dispatch.dropNewTrip')}
    </div>
  );
}

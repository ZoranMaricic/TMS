import type { Lot, Trip } from '@tms/api-client';
import { Button } from '@tms/ui';
import { DropdownMenu } from 'radix-ui';
import { useTranslation } from 'react-i18next';

const itemCls = 'flex min-h-9 cursor-pointer items-center justify-between gap-3 rounded-md px-2 text-[13px] outline-none data-[highlighted]:bg-primary-soft data-[disabled]:cursor-not-allowed data-[disabled]:text-muted';

/** Keyboard/pointer alternative to drag-and-drop (WCAG 2.5.7): "Dodeli turi ▾". */
export function AssignMenu({ lot, trips, onAssign, disabled }: { lot: Lot; trips: Trip[]; onAssign: (tripId: string | null) => void; disabled?: boolean }) {
  const { t } = useTranslation();
  const drafts = trips.filter((tr) => tr.status === 'draft');
  return (
    <DropdownMenu.Root>
      <DropdownMenu.Trigger asChild>
        <Button variant="soft" size="sm" aria-disabled={disabled} aria-label={t('dispatch.lot.assignAria', { order: lot.orderNumber })}>
          {t('dispatch.lot.assign')} ▾
        </Button>
      </DropdownMenu.Trigger>
      <DropdownMenu.Portal>
        <DropdownMenu.Content align="start" sideOffset={4} className="z-50 min-w-56 rounded-lg border border-border bg-surface p-1 text-ink shadow-pop">
          <DropdownMenu.Label className="px-2 py-1 text-xs text-muted">{t('dispatch.lot.assignTo')}</DropdownMenu.Label>
          {drafts.map((tr) => (
            <DropdownMenu.Item key={tr.id} disabled={tr.id === lot.tripId} className={itemCls} onSelect={() => onAssign(tr.id)}>
              <span className="font-semibold">{tr.number}</span>
              <span className="text-xs text-muted">
                {tr.id === lot.tripId ? t('dispatch.lot.current') : t('dispatch.lot.tripFree', { free: tr.capacityPallets - tr.pallets, vehicle: tr.vehicle?.plate ?? '—' })}
              </span>
            </DropdownMenu.Item>
          ))}
          <DropdownMenu.Separator className="my-1 h-px bg-border-subtle" />
          <DropdownMenu.Item className={itemCls} onSelect={() => onAssign(null)}>
            {t('dispatch.lot.newTrip')}
          </DropdownMenu.Item>
        </DropdownMenu.Content>
      </DropdownMenu.Portal>
    </DropdownMenu.Root>
  );
}

export function VehicleMenu({
  trip,
  resources,
  onPick,
  label,
}: {
  trip: Trip;
  resources: { id: string; name: string; kind: string; status: string; blocks: { kind: string; from: string; to: string }[] }[];
  onPick: (vehicleId: string) => void;
  label: string;
}) {
  const { t } = useTranslation();
  const vehicles = resources.filter((r) => r.kind === 'vehicle');
  const overlaps = (r: (typeof vehicles)[number]) =>
    !!trip.window && r.blocks.some((b) => (b.kind === 'service' || b.kind === 'confirmed' || b.kind === 'absence') && b.from < trip.window!.to && trip.window!.from < b.to);
  return (
    <DropdownMenu.Root>
      <DropdownMenu.Trigger asChild>
        <Button variant="warn" size="md">
          {label} ▾
        </Button>
      </DropdownMenu.Trigger>
      <DropdownMenu.Portal>
        <DropdownMenu.Content align="end" sideOffset={4} className="z-50 min-w-60 rounded-lg border border-border bg-surface p-1 text-ink shadow-pop">
          {vehicles.map((v) => {
            const busy = overlaps(v);
            const current = trip.vehicle?.id === v.id;
            return (
              <DropdownMenu.Item key={v.id} disabled={current} className={itemCls} onSelect={() => onPick(v.id)}>
                <span className="font-semibold">{v.name}</span>
                <span className={busy ? 'text-xs text-warn-ink' : 'text-xs text-primary-ink'}>
                  {current ? t('dispatch.lot.current') : busy ? `! ${t('dispatch.vehicle.busy')}` : t('dispatch.vehicle.free')}
                </span>
              </DropdownMenu.Item>
            );
          })}
        </DropdownMenu.Content>
      </DropdownMenu.Portal>
    </DropdownMenu.Root>
  );
}

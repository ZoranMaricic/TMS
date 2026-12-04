import type { Lot, Trip } from '@tms/api-client';
import { Button, cn, Dialog, Field, Input } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useFormat } from '../../lib/useFormat';
import { AssignMenu } from './AssignMenu';

export const LOT_MIME = 'application/x-tms-lot';

export function LotCard({
  lot,
  trips,
  onAssign,
  onSplit,
  busy,
}: {
  lot: Lot;
  trips: Trip[];
  onAssign: (tripId: string | null) => void;
  onSplit: (pallets: number, massKg: number | null) => void;
  busy?: boolean;
}) {
  const [splitOpen, setSplitOpen] = useState(false);
  const { t } = useTranslation();
  const f = useFormat();
  const unknownWeight = lot.weightKg == null;
  const inDraft = trips.find((tr) => tr.id === lot.tripId);
  const splitHint = lot.splitFrom ? `${t('dispatch.lot.splitFrom', { count: lot.splitFrom })} · ADR: ${lot.adr ? t('yes') : t('no')}` : null;
  return (
    <article
      draggable
      onDragStart={(e) => {
        e.dataTransfer.setData(LOT_MIME, lot.id);
        e.dataTransfer.setData('text/plain', lot.orderNumber);
        e.dataTransfer.effectAllowed = 'move';
      }}
      aria-label={t('dispatch.lot.aria', { order: lot.orderNumber, pallets: lot.pallets })}
      data-testid={`lot-${lot.id}`}
      className={cn(
        'flex cursor-grab flex-col gap-1 rounded-[10px] border px-3 py-2.5 shadow-[0_1px_0_var(--border)] active:cursor-grabbing',
        unknownWeight ? 'border-warn-border bg-warn-soft-2' : 'border-border bg-surface',
      )}
    >
      <div className="flex justify-between gap-2">
        <span className="font-semibold">
          {t('units.pallet', { count: lot.pallets })} · {unknownWeight ? t('dispatch.lot.weightUnknown') : `${f.number(lot.weightKg!)} kg`}
        </span>
        <span aria-hidden="true" className="text-faint">
          ⋮⋮
        </span>
      </div>
      <span className="text-[13px]">
        {lot.orderNumber} · {lot.origin} → {lot.destination}
      </span>
      {unknownWeight ? (
        <span className="text-xs text-warn-ink">{t('dispatch.lot.weightUnknownHint')}</span>
      ) : (
        <span className="text-xs text-muted">{splitHint ?? t('dispatch.lot.loading', { date: f.date(lot.loadingWindow.from), range: f.timeRange(lot.loadingWindow.from, lot.loadingWindow.to) })}</span>
      )}
      {inDraft && <span className="text-xs text-primary-ink">▨ {t('dispatch.lot.inDraft', { trip: inDraft.number })}</span>}
      <div className="mt-1.5 flex flex-wrap items-center gap-2.5 text-xs">
        <AssignMenu lot={lot} trips={trips} onAssign={onAssign} disabled={busy} />
        {lot.pallets > 1 && (
          <Button variant="ghost" className="text-xs" aria-disabled={busy} onClick={() => setSplitOpen(true)}>
            {t('dispatch.lot.split')}
          </Button>
        )}
        <Link to={`/orders/${lot.orderNumber}`}>{t('dispatch.lot.openOrder')}</Link>
        <SplitDialog
          open={splitOpen}
          onOpenChange={setSplitOpen}
          lot={lot}
          onSubmit={(p, m) => {
            setSplitOpen(false);
            onSplit(p, m);
          }}
        />
      </div>
    </article>
  );
}

function SplitDialog({ open, onOpenChange, lot, onSubmit }: { open: boolean; onOpenChange: (o: boolean) => void; lot: Lot; onSubmit: (pallets: number, massKg: number | null) => void }) {
  const { t } = useTranslation();
  const [pallets, setPallets] = useState('');
  const [mass, setMass] = useState('');
  const n = Number(pallets);
  const error = pallets && !(Number.isInteger(n) && n >= 1 && n < lot.pallets) ? t('dispatch.lot.splitInvalid', { max: lot.pallets - 1 }) : undefined;
  return (
    <Dialog open={open} onOpenChange={onOpenChange} title={t('dispatch.lot.splitTitle', { order: lot.orderNumber })} description={t('dispatch.lot.splitBody', { count: lot.pallets })}>
      <form
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!error && n) onSubmit(n, mass ? Number(mass) : null);
        }}
      >
        <Field label={t('dispatch.lot.splitPallets')} error={error}>
          {(p) => <Input {...p} inputMode="numeric" autoFocus value={pallets} onChange={(e) => setPallets(e.target.value)} />}
        </Field>
        <Field label={t('dispatch.lot.splitMass')} hint={t('dispatch.lot.splitMassHint')}>
          {(p) => <Input {...p} inputMode="decimal" value={mass} onChange={(e) => setMass(e.target.value)} />}
        </Field>
        <div className="flex gap-2">
          <Button type="submit" aria-disabled={!n || !!error}>
            {t('dispatch.lot.splitSubmit')}
          </Button>
          <Button variant="secondary" onClick={() => onOpenChange(false)}>
            {t('common:cancel')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

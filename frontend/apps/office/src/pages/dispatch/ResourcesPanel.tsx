import type { Resource, ResourceBlock } from '@tms/api-client';
import { cn } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { useFormat } from '../../lib/useFormat';

const blockClass: Record<ResourceBlock['kind'], string> = {
  confirmed: 'bg-status-done',
  draft: 'hatch-bar',
  service: 'bg-res-busy',
  absence: 'bg-res-absent',
};

export function ResourcesPanel({ resources, dayStart, dayEnd, date, highlight }: { resources: Resource[]; dayStart: string; dayEnd: string; date: string; highlight?: string | null }) {
  const { t } = useTranslation();
  const f = useFormat();
  const start = new Date(dayStart).getTime();
  const span = new Date(dayEnd).getTime() - start;
  const pct = (iso: string) => Math.min(100, Math.max(0, ((new Date(iso).getTime() - start) / span) * 100));
  const vehicles = resources.filter((r) => r.kind !== 'driver');
  const drivers = resources.filter((r) => r.kind === 'driver');

  const row = (r: Resource) => {
    const conflict = r.status === 'conflict';
    const caption =
      r.blocks.length === 0
        ? r.capacityPallets
          ? t('dispatch.resources.capacity', { pallets: r.capacityPallets, tons: (r.maxKg ?? 0) / 1000 })
          : t('dispatch.resources.freeAllDay')
        : r.blocks
            .map((b) => t(`dispatch.resources.block.${b.kind}`, { trip: b.tripNumber ?? '', range: new Date(b.to).getTime() - new Date(b.from).getTime() >= 20 * 3600_000 ? t('dispatch.resources.allDay') : f.timeRange(b.from, b.to) }))
            .join(' · ');
    const statusKey = r.kind === 'driver' && r.status === 'free' ? 'driver' : r.status;
    return (
      <li key={r.id} className={cn('flex flex-col gap-1', highlight === r.name && 'rounded-md outline-2 outline-offset-4 outline-primary')}>
        <div className="flex justify-between text-[13px]">
          <span className="font-semibold">{r.name}</span>
          <span className={conflict ? 'font-semibold text-warn-ink' : r.status === 'free' && r.kind !== 'driver' ? 'text-primary-ink' : 'text-muted'}>
            {conflict && '! '}
            {t(`dispatch.resources.status.${statusKey}`)}
          </span>
        </div>
        <div className="relative h-3.5 overflow-hidden rounded bg-surface-2" aria-hidden="true">
          {[...r.blocks].sort((a, b) => (a.kind === 'draft' ? -1 : 0) - (b.kind === 'draft' ? -1 : 0)).map((b, i) => (
            <span
              key={i}
              className={cn('absolute box-border rounded', b.kind === 'draft' ? 'inset-y-0' : 'top-[3px] bottom-[3px]', blockClass[b.kind], conflict && b.kind === 'draft' && 'border-2 border-status-problem')}
              style={{ left: `${pct(b.from)}%`, width: `${Math.max(1, pct(b.to) - pct(b.from))}%` }}
            />
          ))}
        </div>
        <span className="text-xs text-muted">{caption}</span>
      </li>
    );
  };

  return (
    <section aria-labelledby="res-title" className="flex flex-col gap-2.5 rounded-xl border border-border bg-surface p-3.5">
      <div className="flex items-center justify-between">
        <h2 id="res-title" className="m-0 text-[15px] font-semibold">
          {t('dispatch.resources.title', { date: f.date(`${date}T12:00:00Z`) })}
        </h2>
        <span className="text-xs text-muted">{t('dispatch.resources.hours', { from: f.time(dayStart).slice(0, 2), to: f.time(dayEnd).slice(0, 2) })}</span>
      </div>
      {resources.length === 0 ? (
        <p className="m-0 text-[13px] text-muted">{t('dispatch.resources.empty')}</p>
      ) : (
        <>
          <ul className="m-0 flex list-none flex-col gap-2.5 p-0">{vehicles.map(row)}</ul>
          <div className="h-px bg-border-subtle" />
          <ul className="m-0 flex list-none flex-col gap-2.5 p-0">{drivers.map(row)}</ul>
          <ul className="m-0 mt-1 flex list-none flex-wrap gap-2.5 p-0 text-[11px] text-muted" aria-label={t('dispatch.resources.legend')}>
            <li className="flex items-center gap-1">
              <span aria-hidden="true" className="inline-block h-2.5 w-3 rounded-sm bg-status-done" />▮ {t('dispatch.resources.legendConfirmed')}
            </li>
            <li className="flex items-center gap-1">
              <span aria-hidden="true" className="hatch-bar inline-block h-2.5 w-3 rounded-sm" />▨ {t('dispatch.resources.legendDraft')}
            </li>
            <li className="flex items-center gap-1">
              <span aria-hidden="true" className="inline-block h-2.5 w-3 rounded-sm bg-res-busy" />▮ {t('dispatch.resources.legendBusy')}
            </li>
          </ul>
        </>
      )}
    </section>
  );
}

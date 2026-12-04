import { computeSegmentLoads, type TripStop } from '@tms/api-client';
import { cn } from '@tms/ui';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';

const PLOT_H = 84;

/**
 * Pallets on board per segment vs. the vehicle limit. Over-limit segments use the problem colour,
 * a thicker cap and the text "14 / 13", so the state is never colour-only. A visually hidden table
 * carries the same data for screen readers.
 */
export function CapacityChart({ stops, limit }: { stops: Pick<TripStop, 'code' | 'palletsDelta'>[]; limit: number }) {
  const { t } = useTranslation();
  const id = useId();
  const segments = computeSegmentLoads(stops, limit);
  if (segments.length === 0) return null;
  const scale = Math.max(limit, ...segments.map((s) => s.load)) * 1.08;
  const limitY = (limit / scale) * PLOT_H;
  return (
    <figure className="m-0 flex flex-col gap-1.5" aria-labelledby={`${id}-cap`} data-testid="capacity-chart">
      <figcaption id={`${id}-cap`} className="text-xs font-semibold text-muted">
        {t('dispatch.capacity.caption', { limit })}
      </figcaption>
      <div aria-hidden="true" className="relative">
        <div
          className="relative grid items-end gap-2 border-b border-border-strong"
          style={{ gridTemplateColumns: `repeat(${segments.length}, minmax(0, 1fr))`, height: PLOT_H + 18 }}
        >
          <div className="pointer-events-none absolute inset-x-0 border-t border-dashed border-warn-strong" style={{ bottom: limitY }}>
            <span className="absolute -top-4 right-0 text-[10px] text-warn-ink">{t('dispatch.capacity.limit', { limit })}</span>
          </div>
          {segments.map((s) => (
            <div key={s.label} className="flex flex-col items-center gap-1" data-over={s.over} data-testid="capacity-bar">
              <span className={cn('tabular text-xs', s.over && 'font-bold text-warn-ink')}>{s.over ? `${s.load} / ${s.limit}` : s.load}</span>
              <span
                className={cn('box-border w-3/5 rounded-t', s.over ? 'border-t-[3px] border-warn-strong bg-status-problem' : 'bg-status-done')}
                style={{ height: Math.max(2, (s.load / scale) * PLOT_H) }}
              />
            </div>
          ))}
        </div>
        <div className="grid gap-2 text-center text-xs text-muted" style={{ gridTemplateColumns: `repeat(${segments.length}, minmax(0, 1fr))` }}>
          {segments.map((s) => (
            <span key={s.label} className={cn(s.over && 'font-semibold text-warn-ink')}>
              {s.over && '! '}
              {s.label}
            </span>
          ))}
        </div>
      </div>
      <table className="sr-only">
        <caption>{t('dispatch.capacity.caption', { limit })}</caption>
        <thead>
          <tr>
            <th scope="col">{t('dispatch.capacity.segment')}</th>
            <th scope="col">{t('dispatch.capacity.pallets')}</th>
            <th scope="col">{t('dispatch.capacity.state')}</th>
          </tr>
        </thead>
        <tbody>
          {segments.map((s) => (
            <tr key={s.label}>
              <th scope="row">{s.label}</th>
              <td>
                {s.load} / {s.limit}
              </td>
              <td>{s.over ? t('dispatch.capacity.over') : t('dispatch.capacity.ok')}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </figure>
  );
}

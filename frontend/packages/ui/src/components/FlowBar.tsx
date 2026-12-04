import { useTranslation } from 'react-i18next';
import { cn } from '../lib/cn';

export type FlowSegmentKey = 'plan' | 'execution' | 'documents' | 'billing';
export type FlowState = 'done' | 'progress' | 'problem' | 'partial' | 'notStarted' | 'draft';

export interface FlowSegment {
  key: FlowSegmentKey;
  state: FlowState;
  /** Short status line, e.g. "Confirmed" (already translated). */
  label?: string;
  /** Secondary detail line (already translated). */
  detail?: string;
  href?: string;
}

/** Non-colour cue for every state (WCAG 1.4.1). */
export const FLOW_SYMBOL: Record<FlowState, string> = {
  done: '✓',
  progress: '●',
  problem: '!',
  partial: '◐',
  notStarted: '○',
  draft: '▨',
};

const topBorder: Record<FlowState, string> = {
  done: 'border-t-status-done',
  progress: 'border-t-status-progress',
  problem: 'border-t-status-problem',
  partial: 'border-t-status-neutral',
  notStarted: 'border-t-status-neutral',
  draft: 'border-t-[color:var(--hatch-border)] [border-top-style:dashed]',
};

const ORDER: FlowSegmentKey[] = ['plan', 'execution', 'documents', 'billing'];

function sortSegments(segments: FlowSegment[]) {
  return [...segments].sort((a, b) => ORDER.indexOf(a.key) - ORDER.indexOf(b.key));
}

/**
 * Full 4-segment flow bar used in an order header. Each segment is a link (when `href`)
 * showing step number, name, symbol + status and detail.
 */
export function FlowBar({
  segments,
  renderLink,
  className,
}: {
  segments: FlowSegment[];
  renderLink?: (seg: FlowSegment, children: React.ReactNode, className: string) => React.ReactNode;
  className?: string;
}) {
  const { t } = useTranslation('common');
  return (
    <section aria-label={t('flow.label')} className={cn('grid grid-cols-2 gap-2.5 md:grid-cols-4', className)}>
      {sortSegments(segments).map((seg, i) => {
        const problem = seg.state === 'problem';
        const cls = cn(
          'flex flex-col gap-1 rounded-[10px] border border-t-4 px-3.5 py-3 text-ink hover:text-ink',
          problem ? 'border-warn-border bg-warn-soft' : 'border-border bg-surface',
          topBorder[seg.state],
        );
        const inner = (
          <>
            <span className={cn('text-xs font-semibold tracking-[.04em] uppercase', problem ? 'text-warn-ink' : 'text-muted')}>
              {i + 1} · {t(`flow.segments.${seg.key}`)}
            </span>
            <span className="font-semibold" data-testid={`flow-${seg.key}-status`}>
              <span aria-hidden="true">{FLOW_SYMBOL[seg.state]} </span>
              <span className="sr-only">{t(`flow.states.${seg.state}`)}: </span>
              {seg.label ?? t(`flow.states.${seg.state}`)}
            </span>
            {seg.detail && <span className={cn('text-[13px]', problem ? 'text-warn-ink' : 'text-muted')}>{seg.detail}</span>}
          </>
        );
        return (
          <div key={seg.key} data-state={seg.state} className="contents">
            {seg.href && renderLink ? (
              renderLink(seg, inner, cls)
            ) : (
              <div className={cls} data-state={seg.state}>
                {inner}
              </div>
            )}
          </div>
        );
      })}
    </section>
  );
}

const miniFill: Record<FlowState, string> = {
  done: 'bg-status-done',
  progress: 'bg-status-progress',
  problem: 'bg-status-problem',
  partial: 'bg-status-neutral',
  notStarted: 'bg-status-empty',
  draft: 'hatch-mini border border-primary-border',
};

/** Compact 4-bar version for list rows. Accessible name lists every segment's state in words. */
export function FlowMiniBar({ segments, className }: { segments: Pick<FlowSegment, 'key' | 'state'>[]; className?: string }) {
  const { t } = useTranslation('common');
  const sorted = sortSegments(segments as FlowSegment[]);
  const label = sorted
    .map((s) => t('flow.segmentAria', { segment: t(`flow.segments.${s.key}`), state: t(`flow.states.${s.state}`) }))
    .join(', ');
  return (
    <div role="img" aria-label={label} className={cn('grid grid-cols-4 gap-1', className)}>
      {sorted.map((s) => (
        <span key={s.key} data-state={s.state} className={cn('box-border h-1.5 rounded-[3px]', miniFill[s.state])} />
      ))}
    </div>
  );
}

const legendStates: FlowState[] = ['done', 'progress', 'problem', 'notStarted'];

/** Legend with colour swatch + symbol + word for each state. */
export function FlowLegend({ className, states = legendStates }: { className?: string; states?: FlowState[] }) {
  const { t } = useTranslation('common');
  return (
    <div className={cn('flex flex-col gap-1.5 text-xs text-muted', className)}>
      <span>{t('flow.legendCaption')}</span>
      <ul className="m-0 flex list-none flex-wrap gap-3 p-0">
        {states.map((s) => (
          <li key={s} className="flex items-center gap-[5px]">
            <span
              aria-hidden="true"
              className={cn('box-border h-1.5 w-3.5 rounded-[3px]', miniFill[s], s === 'notStarted' && 'border border-status-empty-border')}
            />
            <span aria-hidden="true">{FLOW_SYMBOL[s]}</span>
            {t(`flow.states.${s}`)}
          </li>
        ))}
      </ul>
    </div>
  );
}

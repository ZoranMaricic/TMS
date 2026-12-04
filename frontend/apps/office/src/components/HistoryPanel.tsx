import type { HistoryEvent } from '@tms/api-client';
import { cn } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { useFormat } from '../lib/useFormat';
import { useMessage } from '../lib/useMessage';

function tone(code: string): string {
  if (code.startsWith('stop_')) return 'bg-status-progress';
  if (/confirmed|accepted|delivered|completed|issued|acknowledged/.test(code)) return 'bg-status-done';
  if (/conflict|rejected/.test(code)) return 'bg-status-problem';
  return 'bg-status-neutral';
}

/** Side panel: operational events and audit changes in one list (who, when, why). */
export function HistoryPanel({ events, className }: { events: HistoryEvent[]; className?: string }) {
  const { t } = useTranslation();
  const f = useFormat();
  const msg = useMessage();
  return (
    <aside
      aria-labelledby="history-title"
      className={cn('flex min-w-0 flex-[1_1_300px] flex-col gap-3 rounded-xl border border-border bg-surface px-[18px] py-4', className)}
    >
      <div className="flex justify-between">
        <h2 id="history-title" className="m-0 text-base font-semibold">
          {t('history.title')}
        </h2>
        <span className="text-xs text-muted">{t('history.subtitle')}</span>
      </div>
      <ol className="m-0 flex list-none flex-col gap-3 p-0">
        {events.map((e) => (
          <li key={e.id} className="flex gap-2.5">
            <span aria-hidden="true" className={cn('mt-1.5 h-2 w-2 flex-[0_0_8px] rounded-full', tone(e.code))} />
            <div>
              <div className="font-medium">{msg({ code: e.code, params: e.params }, 'historymsg')}</div>
              <div className="text-xs text-muted">
                {t(`actor.${e.actorKind}`, { name: e.actorName })}
                {' · '}
                {e.receivedAt ? t('history.reportedReceived', { reported: f.time(e.at), received: f.time(e.receivedAt) }) : f.dateTime(e.at)}
                {e.params.reason ? ` · ${t('history.reason', { reason: e.params.reason })}` : ''}
              </div>
            </div>
          </li>
        ))}
      </ol>
    </aside>
  );
}

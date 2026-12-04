import { useMarkNotificationsRead, useNotifications, workToday, type NotificationItem } from '@tms/api-client';
import { cn, Segmented, useNow } from '@tms/ui';
import { Popover } from 'radix-ui';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { useFormat } from '../lib/useFormat';
import { useMessage } from '../lib/useMessage';
import { displayMsg, targetHref } from '../lib/status';

const dot: Record<NotificationItem['urgency'], string> = { urgent: 'bg-danger', today: 'bg-warn', watch: 'bg-faint' };

/** Bell popover: the user's notifications, newest first, grouped Today / Earlier. */
const belgradeDay = (iso: string) => new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Belgrade', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date(iso));

export function NotificationsPanel({ children, unread }: { children: ReactNode; unread: number }) {
  const { t, i18n } = useTranslation();
  const msg = useMessage();
  const f = useFormat();
  const now = useNow(60_000);
  const navigate = useNavigate();
  const query = useNotifications();
  const mark = useMarkNotificationsRead();
  const [open, setOpen] = useState(false);
  const [tab, setTab] = useState<'all' | 'unread'>('all');

  const items = (query.data?.items ?? []).filter((n) => tab === 'all' || !n.read);
  const todayKey = workToday();
  const groups = [
    { key: 'today', items: items.filter((n) => belgradeDay(n.at) === todayKey) },
    { key: 'earlier', items: items.filter((n) => belgradeDay(n.at) !== todayKey) },
  ].filter((g) => g.items.length);

  const text = (n: NotificationItem) => (i18n.exists(`notify.${n.message.code}`) ? msg(displayMsg(n.message), 'notify') : msg(n.message, 'work', 'title') || msg(n.message, 'notify'));

  const openItem = (n: NotificationItem) => {
    if (!n.read) mark.mutate([n.id]);
    setOpen(false);
    if (n.target) navigate(targetHref(n.target.type, n.target.number));
  };

  return (
    <Popover.Root open={open} onOpenChange={setOpen}>
      <Popover.Trigger asChild>{children}</Popover.Trigger>
      <Popover.Portal>
        <Popover.Content
          side="right"
          align="start"
          sideOffset={10}
          collisionPadding={8}
          aria-label={t('notifications.title')}
          className="z-50 flex max-h-[min(640px,calc(100vh-16px))] w-[min(380px,calc(100vw-16px))] flex-col overflow-hidden rounded-xl bg-surface text-ink shadow-pop"
          data-testid="notifications"
        >
          <div className="flex items-center gap-2 px-3.5 pt-3 pb-2">
            <h2 className="m-0 flex-1 text-[15px] font-semibold">{t('notifications.title')}</h2>
            {unread > 0 && (
              <button type="button" className="border-0 bg-transparent p-0 text-[13px] font-semibold text-link hover:text-link-hover" onClick={() => mark.mutate('all')}>
                {t('notifications.markAll')}
              </button>
            )}
          </div>
          <div className="px-3.5 pb-2">
            <Segmented
              label={t('notifications.show')}
              value={tab}
              onChange={setTab}
              options={[
                { value: 'all', label: t('notifications.all', { count: query.data?.items.length ?? 0 }) },
                { value: 'unread', label: t('notifications.unread', { count: unread }) },
              ]}
              className="w-full"
            />
          </div>
          <div className="flex-1 overflow-y-auto pb-2">
            {groups.length === 0 ? (
              <div role="status" className="flex flex-col items-center gap-1 px-6 py-10 text-center">
                <b>{tab === 'unread' ? t('notifications.emptyUnread') : t('notifications.empty')}</b>
                <span className="text-[13px] text-muted">{t('notifications.emptyHint')}</span>
              </div>
            ) : (
              groups.map((g) => (
                <section key={g.key} aria-labelledby={`ntf-${g.key}`}>
                  <h3 id={`ntf-${g.key}`} className="label-caps m-0 px-3.5 pt-2.5 pb-1 text-[11px]">
                    {t(`notifications.groups.${g.key}`)}
                  </h3>
                  <ul className="m-0 list-none p-0">
                    {g.items.map((n) => (
                      <li key={n.id}>
                        <button
                          type="button"
                          onClick={() => openItem(n)}
                          className={cn('flex w-full items-start gap-3 border-0 px-3.5 py-2.5 text-left hover:bg-surface-2', n.read ? 'bg-transparent' : 'bg-primary-soft/50')}
                          data-testid="notification"
                        >
                          <span aria-hidden="true" className={cn('mt-1.5 h-2 w-2 flex-none rounded-full', dot[n.urgency])} />
                          <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                            <span className={cn('text-[13.5px] leading-[18px]', !n.read && 'font-semibold')}>{text(n)}</span>
                            <span className="text-xs text-muted">
                              {t(`notifications.category.${n.category}`)} · {f.relative(new Date(n.at).getTime(), now)}
                              {!n.read && <span className="sr-only">, {t('notifications.unreadMark')}</span>}
                            </span>
                          </span>
                        </button>
                      </li>
                    ))}
                  </ul>
                </section>
              ))
            )}
          </div>
          {query.data?.source === 'derived' && <p className="m-0 border-t border-border-subtle px-3.5 py-2.5 text-xs text-muted">{t('notifications.derivedNote')}</p>}
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  );
}

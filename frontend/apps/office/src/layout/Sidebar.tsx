import { logout, useMe, useNotifications, useOverview, type Permission } from '@tms/api-client';
import { Button, cn, LanguageSwitcher, ThemeToggle, useToast } from '@tms/ui';
import { useQueryClient } from '@tanstack/react-query';
import { Popover } from 'radix-ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { NavLink, useLocation } from 'react-router';
import { useGlobalSearch } from './searchContext';
import { NotificationsPanel } from './NotificationsPanel';
import { Icon } from '../components/Icon';
import { ICON } from '../lib/icons';

type NavItem = { to: string; key: keyof typeof ICON; end?: boolean; match?: string[]; perm?: Permission };
const groups: { key: string; items: NavItem[] }[] = [
  { key: 'operations', items: [{ to: '/', key: 'today', end: true }, { to: '/dispatch', key: 'dispatch' }] },
  { key: 'sales', items: [{ to: '/sales', key: 'inquiries', match: ['/sales/inquiries'] }, { to: '/orders', key: 'orders', match: ['/orders', '/sales/orders'] }] },
  { key: 'execution', items: [{ to: '/trips', key: 'trips' }, { to: '/fleet', key: 'fleet' }] },
  { key: 'partners', items: [{ to: '/partners', key: 'carriers' }] },
  {
    key: 'finance',
    items: [
      { to: '/finance', key: 'finance', match: ['/finance/settlements', '/finance/invoices'] },
      { to: '/finance/banks', key: 'banks', perm: 'finance.read' },
      { to: '/finance/payroll', key: 'payroll', perm: 'finance.read' },
      { to: '/finance/vat-refunds', key: 'vatRefunds', perm: 'finance.read' },
      { to: '/finance/excise', key: 'excise', perm: 'finance.read' },
    ],
  },
];

const RAIL_KEY = 'tms-rail';
const readCollapsed = () => {
  try {
    return localStorage.getItem(RAIL_KEY) === 'collapsed';
  } catch {
    return false;
  }
};

export function Sidebar() {
  const { t } = useTranslation();
  const me = useMe();
  const overview = useOverview();
  const notifications = useNotifications();
  const search = useGlobalSearch();
  const { pathname } = useLocation();
  const [collapsed, setCollapsed] = useState(readCollapsed);
  const [mobileOpen, setMobileOpen] = useState(false);
  const qc = useQueryClient();
  const toast = useToast();
  const [signingOut, setSigningOut] = useState(false);
  /** Ends the session, drops every cached response, and lets AuthGate show the sign-in form (me → 401). */
  const signOut = async () => {
    if (signingOut) return;
    setSigningOut(true);
    try {
      await logout();
      qc.removeQueries({ type: 'inactive' });
      await qc.resetQueries();
    } catch {
      setSigningOut(false);
      toast(t('nav.signOutFailed'), 'error');
    }
  };

  const urgent = overview.data?.exceptions.filter((x) => x.urgency === 'urgent').length ?? 0;
  const conflicts = overview.data?.kpis.planConflicts.count ?? 0;
  const unread = notifications.data?.unread ?? 0;
  const badge: Partial<Record<NavItem['key'], { n: number; hot: boolean; label: string }>> = {
    today: overview.data?.exceptions.length ? { n: overview.data.exceptions.length, hot: urgent > 0, label: t('nav.todayBadge', { count: overview.data.exceptions.length, urgent }) } : undefined,
    trips: conflicts ? { n: conflicts, hot: true, label: t('nav.tripsBadge', { count: conflicts }) } : undefined,
  };

  const toggle = () => {
    setCollapsed((c) => {
      try {
        localStorage.setItem(RAIL_KEY, c ? 'expanded' : 'collapsed');
      } catch {
        /* ignore */
      }
      return !c;
    });
  };

  const isActive = (item: NavItem) => (item.end ? pathname === item.to : item.match ? item.match.some((m) => pathname.startsWith(m)) : pathname.startsWith(item.to));
  const name = me.data?.user.name ?? '…';
  const initials = name
    .split(/[\s.]+/)
    .filter(Boolean)
    .map((p) => p[0])
    .join('')
    .slice(0, 2)
    .toUpperCase();
  const wide = !collapsed;

  return (
    <aside
      aria-label={t('nav.rail')}
      data-collapsed={collapsed}
      className={cn(
        'box-border flex flex-[1_1_100%] flex-col gap-4 bg-chrome px-3 py-4 text-chrome-ink md:sticky md:top-0 md:h-screen md:overflow-y-auto',
        wide ? 'md:flex-[0_0_232px]' : 'md:flex-[0_0_64px] md:px-2',
      )}
    >
      {/* brand + company + bell */}
      <div className={cn('flex items-center gap-2.5 px-1', !wide && 'md:flex-col')}>
        <span aria-hidden="true" className="inline-flex h-8 w-8 flex-none items-center justify-center rounded-[9px] bg-primary text-primary-fg">
          <Icon d={ICON.trips} size={17} strokeWidth={2} />
        </span>
        <span className={cn('flex min-w-0 flex-1 flex-col', !wide && 'md:hidden')}>
          <span className="text-[15px] leading-5 font-bold tracking-[-0.01em] text-chrome-strong">{t('nav.product')}</span>
          <span className="truncate text-xs leading-4 text-chrome-muted" title={me.data?.tenant.name}>
            {me.data?.tenant.name ?? '…'}
          </span>
        </span>
        <NotificationsPanel unread={unread}>
          <button
            type="button"
            aria-label={unread ? t('notifications.openUnread', { count: unread }) : t('notifications.open')}
            className="relative inline-flex h-9 w-9 flex-none items-center justify-center rounded-lg border-0 bg-transparent text-chrome-ink hover:bg-chrome-2 hover:text-chrome-strong"
            data-testid="bell"
          >
            <Icon d={ICON.bell} size={17} />
            {unread > 0 && (
              <span aria-hidden="true" className="absolute top-1 right-1 min-w-4 rounded-full bg-danger px-1 text-center text-[10px] leading-4 font-bold text-white">
                {unread > 9 ? '9+' : unread}
              </span>
            )}
          </button>
        </NotificationsPanel>
        <button
          type="button"
          className="inline-flex h-9 w-9 flex-none items-center justify-center rounded-lg border-0 bg-transparent text-chrome-ink hover:bg-chrome-2 md:hidden"
          aria-expanded={mobileOpen}
          aria-controls="rail-nav"
          aria-label={t('nav.menu')}
          onClick={() => setMobileOpen((o) => !o)}
        >
          <Icon d={ICON.menu} size={18} />
        </button>
      </div>

      <div id="rail-nav" className={cn('flex-1 flex-col gap-4', mobileOpen ? 'flex' : 'hidden md:flex')}>
        <button
          type="button"
          onClick={search.open}
          aria-keyshortcuts="Control+K /"
          aria-label={t('search.label')}
          title={wide ? undefined : t('search.label')}
          className={cn(
            'flex h-[34px] w-full items-center gap-2.5 rounded-lg border-0 bg-chrome-2 px-2.5 text-left text-chrome-muted shadow-[inset_0_0_0_1px_var(--chrome-border)] hover:text-chrome-strong',
            !wide && 'md:justify-center md:px-0',
          )}
        >
          <Icon d={ICON.search} size={16} strokeWidth={2} />
          <span className={cn('flex-1', !wide && 'md:hidden')}>{t('nav.searchJump')}</span>
          <span className={cn('rounded-[5px] bg-chrome px-1.5 py-px text-[11px] font-semibold', !wide && 'md:hidden')}>⌘K</span>
        </button>

        <nav aria-label={t('nav.label')} className="flex flex-1 flex-col gap-[18px]">
          {groups.map((g) => (
            <div key={g.key} className="flex flex-col gap-0.5" role="group" aria-labelledby={`nav-g-${g.key}`}>
              <div id={`nav-g-${g.key}`} className={cn('px-2.5 pb-1.5 text-[11px] leading-4 font-semibold tracking-[.06em] text-chrome-muted uppercase', !wide && 'md:sr-only')}>
                {t(`nav.groups.${g.key}`)}
              </div>
              {g.items.filter((item) => !item.perm || !!me.data?.permissions.includes(item.perm)).map((item) => {
                const active = isActive(item);
                const b = badge[item.key];
                return (
                  <NavLink
                    key={item.key}
                    to={item.to}
                    end={item.end}
                    aria-current={active ? 'page' : undefined}
                    title={wide ? undefined : t(`nav.${item.key}`)}
                    onClick={() => setMobileOpen(false)}
                    className={cn(
                      'relative flex h-[34px] items-center gap-2.5 rounded-lg px-2.5 font-medium text-chrome-ink hover:bg-chrome-2 hover:text-chrome-strong',
                      active && 'bg-chrome-2 text-chrome-strong shadow-[inset_0_0_0_1px_var(--chrome-border)]',
                      !wide && 'md:justify-center md:px-0',
                    )}
                  >
                    <Icon d={ICON[item.key]} className={active ? 'text-chrome-strong' : 'text-chrome-muted'} />
                    <span className={cn('truncate', !wide && 'md:sr-only')}>{t(`nav.${item.key}`)}</span>
                    {b && (
                      <span
                        aria-label={b.label}
                        className={cn(
                          'ml-auto rounded-[9px] px-[7px] text-[11px] leading-[18px] font-semibold',
                          b.hot ? 'bg-danger text-white dark:text-[#1c1917]' : 'bg-chrome-border text-chrome-ink',
                          !wide && 'md:absolute md:top-0 md:right-0 md:px-1 md:text-[10px] md:leading-4',
                        )}
                      >
                        {b.n}
                      </span>
                    )}
                  </NavLink>
                );
              })}
            </div>
          ))}
        </nav>

        <div className="flex flex-col gap-0.5 border-t border-chrome-2 pt-3">
          <NavLink
            to="/code-lists"
            title={wide ? undefined : t('nav.codeLists')}
            onClick={() => setMobileOpen(false)}
            className={({ isActive: a }) =>
              cn(
                'flex h-[34px] items-center gap-2.5 rounded-lg px-2.5 font-medium text-chrome-ink hover:bg-chrome-2 hover:text-chrome-strong',
                a && 'bg-chrome-2 text-chrome-strong',
                !wide && 'md:justify-center md:px-0',
              )
            }
          >
            <Icon d={ICON.codeLists} className="text-chrome-muted" />
            <span className={cn(!wide && 'md:sr-only')}>{t('nav.codeLists')}</span>
          </NavLink>
          <NavLink
            to="/settings"
            title={wide ? undefined : t('nav.settings')}
            className={({ isActive: a }) =>
              cn(
                'flex h-[34px] items-center gap-2.5 rounded-lg px-2.5 font-medium text-chrome-ink hover:bg-chrome-2 hover:text-chrome-strong',
                a && 'bg-chrome-2 text-chrome-strong',
                !wide && 'md:justify-center md:px-0',
              )
            }
          >
            <Icon d={ICON.settings} className="text-chrome-muted" />
            <span className={cn(!wide && 'md:sr-only')}>{t('nav.settings')}</span>
          </NavLink>
          <button
            type="button"
            onClick={toggle}
            aria-label={collapsed ? t('nav.expand') : t('nav.collapse')}
            aria-pressed={collapsed}
            title={wide ? undefined : t('nav.expand')}
            className={cn(
              'hidden h-[34px] items-center gap-2.5 rounded-lg border-0 bg-transparent px-2.5 font-medium text-chrome-ink hover:bg-chrome-2 hover:text-chrome-strong md:flex',
              !wide && 'md:justify-center md:px-0',
            )}
            data-testid="rail-toggle"
          >
            <Icon d={collapsed ? ICON.expand : ICON.collapse} className="text-chrome-muted" />
            <span className={cn(!wide && 'md:sr-only')}>{t('nav.collapse')}</span>
          </button>
          <Popover.Root>
            <Popover.Trigger asChild>
              <button
                type="button"
                aria-label={t('nav.profile', { name, role: me.data ? t(`roles.${me.data.user.role}`) : '' })}
                className={cn(
                  'mt-1 flex h-[46px] items-center gap-2.5 rounded-lg border-0 bg-chrome-2 px-2 text-left text-chrome-ink shadow-[0_0_0_1px_var(--chrome-border)] hover:text-chrome-strong',
                  !wide && 'md:justify-center md:px-0',
                )}
              >
                <span aria-hidden="true" className="inline-flex h-7 w-7 flex-none items-center justify-center rounded-full bg-chrome-border text-xs font-semibold text-white">
                  {initials}
                </span>
                <span className={cn('flex min-w-0 flex-col', !wide && 'md:hidden')}>
                  <span className="truncate font-semibold text-chrome-strong">{name}</span>
                  <span className="truncate text-[11.5px] leading-[14px] text-chrome-muted">{me.data ? t(`roles.${me.data.user.role}`) : ''}</span>
                </span>
              </button>
            </Popover.Trigger>
            <Popover.Portal>
              <Popover.Content side="top" align="start" sideOffset={8} className="z-50 flex w-[280px] flex-col gap-3 rounded-xl bg-surface p-3 text-ink shadow-pop">
                <div data-testid="profile-menu">
                  <div className="font-semibold">{name}</div>
                  <div className="text-xs text-muted">{me.data ? [t(`roles.${me.data.user.role}`), me.data.team].filter(Boolean).join(' · ') : ''}</div>
                  <div className="text-xs text-muted">{me.data ? t('nav.profileScope', { scope: me.data.tenant.name }) : ''}</div>
                </div>
                <div className="h-px bg-border-subtle" />
                <LanguageSwitcher />
                <ThemeToggle />
                <div className="h-px bg-border-subtle" />
                <Button type="button" variant="secondary" size="sm" className="justify-start" aria-disabled={signingOut || undefined} onClick={() => void signOut()}>
                  <Icon d={ICON.signOut} className="text-muted" />
                  {signingOut ? t('nav.signingOut') : t('nav.signOut')}
                </Button>
              </Popover.Content>
            </Popover.Portal>
          </Popover.Root>
        </div>
      </div>
    </aside>
  );
}

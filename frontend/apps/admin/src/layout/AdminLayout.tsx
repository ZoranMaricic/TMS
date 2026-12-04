import { platformLogout, usePlatformMe } from '@tms/api-client';
import { Button, cn, LanguageSwitcher, SkipLink, ThemeToggle, useToast } from '@tms/ui';
import { useQueryClient } from '@tanstack/react-query';
import { Popover } from 'radix-ui';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { NavLink, Outlet, useLocation } from 'react-router';
import { AuthGate } from '../components/AuthGate';
import { ChangePasswordDialog } from '../components/ChangePasswordDialog';
import { Icon } from '../components/Icon';
import { ICON } from '../lib/icons';

const NAV = [
  { to: '/', key: 'companies', end: false, match: (p: string) => p === '/' || p.startsWith('/companies') },
  { to: '/demo', key: 'demo', match: (p: string) => p.startsWith('/demo') },
  { to: '/admins', key: 'admins', match: (p: string) => p.startsWith('/admins') },
] as const;

export function AdminLayout() {
  return (
    <AuthGate>
      <Shell />
    </AuthGate>
  );
}

function Shell() {
  const { t } = useTranslation();
  const location = useLocation();
  const mainRef = useRef<HTMLElement>(null);
  const prev = useRef(location.pathname);
  const [menuOpen, setMenuOpen] = useState(false);
  useEffect(() => {
    if (prev.current === location.pathname) return;
    prev.current = location.pathname;
    mainRef.current?.focus({ preventScroll: true });
    window.scrollTo(0, 0);
  }, [location.pathname]);

  return (
    <>
      <SkipLink />
      <div className="flex min-h-screen flex-wrap items-start bg-bg text-sm text-ink">
        <aside aria-label={t('nav.rail')} className="box-border flex flex-[1_1_100%] flex-col gap-4 bg-chrome px-3 py-4 text-chrome-ink md:sticky md:top-0 md:h-screen md:flex-[0_0_232px]">
          <div className="flex items-center gap-2.5 px-1">
            <span aria-hidden="true" className="inline-flex h-8 w-8 flex-none items-center justify-center rounded-[9px] bg-primary text-primary-fg">
              <Icon d={ICON.brand} size={17} strokeWidth={2} />
            </span>
            <span className="flex min-w-0 flex-1 flex-col">
              <span className="text-[15px] leading-5 font-bold tracking-[-0.01em] text-chrome-strong">{t('layout.product')}</span>
              <span className="truncate text-xs leading-4 text-chrome-muted">{t('layout.subtitle')}</span>
            </span>
            <button
              type="button"
              className="inline-flex h-9 w-9 flex-none items-center justify-center rounded-lg border-0 bg-transparent text-chrome-ink hover:bg-chrome-2 md:hidden"
              aria-expanded={menuOpen}
              aria-controls="rail-nav"
              aria-label={t('nav.menu')}
              onClick={() => setMenuOpen((o) => !o)}
            >
              <Icon d={ICON.menu} size={18} />
            </button>
          </div>
          <div id="rail-nav" className={cn('flex-1 flex-col gap-4', menuOpen ? 'flex' : 'hidden md:flex')}>
            <nav aria-label={t('nav.label')} className="flex flex-1 flex-col gap-0.5">
              {NAV.map((n) => {
                const active = n.match(location.pathname);
                return (
                  <NavLink
                    key={n.key}
                    to={n.to}
                    aria-current={active ? 'page' : undefined}
                    onClick={() => setMenuOpen(false)}
                    className={cn(
                      'flex h-[34px] items-center gap-2.5 rounded-lg px-2.5 font-medium text-chrome-ink hover:bg-chrome-2 hover:text-chrome-strong',
                      active && 'bg-chrome-2 text-chrome-strong shadow-[inset_0_0_0_1px_var(--chrome-border)]',
                    )}
                  >
                    <Icon d={ICON[n.key]} className={active ? 'text-chrome-strong' : 'text-chrome-muted'} />
                    <span className="truncate">{t(`nav.${n.key}`)}</span>
                  </NavLink>
                );
              })}
            </nav>
            <ProfileMenu />
          </div>
        </aside>
        <main
          id="main"
          ref={mainRef}
          tabIndex={-1}
          className="box-border flex min-w-0 flex-[999_1_560px] flex-col gap-[18px] px-4 pt-6 pb-12 outline-none md:px-8 md:pt-7"
        >
          <Outlet />
        </main>
      </div>
    </>
  );
}

/** User card at the bottom of the rail: who is signed in, language, theme, change password, sign out. */
function ProfileMenu() {
  const { t } = useTranslation();
  const me = usePlatformMe();
  const qc = useQueryClient();
  const toast = useToast();
  const [open, setOpen] = useState(false);
  const [pwd, setPwd] = useState(false);
  const [signingOut, setSigningOut] = useState(false);
  const name = me.data?.displayName ?? '…';
  const initials = name
    .split(/[\s.]+/)
    .filter(Boolean)
    .map((p) => p[0])
    .join('')
    .slice(0, 2)
    .toUpperCase();
  const signOut = async () => {
    if (signingOut) return;
    setSigningOut(true);
    try {
      await platformLogout();
      qc.removeQueries({ type: 'inactive' });
      await qc.resetQueries();
    } catch {
      setSigningOut(false);
      toast(t('profile.signOutFailed'), 'error');
    }
  };
  return (
    <div className="border-t border-chrome-2 pt-3">
      <Popover.Root open={open} onOpenChange={setOpen}>
        <Popover.Trigger asChild>
          <button
            type="button"
            aria-label={t('profile.label', { name })}
            className="flex h-[46px] w-full items-center gap-2.5 rounded-lg border-0 bg-chrome-2 px-2 text-left text-chrome-ink shadow-[0_0_0_1px_var(--chrome-border)] hover:text-chrome-strong"
          >
            <span aria-hidden="true" className="inline-flex h-7 w-7 flex-none items-center justify-center rounded-full bg-chrome-border text-xs font-semibold text-white">
              {initials}
            </span>
            <span className="flex min-w-0 flex-col">
              <span className="truncate font-semibold text-chrome-strong">{name}</span>
              <span className="truncate text-[11.5px] leading-[14px] text-chrome-muted">{t('profile.role')}</span>
            </span>
          </button>
        </Popover.Trigger>
        <Popover.Portal>
          <Popover.Content side="top" align="start" sideOffset={8} className="z-50 flex w-[280px] flex-col gap-3 rounded-xl border border-border bg-surface p-3 text-ink shadow-pop">
            <div data-testid="profile-menu">
              <div className="font-semibold">{name}</div>
              <div className="text-xs text-muted">{me.data?.email}</div>
              <div className="text-xs text-muted">{t('profile.scope')}</div>
            </div>
            <div className="h-px bg-border-subtle" />
            <LanguageSwitcher />
            <ThemeToggle />
            <div className="h-px bg-border-subtle" />
            <Button
              type="button"
              variant="secondary"
              size="sm"
              className="justify-start"
              onClick={() => {
                setOpen(false);
                setPwd(true);
              }}
            >
              <Icon d={ICON.key} className="text-muted" />
              {t('password.change')}
            </Button>
            <Button type="button" variant="secondary" size="sm" className="justify-start" aria-disabled={signingOut || undefined} onClick={() => void signOut()}>
              <Icon d={ICON.signOut} className="text-muted" />
              {signingOut ? t('profile.signingOut') : t('profile.signOut')}
            </Button>
          </Popover.Content>
        </Popover.Portal>
      </Popover.Root>
      {pwd && <ChangePasswordDialog onClose={() => setPwd(false)} />}
    </div>
  );
}

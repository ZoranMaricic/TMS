import { SkipLink, useHotkeys } from '@tms/ui';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Outlet, useLocation, useNavigate } from 'react-router';
import { useMe } from '@tms/api-client';
import { AuthGate } from '../components/AuthGate';
import { CommandPalette } from './CommandPalette';
import { SearchContext } from './searchContext';
import { Sidebar } from './Sidebar';

export function AppLayout() {
  const [searchOpen, setSearchOpen] = useState(false);
  const navigate = useNavigate();
  const location = useLocation();
  const { t } = useTranslation();
  const mainRef = useRef<HTMLElement>(null);
  const me = useMe();

  useHotkeys({
    'mod+k': () => setSearchOpen(true),
    '/': () => setSearchOpen(true),
    n: () => navigate('/sales/orders/new'),
  });

  // Move focus to main content on route change (screen readers announce the new page).
  const prevPath = useRef(location.pathname);
  useEffect(() => {
    if (prevPath.current === location.pathname) return; // initial mount (also under StrictMode)
    prevPath.current = location.pathname;
    mainRef.current?.focus({ preventScroll: true });
    window.scrollTo(0, 0);
  }, [location.pathname]);

  return (
    <AuthGate me={me}>
    <SearchContext.Provider value={{ open: () => setSearchOpen(true) }}>
      <SkipLink />
      <div className="flex min-h-screen flex-wrap items-start bg-bg text-sm text-ink">
        <Sidebar />
        <main
          id="main"
          ref={mainRef}
          tabIndex={-1}
          aria-label={t('layout.mainLabel')}
          className="box-border flex min-w-0 flex-[999_1_560px] flex-col gap-[18px] px-4 pt-6 pb-12 outline-none md:px-8 md:pt-7"
        >
          <Outlet />
        </main>
      </div>
      <CommandPalette open={searchOpen} onOpenChange={setSearchOpen} />
    </SearchContext.Provider>
    </AuthGate>
  );
}

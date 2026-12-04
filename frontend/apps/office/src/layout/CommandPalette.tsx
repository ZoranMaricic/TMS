import { useSearch, type SearchResult } from '@tms/api-client';
import { cn, Dialog, Kbd } from '@tms/ui';
import { useId, useMemo, useState, type KeyboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';

function hrefFor(r: SearchResult): string {
  switch (r.type) {
    case 'order':
      return `/orders/${r.title}`;
    case 'trip':
      return `/dispatch?trip=${r.title}`;
    case 'vehicle':
      return `/dispatch?resource=${r.title}`;
    case 'invoice':
      return `/finance/invoices/${r.title}`;
    case 'party':
      return '/sales';
  }
}

/** Ctrl+K / "/" global search. Results grouped by object type; ↑↓ to move, Enter to open. */
export function CommandPalette({ open, onOpenChange }: { open: boolean; onOpenChange: (o: boolean) => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [q, setQ] = useState('');
  const [active, setActive] = useState(0);
  const search = useSearch(q);
  const listId = useId();
  const flat = useMemo(() => (q.trim().length >= 2 ? (search.data?.groups.flatMap((g) => g.items) ?? []) : []), [search.data, q]);


  const setOpen = (o: boolean) => {
    if (!o) {
      setQ('');
      setActive(0);
    }
    onOpenChange(o);
  };

  const go = (r: SearchResult) => {
    setOpen(false);
    navigate(hrefFor(r));
  };

  const onKey = (e: KeyboardEvent) => {
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setActive((a) => Math.min(a + 1, flat.length - 1));
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setActive((a) => Math.max(a - 1, 0));
    } else if (e.key === 'Enter' && flat[active]) {
      e.preventDefault();
      go(flat[active]);
    }
  };

  const offsets = (search.data?.groups ?? []).reduce<number[]>((acc, _g, i, all) => [...acc, i === 0 ? 0 : acc[i - 1]! + all[i - 1]!.items.length], []);
  return (
    <Dialog open={open} onOpenChange={setOpen} title={t('search.title')} hideTitle className="p-0">
      <div className="flex items-center gap-2 border-b border-border px-4">
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true" className="text-muted">
          <circle cx="11" cy="11" r="7" />
          <path d="M20 20l-4-4" />
        </svg>
        <input
          autoFocus
          role="combobox"
          aria-expanded={flat.length > 0}
          aria-controls={listId}
          aria-activedescendant={flat[active] ? `${listId}-${active}` : undefined}
          aria-label={t('search.label')}
          placeholder={t('search.placeholder')}
          value={q}
          onChange={(e) => {
            setQ(e.target.value);
            setActive(0);
          }}
          onKeyDown={onKey}
          className="h-12 flex-1 border-0 bg-transparent font-[inherit] text-[15px] outline-none"
        />
        <Kbd>Esc</Kbd>
      </div>
      <div className="max-h-[50vh] overflow-auto p-2">
        {q.trim().length < 2 ? (
          <p className="m-0 px-2 py-3 text-[13px] text-muted">{t('search.hint')}</p>
        ) : search.isPending ? (
          <p className="m-0 px-2 py-3 text-[13px] text-muted" role="status">
            {t('search.searching')}
          </p>
        ) : flat.length === 0 ? (
          <p className="m-0 px-2 py-3 text-[13px] text-muted" role="status">
            {t('search.noResults', { q })}
          </p>
        ) : (
          <ul id={listId} role="listbox" aria-label={t('search.results')} className="m-0 list-none p-0">
            {search.data!.groups.map((g, gi) => (
              <li key={g.type} role="presentation">
                <div className="px-2 pt-2 pb-1 text-xs font-semibold tracking-[.04em] text-muted uppercase" role="presentation">
                  {t(`search.types.${g.type}`)}
                </div>
                <ul role="group" aria-label={t(`search.types.${g.type}`)} className="m-0 list-none p-0">
                  {g.items.map((r, ii) => {
                    const i = offsets[gi]! + ii;
                    return (
                      <li
                        key={r.id}
                        id={`${listId}-${i}`}
                        role="option"
                        aria-selected={i === active}
                        onMouseEnter={() => setActive(i)}
                        onClick={() => go(r)}
                        className={cn('flex cursor-pointer items-baseline justify-between gap-3 rounded-lg px-2 py-2', i === active && 'bg-primary-soft')}
                      >
                        <span className="font-semibold">{r.title}</span>
                        <span className="truncate text-[13px] text-muted">{r.subtitle}</span>
                      </li>
                    );
                  })}
                </ul>
              </li>
            ))}
          </ul>
        )}
      </div>
    </Dialog>
  );
}

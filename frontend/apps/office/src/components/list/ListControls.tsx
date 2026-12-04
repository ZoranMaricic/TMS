import {
  errorProps,
  useDeleteView,
  useSaveView,
  useSavedViews,
  useUpdateView,
  type ListViewState,
  type SavedView,
  type ViewScreen,
} from '@tms/api-client';
import { Button, cn, Dialog, Field, Input, useToast } from '@tms/ui';
import { DropdownMenu, Popover } from 'radix-ui';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { Column } from './ListTable';
import { toolbarButton, type ColumnPrefs } from '../../lib/listPrefs';

const IconSvg = ({ d }: { d: string }) => (
  <svg aria-hidden="true" width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" className="flex-none text-muted">
    <path d={d} />
  </svg>
);

// ---------------------------------------------------------------- column chooser
export function ColumnChooser<T>({
  all,
  prefs,
  defaults,
  onChange,
}: {
  all: Column<T>[];
  prefs: ColumnPrefs;
  defaults: string[];
  onChange: (p: ColumnPrefs) => void;
}) {
  const { t } = useTranslation();
  const ordered = [...prefs.columns.map((id) => all.find((c) => c.id === id)).filter((c): c is Column<T> => !!c), ...all.filter((c) => !prefs.columns.includes(c.id))];
  const visible = new Set(prefs.columns);
  const toggle = (id: string) => onChange({ ...prefs, columns: visible.has(id) ? prefs.columns.filter((c) => c !== id) : ordered.filter((c) => c.id === id || visible.has(c.id)).map((c) => c.id) });
  const move = (id: string, delta: number) => {
    const cols = [...prefs.columns];
    const i = cols.indexOf(id);
    const j = i + delta;
    if (i < 0 || j < 0 || j >= cols.length) return;
    [cols[i], cols[j]] = [cols[j]!, cols[i]!];
    onChange({ ...prefs, columns: cols });
  };
  return (
    <Popover.Root>
      <Popover.Trigger asChild>
        <button type="button" className={toolbarButton} data-testid="columns-button">
          <IconSvg d="M4 4h16v16H4zM9.5 4v16M14.5 4v16" />
          {t('list.columns')} <span className="tabular font-normal text-muted">{prefs.columns.length}</span>
        </button>
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Content align="end" sideOffset={6} aria-label={t('list.columnsTitle')} className="z-50 flex max-h-[70vh] w-[320px] flex-col overflow-y-auto rounded-xl bg-surface p-1.5 text-ink shadow-pop">
          <div className="label-caps px-2.5 pt-2 pb-1 text-[11px]">{t('list.columnsTitle')}</div>
          <ul className="m-0 list-none p-0">
            {ordered.map((c) => {
              const on = visible.has(c.id);
              const pos = prefs.columns.indexOf(c.id);
              return (
                <li key={c.id} className="flex items-center gap-1 rounded-lg px-2.5 hover:bg-surface-2">
                  <label className="flex min-h-9 flex-1 items-center gap-2.5 text-[13.5px]">
                    <input type="checkbox" className="h-4 w-4 accent-primary" checked={on} disabled={c.required} onChange={() => toggle(c.id)} />
                    {c.label}
                  </label>
                  {on && (
                    <>
                      <button
                        type="button"
                        className="inline-flex h-7 w-7 items-center justify-center rounded-md border-0 bg-transparent text-muted hover:bg-surface hover:text-ink disabled:opacity-40"
                        aria-label={t('list.moveUp', { name: c.label })}
                        disabled={pos <= 0}
                        onClick={() => move(c.id, -1)}
                      >
                        ↑
                      </button>
                      <button
                        type="button"
                        className="inline-flex h-7 w-7 items-center justify-center rounded-md border-0 bg-transparent text-muted hover:bg-surface hover:text-ink disabled:opacity-40"
                        aria-label={t('list.moveDown', { name: c.label })}
                        disabled={pos === prefs.columns.length - 1}
                        onClick={() => move(c.id, 1)}
                      >
                        ↓
                      </button>
                    </>
                  )}
                </li>
              );
            })}
          </ul>
          <div className="mt-1 flex items-center justify-between border-t border-border-subtle px-2.5 pt-2 pb-1.5">
            <span className="text-xs text-muted">{t('list.resizeHint')}</span>
            <button type="button" className="border-0 bg-transparent p-0 text-[13px] font-semibold text-link" onClick={() => onChange({ columns: defaults, widths: {} })}>
              {t('list.reset')}
            </button>
          </div>
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  );
}

// ---------------------------------------------------------------- saved views menu
export function ViewsMenu({
  screen,
  activeId,
  current,
  onApply,
  onReset,
}: {
  screen: ViewScreen;
  activeId: string | null;
  current: ListViewState;
  onApply: (v: SavedView) => void;
  onReset: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const views = useSavedViews(screen);
  const update = useUpdateView(screen);
  const remove = useDeleteView(screen);
  const [saving, setSaving] = useState(false);
  const items = views.data?.items ?? [];
  const active = items.find((v) => v.id === activeId) ?? null;
  const mine = items.filter((v) => v.mine);
  const team = items.filter((v) => !v.mine);
  const label = active?.name ?? t('list.views.default');

  const item = 'flex min-h-8 w-full cursor-pointer items-center gap-2.5 rounded-[7px] px-2.5 text-left text-[13.5px] outline-none data-[highlighted]:bg-surface-2';
  const radio = (v: SavedView) => (
    <DropdownMenu.RadioItem key={v.id} value={v.id} className={item} data-testid="view-item">
      <span className="w-4 text-primary" aria-hidden="true">
        {v.id === activeId ? '✓' : ''}
      </span>
      <span className="flex-1 truncate">{v.name}</span>
      {v.shared && <span className="text-xs text-muted">{v.mine ? t('list.views.sharedMine') : v.owner?.name}</span>}
    </DropdownMenu.RadioItem>
  );

  return (
    <>
      <DropdownMenu.Root>
        <DropdownMenu.Trigger asChild>
          <button type="button" className={cn(toolbarButton, 'max-w-[300px]')} data-testid="views-button">
            <IconSvg d="M12 3l9 5-9 5-9-5zM3 13l9 5 9-5" />
            <span className="font-normal text-muted">{t('list.views.label')}</span>
            <span className="truncate font-semibold">{label}</span>
            <span aria-hidden="true" className="text-muted">
              ▾
            </span>
          </button>
        </DropdownMenu.Trigger>
        <DropdownMenu.Portal>
          <DropdownMenu.Content align="end" sideOffset={6} className="z-50 w-[288px] rounded-xl bg-surface p-1.5 text-ink shadow-pop">
            <DropdownMenu.RadioGroup
              value={activeId ?? 'default'}
              onValueChange={(id) => {
                if (id === 'default') onReset();
                else {
                  const v = items.find((x) => x.id === id);
                  if (v) onApply(v);
                }
              }}
            >
              <DropdownMenu.Label className="label-caps px-2.5 pt-2 pb-1 text-[11px]">{t('list.views.title')}</DropdownMenu.Label>
              <DropdownMenu.RadioItem value="default" className={item}>
                <span className="w-4 text-primary" aria-hidden="true">
                  {activeId ? '' : '✓'}
                </span>
                {t('list.views.default')}
              </DropdownMenu.RadioItem>
              {mine.length > 0 && (
                <>
                  <DropdownMenu.Separator className="mx-2 my-1 h-px bg-border-subtle" />
                  <DropdownMenu.Label className="label-caps px-2.5 pt-1.5 pb-1 text-[11px]">{t('list.views.mine')}</DropdownMenu.Label>
                  {mine.map(radio)}
                </>
              )}
              {team.length > 0 && (
                <>
                  <DropdownMenu.Separator className="mx-2 my-1 h-px bg-border-subtle" />
                  <DropdownMenu.Label className="label-caps px-2.5 pt-1.5 pb-1 text-[11px]">{t('list.views.team')}</DropdownMenu.Label>
                  {team.map(radio)}
                </>
              )}
            </DropdownMenu.RadioGroup>
            <DropdownMenu.Separator className="mx-2 my-1 h-px bg-border-subtle" />
            <DropdownMenu.Item className={item} onSelect={() => setSaving(true)}>
              {t('list.views.saveCurrent')}
            </DropdownMenu.Item>
            {active?.mine && (
              <>
                <DropdownMenu.Item
                  className={item}
                  onSelect={() =>
                    update.mutate(
                      { id: active.id, name: active.name, shared: active.shared, state: current, version: active.version },
                      { onSuccess: () => toast(t('list.views.updated', { name: active.name })), onError: (e) => toast(t(`common:errors.${errorProps(e).code ?? 'unknown'}`)) },
                    )
                  }
                >
                  {t('list.views.update', { name: active.name })}
                </DropdownMenu.Item>
                <DropdownMenu.Item
                  className={cn(item, 'text-danger-ink')}
                  onSelect={() =>
                    remove.mutate(active.id, {
                      onSuccess: () => {
                        onReset();
                        toast(t('list.views.deleted', { name: active.name }));
                      },
                    })
                  }
                >
                  {t('list.views.delete', { name: active.name })}
                </DropdownMenu.Item>
              </>
            )}
          </DropdownMenu.Content>
        </DropdownMenu.Portal>
      </DropdownMenu.Root>
      <SaveViewDialog screen={screen} open={saving} onOpenChange={setSaving} state={current} local={views.data?.source === 'local'} onSaved={onApply} />
    </>
  );
}

function SaveViewDialog({
  screen,
  open,
  onOpenChange,
  state,
  local,
  onSaved,
}: {
  screen: ViewScreen;
  open: boolean;
  onOpenChange: (o: boolean) => void;
  state: ListViewState;
  local: boolean;
  onSaved: (v: SavedView) => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const save = useSaveView(screen);
  const [name, setName] = useState('');
  const [shared, setShared] = useState(false);
  const [error, setError] = useState<string | undefined>();
  const submit = () => {
    if (!name.trim()) {
      setError(t('list.views.nameRequired'));
      return;
    }
    save.mutate(
      { name: name.trim(), shared: shared && !local, state },
      {
        onSuccess: (v) => {
          toast(t('list.views.saved', { name: v.name }));
          onSaved(v);
          onOpenChange(false);
          setName('');
          setShared(false);
          setError(undefined);
        },
        onError: (e) => {
          const p = errorProps(e);
          setError(t(`common:errors.${p.code ?? 'unknown'}`, { ...p.params, defaultValue: t('common:errors.unknown') }));
        },
      },
    );
  };
  return (
    <Dialog open={open} onOpenChange={onOpenChange} title={t('list.views.saveTitle')} description={t('list.views.saveHint')}>
      <form
        className="mt-4 flex flex-col gap-4"
        onSubmit={(e) => {
          e.preventDefault();
          submit();
        }}
      >
        <Field label={t('list.views.name')} error={error}>
          {(p) => <Input {...p} value={name} onChange={(e) => setName(e.target.value)} autoFocus maxLength={60} />}
        </Field>
        <label className={cn('flex items-start gap-2.5 text-[13.5px]', local && 'text-muted')}>
          <input type="checkbox" className="mt-0.5 h-4 w-4 accent-primary" checked={shared && !local} disabled={local} onChange={(e) => setShared(e.target.checked)} aria-describedby="share-hint" />
          <span>
            {t('list.views.share')}
            <span id="share-hint" className="block text-xs text-muted">
              {local ? t('list.views.shareUnavailable') : t('list.views.shareHint')}
            </span>
          </span>
        </label>
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={() => onOpenChange(false)}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" aria-disabled={save.isPending}>
            {t('list.views.save')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

// ---------------------------------------------------------------- small toolbar helpers
export function Tabs<K extends string>({ label, value, items, onChange }: { label: string; value: K; items: { key: K; label: string; count?: number }[]; onChange: (k: K) => void }) {
  return (
    <div role="group" aria-label={label} className="flex flex-wrap gap-6 border-b border-border" data-testid="quick-views">
      {items.map((it) => {
        const on = it.key === value;
        return (
          <button
            key={it.key}
            type="button"
            aria-pressed={on}
            onClick={() => onChange(it.key)}
            className={cn(
              'relative inline-flex h-10 items-center gap-[7px] border-0 bg-transparent px-0.5 font-medium',
              on ? 'font-semibold text-ink after:absolute after:right-0 after:-bottom-px after:left-0 after:h-0.5 after:rounded after:bg-primary' : 'text-muted hover:text-ink',
            )}
          >
            {it.label}
            {it.count !== undefined && (
              <span className={cn('tabular rounded-[9px] px-[7px] text-xs leading-[18px] font-semibold', on ? 'bg-primary-soft text-primary-ink' : 'bg-surface-2 text-muted')}>{it.count}</span>
            )}
          </button>
        );
      })}
    </div>
  );
}

export function SelectField({ id, label, value, onChange, children, className }: { id: string; label: string; value: string; onChange: (v: string) => void; children: ReactNode; className?: string }) {
  return (
    <span className={className}>
      <label htmlFor={id} className="sr-only">
        {label}
      </label>
      <select id={id} value={value} onChange={(e) => onChange(e.target.value)} className="h-9 rounded-lg border border-input bg-surface px-3 text-sm text-ink">
        {children}
      </select>
    </span>
  );
}


import {
  errorProps,
  useAssignees,
  useBulkChangeOwner,
  useMe,
  useOrderList,
  workToday,
  type ListViewState,
  type OrderListItem,
  type OrderListQuery,
  type SavedView,
} from '@tms/api-client';
import { Button, cn, Dialog, Drawer, Kbd, Pill, useToast } from '@tms/ui';
import { Popover } from 'radix-ui';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useSearchParams } from 'react-router';
import { ColumnChooser, SelectField, Tabs, ViewsMenu } from '../components/list/ListControls';
import { downloadCsv, toolbarButton, useColumnPrefs } from '../lib/listPrefs';
import { ListTable, type Column, type Selection } from '../components/list/ListTable';
import { QueryState } from '../components/QueryState';
import { Icon } from '../components/Icon';
import { ICON } from '../lib/icons';
import { currentPhase, orderHref, orderTone, PHASES, phaseSteps, urgencyText } from '../lib/status';
import { useFormat } from '../lib/useFormat';
import { useMessage } from '../lib/useMessage';

type Quick = 'all' | 'problem' | 'planning' | 'progress' | 'done';
const QUICK: Record<Quick, (o: OrderListItem) => boolean> = {
  all: () => true,
  problem: (o) => !!o.problem,
  planning: (o) => o.status === 'draft' || (o.status === 'active' && (o.toCashState === 'started' || o.tripNumbers.length === 0)),
  progress: (o) => o.status === 'active',
  done: (o) => o.status === 'completed',
};
const ADV = ['status', 'clientId', 'ownerId', 'transportMode', 'realization', 'invoicing', 'payment'] as const;
type Adv = (typeof ADV)[number];
type Period = 'all' | 'today' | 'week' | 'month' | 'lastMonth';
const DEFAULT_COLUMNS = ['order', 'route', 'dates', 'status', 'execution', 'problem', 'sales'];

function periodRange(p: Period): { from?: string; to?: string } {
  if (p === 'all') return {};
  const today = workToday();
  const d = new Date(`${today}T12:00:00Z`);
  const iso = (x: Date) => x.toISOString().slice(0, 10);
  if (p === 'today') return { from: today, to: today };
  if (p === 'week') {
    const dow = (d.getUTCDay() + 6) % 7;
    const start = new Date(d.getTime() - dow * 86_400_000);
    return { from: iso(start), to: iso(new Date(start.getTime() + 6 * 86_400_000)) };
  }
  const y = d.getUTCFullYear();
  const m = d.getUTCMonth() - (p === 'lastMonth' ? 1 : 0);
  return { from: iso(new Date(Date.UTC(y, m, 1, 12))), to: iso(new Date(Date.UTC(y, m + 1, 0, 12))) };
}

function Steps({ o }: { o: OrderListItem }) {
  const { t } = useTranslation();
  const done = phaseSteps(o.toCashState);
  const phase = currentPhase(o.toCashState);
  if (!o.toCashState || phase === 'cancelled') return null;
  return (
    <div className="mt-1.5 flex gap-[3px]" role="img" aria-label={t('orders.phaseAria', { phase: t(`orders.phase.${phase}`), done, total: PHASES.length })}>
      {PHASES.map((p, i) => (
        <span key={p} className={cn('h-1 w-[18px] rounded-sm', i < done ? (done === PHASES.length ? 'bg-status-done' : 'bg-status-progress') : 'bg-status-empty')} />
      ))}
    </div>
  );
}

function useColumns(): Column<OrderListItem>[] {
  const { t } = useTranslation();
  const f = useFormat();
  const msg = useMessage();
  const when = (iso: string | null) => (iso ? f.dateTime(iso) : '—');
  const countries = (o: OrderListItem) => (o.originCountry && o.destinationCountry ? `${o.originCountry} → ${o.destinationCountry}` : null);
  return [
    {
      id: 'order',
      label: t('orders.cols.order'),
      width: 170,
      required: true,
      render: (o) => (
        <>
          <span className="id-mono block text-ink">{o.number}</span>
          <span className="block truncate text-[13px] text-muted">{o.client.name}</span>
        </>
      ),
      csv: (o) => `${o.number} · ${o.client.name}`,
    },
    {
      id: 'route',
      label: t('orders.cols.route'),
      width: 180,
      render: (o) => (
        <>
          <div className="truncate font-medium">{o.route.length ? `${o.route[0]} → ${o.route.at(-1)}` : '—'}</div>
          <div className="tabular truncate text-[12.5px] text-muted">
            {[countries(o), o.route.length > 2 ? t('orders.via', { places: o.route.slice(1, -1).join(', ') }) : null, o.distanceKm !== null ? `${f.number(o.distanceKm)} km` : null].filter(Boolean).join(' · ') || ' '}
          </div>
        </>
      ),
      csv: (o) => o.route.join(' → '),
    },
    {
      id: 'dates',
      label: t('orders.cols.dates'),
      width: 140,
      render: (o) => (
        <div className="tabular whitespace-nowrap">
          <div>{when(o.loadingFrom)}</div>
          <div className="text-[13px] text-muted">→ {when(o.unloadingTo)}</div>
        </div>
      ),
      csv: (o) => `${when(o.loadingFrom)} → ${when(o.unloadingTo)}`,
    },
    {
      id: 'status',
      label: t('orders.cols.status'),
      width: 130,
      render: (o) => (
        <>
          <Pill tone={orderTone[o.status]} strike={o.status === 'cancelled'}>
            {t(`orders.status.${o.status}`)}
          </Pill>
          <Steps o={o} />
        </>
      ),
      csv: (o) => t(`orders.status.${o.status}`),
    },
    {
      id: 'execution',
      label: t('orders.cols.execution'),
      width: 150,
      needsEnriched: true,
      render: (o) => (
        <>
          <div className="truncate">
            {o.tripNumbers.length ? (
              o.tripNumbers.map((n) => (
                <Link key={n} to={`/trips?trip=${n}`} className="id-mono mr-1.5 text-ink hover:text-link">
                  {n}
                </Link>
              ))
            ) : (
              <span className="text-muted">{o.status === 'draft' ? t('orders.notHandedOver') : t('orders.notPlanned')}</span>
            )}
          </div>
          <div className="truncate text-[12.5px] text-muted">{o.documents ? t('orders.documents', { done: o.documents.done, total: o.documents.total }) : ' '}</div>
        </>
      ),
      csv: (o) => [o.tripNumbers.join(' '), o.documents ? `${o.documents.done}/${o.documents.total}` : ''].filter(Boolean).join(' · '),
    },
    {
      id: 'problem',
      label: t('orders.cols.problem'),
      width: 220,
      needsEnriched: true,
      render: (o) =>
        o.problem ? (
          <div className={cn('flex items-start gap-1.5 text-[13.5px] leading-[18px] font-semibold', urgencyText[o.problemUrgency ?? 'watch'])}>
            <Icon d="M12 9v4M12 17h.01M10.3 3.9 1.8 18a2 2 0 0 0 1.7 3h17a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z" size={14} strokeWidth={2.2} className="mt-0.5" />
            <span>
              <span className="sr-only">{t(`overview.urgency.${o.problemUrgency ?? 'watch'}`)}: </span>
              {msg(o.problem, 'work', 'title')}
            </span>
          </div>
        ) : (
          <span className="text-faint" aria-label={t('orders.noProblem')}>
            —
          </span>
        ),
      csv: (o) => (o.problem ? msg(o.problem, 'work', 'title') : ''),
    },
    {
      id: 'owner',
      label: t('orders.cols.owner'),
      width: 150,
      needsEnriched: true,
      render: (o) => <span className="truncate">{o.owner?.name ?? '—'}</span>,
      csv: (o) => o.owner?.name ?? '',
    },
    {
      id: 'mode',
      label: t('orders.cols.mode'),
      width: 150,
      needsEnriched: true,
      render: (o) => (
        <>
          <div>{o.transportMode ? t(`orders.mode.${o.transportMode}`) : '—'}</div>
          <div className="text-[12.5px] text-muted">{o.realization ? t(`orders.realization.${o.realization}`) : ' '}</div>
        </>
      ),
      csv: (o) => [o.transportMode && t(`orders.mode.${o.transportMode}`), o.realization && t(`orders.realization.${o.realization}`)].filter(Boolean).join(' · '),
    },
    {
      id: 'billing',
      label: t('orders.cols.billing'),
      width: 170,
      needsEnriched: true,
      render: (o) => (
        <>
          <div>{o.invoicing ? t(`orders.invoicing.${o.invoicing}`) : '—'}</div>
          <div className={cn('text-[12.5px]', o.payment === 'overdue' ? 'font-semibold text-danger-ink' : 'text-muted')}>{o.payment ? t(`orders.payment.${o.payment}`) : ' '}</div>
        </>
      ),
      csv: (o) => [o.invoicing && t(`orders.invoicing.${o.invoicing}`), o.payment && t(`orders.payment.${o.payment}`)].filter(Boolean).join(' · '),
    },
    {
      id: 'cargo',
      label: t('orders.cols.cargo'),
      width: 130,
      render: (o) => (
        <span className="tabular">
          {t('orders.pallets', { count: o.pallets })}
          {o.massKg !== null && <span className="block text-[12.5px] text-muted">{f.number(o.massKg)} kg</span>}
        </span>
      ),
      csv: (o) => `${o.pallets}; ${o.massKg ?? ''}`,
    },
    {
      id: 'created',
      label: t('orders.cols.created'),
      width: 140,
      render: (o) => <span className="tabular">{f.date(o.createdAt)}</span>,
      csv: (o) => f.date(o.createdAt),
    },
    {
      id: 'sales',
      label: t('orders.cols.sales'),
      width: 100,
      align: 'right',
      render: (o) => <span className="tabular font-semibold whitespace-nowrap">{Number(o.sales.amount) ? f.money(o.sales, 0) : '—'}</span>,
      csv: (o) => o.sales.amount,
    },
  ];
}

function OrderDrawer({ order, onClose }: { order: OrderListItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const f = useFormat();
  const msg = useMessage();
  const o = order;
  const done = o ? phaseSteps(o.toCashState) : 0;
  const phase = o ? currentPhase(o.toCashState) : 'plan';
  return (
    <Drawer
      open={!!o}
      onOpenChange={(open) => !open && onClose()}
      title={o ? t('orders.drawer.title', { number: o.number }) : ''}
      testId="order-drawer"
      header={
        o && (
          <div className="flex flex-col gap-1">
            <div className="flex items-center gap-2.5">
              <span className="id-mono text-[15px]">{o.number}</span>
              <Pill tone={orderTone[o.status]} strike={o.status === 'cancelled'}>
                {t(`orders.status.${o.status}`)}
              </Pill>
            </div>
            <div className="text-lg leading-6 font-semibold tracking-[-0.01em]">{o.route.join(' → ') || '—'}</div>
            <div className="text-[13.5px] text-muted">
              {[o.client.name, o.originCountry && o.destinationCountry ? `${o.originCountry} → ${o.destinationCountry}` : null, o.distanceKm !== null ? `${f.number(o.distanceKm)} km` : null].filter(Boolean).join(' · ')}
            </div>
          </div>
        )
      }
      footer={
        o && (
          <>
            <Button asChild>
              <Link to={orderHref(o)}>{t('orders.drawer.openOrder')}</Link>
            </Button>
            {o.tripNumbers[0] && (
              <Button asChild variant="secondary">
                <Link to={`/trips?trip=${o.tripNumbers[0]}`}>{t('orders.drawer.openTrip', { trip: o.tripNumbers[0] })}</Link>
              </Button>
            )}
          </>
        )
      }
    >
      {o && (
        <>
          {o.toCashState && phase !== 'cancelled' && (
            <div className="flex gap-1.5" role="list" aria-label={t('orders.phaseAria', { phase: t(`orders.phase.${phase}`), done, total: PHASES.length })}>
              {PHASES.map((p, i) => (
                <div key={p} role="listitem" className="flex min-w-0 flex-1 flex-col gap-1.5">
                  <b aria-hidden="true" className={cn('block h-1 rounded-sm', i < done ? (done === PHASES.length ? 'bg-status-done' : 'bg-status-progress') : 'bg-status-empty')} />
                  <span className={cn('text-xs', p === phase ? 'font-semibold text-ink' : 'font-medium text-muted')}>
                    {t(`orders.phase.${p}`)}
                    <span className="sr-only">: {i < done ? t('orders.phaseDone') : p === phase ? t('orders.phaseCurrent') : t('orders.phaseTodo')}</span>
                  </span>
                </div>
              ))}
            </div>
          )}
          {o.problem ? (
            <div className={cn('flex flex-col gap-1 rounded-[10px] px-4 py-3.5', o.problemUrgency === 'urgent' ? 'bg-danger-soft' : o.problemUrgency === 'today' ? 'bg-warn-soft' : 'bg-surface-2')}>
              <div className={cn('font-semibold', urgencyText[o.problemUrgency ?? 'watch'])}>{msg(o.problem, 'work', 'title')}</div>
              <div className="text-[13.5px] text-ink-2">{msg(o.problem, 'work', 'detail')}</div>
            </div>
          ) : (
            <div className="rounded-[10px] bg-surface-sunken px-4 py-3 text-[13.5px] text-ink-2">
              <b className="text-ink">{t('orders.drawer.next')}</b> {t(`orders.nextStep.${phase}`)}
            </div>
          )}
          <section className="flex flex-col gap-2.5">
            <h3 className="label-caps m-0">{t('orders.drawer.route')}</h3>
            <div className="grid grid-cols-[16px_minmax(0,1fr)] gap-x-3 gap-y-1">
              <span aria-hidden="true" className="mt-[5px] h-2.5 w-2.5 rounded-full border-2 border-ink" />
              <div>
                <div className="font-semibold">{t('orders.drawer.loading', { place: o.route[0] ?? '—' })}</div>
                <div className="text-[13.5px] text-muted">{o.loadingFrom ? f.dateTime(o.loadingFrom) : '—'}</div>
              </div>
              <span aria-hidden="true" className="ml-1 h-[18px] w-0.5 bg-border" />
              <span />
              <span aria-hidden="true" className="mt-[5px] h-2.5 w-2.5 rounded-full bg-ink" />
              <div>
                <div className="font-semibold">{t('orders.drawer.unloading', { place: o.route.at(-1) ?? '—' })}</div>
                <div className="text-[13.5px] text-muted">{o.unloadingTo ? f.dateTime(o.unloadingTo) : '—'}</div>
              </div>
            </div>
          </section>
          <section className="flex flex-col gap-2.5">
            <h3 className="label-caps m-0">{t('orders.drawer.execution')}</h3>
            <dl className="m-0 grid grid-cols-[120px_minmax(0,1fr)] gap-x-3 gap-y-2 text-[13.5px]">
              <dt className="text-muted">{t('orders.drawer.trips')}</dt>
              <dd className="id-mono m-0">{o.tripNumbers.join(', ') || '—'}</dd>
              <dt className="text-muted">{t('orders.drawer.owner')}</dt>
              <dd className="m-0">{o.owner?.name ?? '—'}</dd>
              <dt className="text-muted">{t('orders.drawer.phase')}</dt>
              <dd className="m-0">{t(`orders.phase.${phase}`)}</dd>
              <dt className="text-muted">{t('orders.drawer.documents')}</dt>
              <dd className="tabular m-0">{o.documents ? `${o.documents.done}/${o.documents.total}` : '—'}</dd>
            </dl>
          </section>
          <section className="flex flex-col gap-2.5">
            <h3 className="label-caps m-0">{t('orders.drawer.cargo')}</h3>
            <dl className="m-0 grid grid-cols-[120px_minmax(0,1fr)] gap-x-3 gap-y-2 text-[13.5px]">
              <dt className="text-muted">{t('orders.drawer.pallets')}</dt>
              <dd className="tabular m-0">{t('orders.pallets', { count: o.pallets })}</dd>
              <dt className="text-muted">{t('orders.drawer.weight')}</dt>
              <dd className="tabular m-0">{o.massKg !== null ? `${f.number(o.massKg)} kg` : t('orders.unknown')}</dd>
            </dl>
          </section>
          <section className="flex flex-col gap-2.5">
            <h3 className="label-caps m-0">{t('orders.drawer.sales')}</h3>
            <div className="flex justify-between gap-3 border-t border-border pt-2.5 font-semibold">
              <span>{t('orders.drawer.total')}</span>
              <span className="tabular">{Number(o.sales.amount) ? f.money(o.sales) : t('orders.noPrice')}</span>
            </div>
            {o.invoicing && (
              <div className="text-[13px] text-muted">
                {t(`orders.invoicing.${o.invoicing}`)}
                {o.payment && ` · ${t(`orders.payment.${o.payment}`)}`}
              </div>
            )}
          </section>
        </>
      )}
    </Drawer>
  );
}

function ChangeOwnerDialog({ ids, open, onOpenChange, onDone }: { ids: string[]; open: boolean; onOpenChange: (o: boolean) => void; onDone: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const people = useAssignees(open);
  const change = useBulkChangeOwner();
  const [owner, setOwner] = useState('');
  const [error, setError] = useState<string | null>(null);
  return (
    <Dialog open={open} onOpenChange={onOpenChange} title={t('orders.bulk.ownerTitle', { count: ids.length })} description={t('orders.bulk.ownerHint')}>
      <form
        className="mt-4 flex flex-col gap-4"
        onSubmit={(e) => {
          e.preventDefault();
          if (!owner) return setError(t('orders.bulk.ownerRequired'));
          change.mutate(
            { orderIds: ids, ownerUserId: owner },
            {
              onSuccess: (r) => {
                toast(r.failed.length ? t('orders.bulk.ownerPartial', { updated: r.updated, failed: r.failed.length }) : t('orders.bulk.ownerDone', { count: r.updated }), r.failed.length ? 'info' : 'success');
                onDone();
                onOpenChange(false);
              },
              onError: (err) => setError(t(`common:errors.${errorProps(err).code ?? 'unknown'}`, { defaultValue: t('common:errors.unknown') })),
            },
          );
        }}
      >
        <div className="flex flex-col gap-1.5 text-[13px] font-medium">
          <label htmlFor="bulk-owner">{t('orders.cols.owner')}</label>
          <select
            id="bulk-owner"
            value={owner}
            onChange={(e) => {
              setOwner(e.target.value);
              setError(null);
            }}
            aria-invalid={error ? true : undefined}
            aria-describedby={error ? 'bulk-owner-err' : undefined}
            className="h-9 rounded-lg border border-input bg-surface px-3 text-sm"
          >
            <option value="">{t('orders.bulk.choose')}</option>
            {people.data?.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
          {error && (
            <span id="bulk-owner-err" role="alert" className="text-danger-ink">
              {error}
            </span>
          )}
        </div>
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={() => onOpenChange(false)}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" aria-disabled={change.isPending}>
            {t('orders.bulk.apply')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

export function OrdersPage() {
  const { t } = useTranslation();
  const f = useFormat();
  const me = useMe();
  const [params, setParams] = useSearchParams();
  const quick = (params.get('quick') as Quick | null) ?? 'all';
  const viewId = params.get('view');
  const [search, setSearch] = useState(params.get('q') ?? '');
  const [period, setPeriod] = useState<Period>('all');
  const [dateField, setDateField] = useState<NonNullable<OrderListQuery['dateField']>>('loading');
  const [adv, setAdv] = useState<Partial<Record<Adv, string>>>({});
  const [openId, setOpenId] = useState<string | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [ownerOpen, setOwnerOpen] = useState(false);
  const all = useColumns();
  const [prefs, setPrefs] = useColumnPrefs('orders', DEFAULT_COLUMNS);

  const query: OrderListQuery = useMemo(() => ({ search: search.trim() || undefined, dateField, ...periodRange(period), ...adv }) as OrderListQuery, [search, period, dateField, adv]);
  const list = useOrderList(query);
  const enriched = list.data?.enriched ?? true;
  const items = list.data?.items ?? [];
  const rows = items.filter(QUICK[quick]);
  const columns = prefs.columns.map((id) => all.find((c) => c.id === id)).filter((c): c is Column<OrderListItem> => !!c && (enriched || !c.needsEnriched));
  const chooserColumns = all.filter((c) => enriched || !c.needsEnriched);
  const open = items.find((o) => o.id === openId) ?? null;
  const canBulkOwner = !!me.data?.permissions.includes('orders.assign');
  const clients = [...new Map(items.map((o) => [o.client.id, o.client.name])).entries()].sort((a, b) => a[1].localeCompare(b[1]));
  const owners = [...new Map(items.filter((o) => o.owner).map((o) => [o.owner!.id, o.owner!.name])).entries()];
  const advCount = Object.values(adv).filter(Boolean).length;
  const sum = rows.filter((o) => o.status !== 'cancelled').reduce((s, o) => s + Number(o.sales.amount), 0);
  const currency = rows[0]?.sales.currency ?? 'EUR';

  const setQuick = (q: Quick) =>
    setParams((p) => {
      const n = new URLSearchParams(p);
      if (q === 'all') n.delete('quick');
      else n.set('quick', q);
      return n;
    });
  const current: ListViewState = { quick, search, filters: { ...(adv as Record<string, string>), period, dateField }, columns: prefs.columns, widths: prefs.widths };
  const applyView = (v: SavedView) => {
    const s = v.state;
    setSearch(s.search ?? '');
    const { period: p, dateField: df, ...rest } = s.filters ?? {};
    setPeriod((p as Period) ?? 'all');
    setDateField((df as typeof dateField) ?? 'loading');
    setAdv(Object.fromEntries(Object.entries(rest).filter(([k]) => (ADV as readonly string[]).includes(k))) as Partial<Record<Adv, string>>);
    if (s.columns?.length) setPrefs({ columns: s.columns, widths: s.widths ?? prefs.widths });
    setParams(() => {
      const n = new URLSearchParams();
      if (s.quick && s.quick !== 'all') n.set('quick', s.quick);
      n.set('view', v.id);
      return n;
    });
  };
  const resetView = () => {
    setSearch('');
    setPeriod('all');
    setDateField('loading');
    setAdv({});
    setParams(new URLSearchParams());
  };
  const selection: Selection = {
    selected,
    toggle: (id) =>
      setSelected((s) => {
        const n = new Set(s);
        if (n.has(id)) n.delete(id);
        else n.add(id);
        return n;
      }),
    toggleAll: (ids) => setSelected((s) => (ids.every((id) => s.has(id)) ? new Set([...s].filter((x) => !ids.includes(x))) : new Set([...s, ...ids]))),
  };
  const selectedRows = items.filter((o) => selected.has(o.id));

  const quickItems: { key: Quick; label: string; count: number }[] = (Object.keys(QUICK) as Quick[]).map((k) => ({ key: k, label: t(`orders.quick.${k}`), count: items.filter(QUICK[k]).length }));

  return (
    <div className="flex w-full max-w-[1400px] flex-col">
      <title>{`${t('orders.title')} · TMS`}</title>
      <header className="flex flex-wrap items-end justify-between gap-4 pb-2">
        <div className="flex flex-col gap-1">
          <h1 className="m-0 font-display text-[28px] leading-[34px] font-semibold">{t('orders.title')}</h1>
          <p className="tabular m-0 text-muted">
            {list.data ? t('orders.subtitle', { count: items.length, total: f.money({ amount: String(items.filter((o) => o.status !== 'cancelled').reduce((s, o) => s + Number(o.sales.amount), 0)), currency }, 0) }) : ' '}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <ViewsMenu screen="orders" activeId={viewId} current={current} onApply={applyView} onReset={resetView} />
          <Button asChild aria-keyshortcuts="N">
            <Link to="/sales/orders/new">
              <Icon d={ICON.plus} strokeWidth={2.2} />
              {t('orders.new')} <Kbd onPrimary>N</Kbd>
            </Link>
          </Button>
        </div>
      </header>

      <Tabs label={t('orders.quickLabel')} value={quick} items={quickItems} onChange={setQuick} />

      <div className="flex flex-wrap items-center gap-2 py-4" role="search" aria-label={t('orders.filtersLabel')}>
        <div className="relative max-w-[380px] flex-[1_1_260px]">
          <label htmlFor="orders-q" className="sr-only">
            {t('orders.searchLabel')}
          </label>
          <span className="pointer-events-none absolute top-2.5 left-3 text-faint">
            <Icon d={ICON.search} strokeWidth={2} />
          </span>
          <input
            id="orders-q"
            type="search"
            autoComplete="off"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t('orders.searchPlaceholder')}
            className="h-9 w-full rounded-lg border border-input bg-surface pr-3 pl-9 text-sm"
          />
        </div>
        <span className="inline-flex gap-0.5">
          <SelectField id="orders-df" label={t('orders.dateField')} value={dateField} onChange={(v) => setDateField(v as typeof dateField)}>
            {(['loading', 'unloading', 'created'] as const).map((k) => (
              <option key={k} value={k}>
                {t(`orders.byDate.${k}`)}
              </option>
            ))}
          </SelectField>
          <SelectField id="orders-period" label={t('orders.period')} value={period} onChange={(v) => setPeriod(v as Period)}>
            {(['all', 'today', 'week', 'month', 'lastMonth'] as const).map((k) => (
              <option key={k} value={k}>
                {t(`orders.periods.${k}`)}
              </option>
            ))}
          </SelectField>
        </span>
        <Popover.Root>
          <Popover.Trigger asChild>
            <button type="button" className={cn(toolbarButton, advCount > 0 && 'border-primary text-primary-ink')} data-testid="filters-button">
              <Icon d="M4 6h16M7 12h10M10 18h4" strokeWidth={2} className="text-muted" />
              {advCount ? t('orders.filtersCount', { count: advCount }) : t('orders.filters')}
            </button>
          </Popover.Trigger>
          <Popover.Portal>
            <Popover.Content align="start" sideOffset={6} aria-label={t('orders.filters')} className="z-50 grid w-[min(460px,calc(100vw-16px))] grid-cols-1 gap-3 rounded-xl bg-surface p-3.5 text-ink shadow-pop sm:grid-cols-2">
              {(
                [
                  ['status', ['draft', 'active', 'completed', 'cancelled'].map((v) => [v, t(`orders.status.${v}`)])],
                  ['clientId', clients],
                  ['ownerId', owners],
                  ['transportMode', ['domestic', 'export', 'import', 'transit'].map((v) => [v, t(`orders.mode.${v}`)])],
                  ['realization', ['own', 'subcontracted', 'mixed'].map((v) => [v, t(`orders.realization.${v}`)])],
                  ['invoicing', ['notReady', 'awaitingDocuments', 'ready', 'invoiced'].map((v) => [v, t(`orders.invoicing.${v}`)])],
                  ['payment', ['notDue', 'partiallyPaid', 'paid', 'overdue'].map((v) => [v, t(`orders.payment.${v}`)])],
                ] as [Adv, [string, string][]][]
              )
                .filter(([k]) => enriched || k === 'status' || k === 'clientId')
                .map(([k, opts]) => (
                  <label key={k} className="flex flex-col gap-1.5 text-xs font-medium text-ink-2">
                    {t(`orders.adv.${k}`)}
                    <select
                      value={adv[k] ?? ''}
                      onChange={(e) => setAdv((a) => ({ ...a, [k]: e.target.value || undefined }))}
                      className="h-9 w-full rounded-lg border border-input bg-surface px-3 text-sm text-ink"
                    >
                      <option value="">{t('orders.any')}</option>
                      {opts.map(([v, l]) => (
                        <option key={v} value={v}>
                          {l}
                        </option>
                      ))}
                    </select>
                  </label>
                ))}
              <div className="flex items-center justify-between sm:col-span-2">
                <button type="button" className="border-0 bg-transparent p-0 text-[13px] font-semibold text-link" onClick={() => setAdv({})}>
                  {t('orders.clearFilters')}
                </button>
                <Popover.Close asChild>
                  <Button variant="secondary" size="sm">
                    {t('orders.done')}
                  </Button>
                </Popover.Close>
              </div>
            </Popover.Content>
          </Popover.Portal>
        </Popover.Root>
        <span className="flex-1" />
        <ColumnChooser all={chooserColumns} prefs={prefs} defaults={DEFAULT_COLUMNS} onChange={setPrefs} />
      </div>

      {selected.size > 0 && (
        <div role="region" aria-label={t('orders.bulk.label')} className="mb-3 flex flex-wrap items-center gap-2 rounded-xl border border-primary-border bg-primary-soft px-4 py-2.5" data-testid="bulk-bar">
          <span className="font-semibold text-primary-ink" aria-live="polite">
            {t('orders.bulk.selected', { count: selected.size })}
          </span>
          <span className="flex-1" />
          <Button variant="secondary" size="sm" onClick={() => downloadCsv(`orders-${workToday()}.csv`, columns, selectedRows)}>
            {t('orders.bulk.export')}
          </Button>
          {canBulkOwner && (
            <Button variant="secondary" size="sm" onClick={() => setOwnerOpen(true)}>
              {t('orders.bulk.changeOwner')}
            </Button>
          )}
          <Button variant="quiet" size="sm" onClick={() => setSelected(new Set())}>
            {t('orders.bulk.clear')}
          </Button>
        </div>
      )}

      {!enriched && list.data && <p className="m-0 mb-3 rounded-lg bg-surface-2 px-3.5 py-2.5 text-[13px] text-muted">{t('orders.limitedNote')}</p>}

      <QueryState query={list}>
        {() => (
          <ListTable
            rows={rows}
            columns={columns}
            widths={prefs.widths}
            onWidth={(id, w) => setPrefs((p) => ({ ...p, widths: { ...p.widths, [id]: w } }))}
            rowKey={(o) => o.id}
            rowLabel={(o) => o.number}
            onOpen={(o) => setOpenId(o.id)}
            activeId={openId}
            selection={selection}
            caption={t('orders.caption')}
            testId="orders-table"
            empty={
              <div role="status" className="px-5 py-12 text-center text-muted">
                <div className="font-semibold text-ink">{t('orders.empty')}</div>
                <div className="text-[13.5px]">{t('orders.emptyHint')}</div>
              </div>
            }
          />
        )}
      </QueryState>
      <p className="tabular mx-0.5 mt-3 mb-0 text-[13px] text-muted">{t('orders.footer', { count: rows.length, total: f.money({ amount: String(sum), currency }, 0) })}</p>

      <OrderDrawer order={open} onClose={() => setOpenId(null)} />
      <ChangeOwnerDialog ids={[...selected]} open={ownerOpen} onOpenChange={setOwnerOpen} onDone={() => setSelected(new Set())} />
    </div>
  );
}

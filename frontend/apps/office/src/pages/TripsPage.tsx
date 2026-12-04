import { useTripList, workToday, type ListViewState, type SavedView, type TripListItem, type TripListQuery } from '@tms/api-client';
import { Button, cn, Drawer, Pill, Segmented } from '@tms/ui';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useSearchParams } from 'react-router';
import { ColumnChooser, SelectField, Tabs, ViewsMenu } from '../components/list/ListControls';
import { useColumnPrefs } from '../lib/listPrefs';
import { ListTable, type Column } from '../components/list/ListTable';
import { QueryState } from '../components/QueryState';
import { Icon } from '../components/Icon';
import { ICON } from '../lib/icons';
import { displayMsg, tripStatus, urgencyText } from '../lib/status';
import { useFormat } from '../lib/useFormat';
import { useMessage } from '../lib/useMessage';

type Quick = 'all' | 'problem' | 'progress' | 'planned' | 'done';
const QUICK: Record<Quick, (t: TripListItem) => boolean> = {
  all: () => true,
  problem: (t) => !!t.problem,
  progress: (t) => t.executionState === 'inProgress',
  planned: (t) => t.executionState === 'notStarted',
  done: (t) => t.executionState === 'completed',
};
type Kind = 'all' | 'own' | 'subcontracted';
type Period = 'today' | 'week' | 'month' | 'all';
const DEFAULT_COLUMNS = ['trip', 'status', 'now', 'route', 'executor', 'orders', 'problem'];

function range(p: Period): Pick<TripListQuery, 'from' | 'to' | 'date'> {
  const today = workToday();
  if (p === 'all') return {};
  if (p === 'today') return { date: today };
  const d = new Date(`${today}T12:00:00Z`);
  const iso = (x: Date) => x.toISOString().slice(0, 10);
  if (p === 'week') {
    const start = new Date(d.getTime() - ((d.getUTCDay() + 6) % 7) * 86_400_000);
    return { from: iso(start), to: iso(new Date(start.getTime() + 6 * 86_400_000)) };
  }
  return { from: iso(new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), 1, 12))), to: iso(new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth() + 1, 0, 12))) };
}

function useColumns(): Column<TripListItem>[] {
  const { t } = useTranslation();
  const f = useFormat();
  const msg = useMessage();
  const plan = (x: TripListItem) => (x.plannedStart && x.plannedEnd ? `${f.dateTime(x.plannedStart)} → ${f.dateTime(x.plannedEnd)}` : f.date(`${x.planDate}T12:00:00Z`));
  const executor = (x: TripListItem) => (x.carrierType === 'own' ? x.vehicle : x.subcontractor);
  return [
    {
      id: 'trip',
      label: t('trips.cols.trip'),
      width: 96,
      required: true,
      render: (x) => (
        <>
          <span className="id-mono block text-ink">{x.number}</span>
          <span className="block text-[12.5px] text-muted">{t(`trips.kind.${x.carrierType}`)}</span>
        </>
      ),
      csv: (x) => x.number,
    },
    {
      id: 'status',
      label: t('trips.cols.status'),
      width: 116,
      render: (x) => {
        const s = tripStatus(x);
        return <Pill tone={s.tone}>{t(`trips.status.${s.key}`)}</Pill>;
      },
      csv: (x) => t(`trips.status.${tripStatus(x).key}`),
    },
    {
      id: 'now',
      label: t('trips.cols.now'),
      width: 240,
      needsEnriched: true,
      render: (x) => (
        <>
          <div className="truncate font-medium">{x.now ? msg(displayMsg(x.now), 'tripnow') : '—'}</div>
          <div className="truncate text-[12.5px] text-muted">{x.next ? msg(displayMsg(x.next), 'tripnow') : ' '}</div>
        </>
      ),
      csv: (x) => [x.now && msg(displayMsg(x.now), 'tripnow'), x.next && msg(displayMsg(x.next), 'tripnow')].filter(Boolean).join(' · '),
    },
    {
      id: 'route',
      label: t('trips.cols.route'),
      width: 180,
      render: (x) => (
        <>
          <div className="truncate font-medium">{x.route || '—'}</div>
          <div className="tabular truncate text-[12.5px] text-muted">{plan(x)}</div>
        </>
      ),
      csv: (x) => `${x.route} · ${plan(x)}`,
    },
    {
      id: 'executor',
      label: t('trips.cols.executor'),
      width: 140,
      render: (x) => {
        const e = executor(x);
        return (
          <>
            <div className={cn('truncate font-medium', !e && 'text-warn-ink')}>{e ?? (x.carrierType === 'own' ? t('trips.noVehicle') : t('trips.noCarrier'))}</div>
            <div className="truncate text-[12.5px] text-muted">{[x.trailer, x.driver].filter(Boolean).join(' · ') || ' '}</div>
          </>
        );
      },
      csv: (x) => [executor(x), x.trailer, x.driver].filter(Boolean).join(' · '),
    },
    {
      id: 'orders',
      label: t('trips.cols.orders'),
      width: 120,
      needsEnriched: true,
      render: (x) => (
        <div className="flex flex-wrap gap-1">
          {x.orderNumbers.length
            ? x.orderNumbers.map((n) => (
                <Link key={n} to={`/orders/${n}`} className="id-mono inline-flex h-[22px] items-center rounded-md bg-surface-2 px-[7px] text-ink-2 hover:text-link">
                  {n}
                </Link>
              ))
            : '—'}
        </div>
      ),
      csv: (x) => x.orderNumbers.join(' '),
    },
    {
      id: 'problem',
      label: t('trips.cols.problem'),
      width: 170,
      render: (x) =>
        x.problem ? (
          <span className={cn('text-[13.5px] font-semibold', urgencyText[x.problemUrgency ?? 'watch'])}>
            <span className="sr-only">{t(`overview.urgency.${x.problemUrgency ?? 'watch'}`)}: </span>
            {msg(x.problem, 'work', 'title')}
          </span>
        ) : (
          <span className="text-faint" aria-label={t('orders.noProblem')}>
            —
          </span>
        ),
      csv: (x) => (x.problem ? msg(x.problem, 'work', 'title') : ''),
    },
    {
      id: 'load',
      label: t('trips.cols.load'),
      width: 100,
      render: (x) => <span className="tabular">{x.capacityPallets ? `${x.maxPallets}/${x.capacityPallets}` : x.maxPallets} pal</span>,
      csv: (x) => `${x.maxPallets}/${x.capacityPallets ?? ''}`,
    },
  ];
}

function TripDrawer({ trip, onClose }: { trip: TripListItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const f = useFormat();
  const msg = useMessage();
  const x = trip;
  const s = x ? tripStatus(x) : null;
  return (
    <Drawer
      open={!!x}
      onOpenChange={(o) => !o && onClose()}
      title={x ? t('trips.drawer.title', { number: x.number }) : ''}
      testId="trip-drawer"
      header={
        x &&
        s && (
          <div className="flex flex-col gap-1">
            <div className="flex items-center gap-2.5">
              <span className="id-mono text-[15px]">{x.number}</span>
              <Pill tone={s.tone}>{t(`trips.status.${s.key}`)}</Pill>
            </div>
            <div className="text-lg leading-6 font-semibold">{x.route || '—'}</div>
            <div className="text-[13.5px] text-muted">{t(`trips.kind.${x.carrierType}`)}</div>
          </div>
        )
      }
      footer={
        x && (
          <Button asChild>
            <Link to={`/dispatch?date=${x.planDate}&trip=${x.number}`}>{t('trips.drawer.openPlan')}</Link>
          </Button>
        )
      }
    >
      {x && (
        <>
          {x.problem && (
            <div className={cn('rounded-[10px] px-4 py-3.5', x.problemUrgency === 'urgent' ? 'bg-danger-soft' : 'bg-warn-soft')}>
              <div className={cn('font-semibold', urgencyText[x.problemUrgency ?? 'watch'])}>{msg(x.problem, 'work', 'title')}</div>
              <div className="text-[13.5px] text-ink-2">{msg(x.problem, 'work', 'detail')}</div>
            </div>
          )}
          <dl className="m-0 grid grid-cols-[130px_minmax(0,1fr)] gap-x-3 gap-y-2 text-[13.5px]">
            <dt className="text-muted">{t('trips.cols.now')}</dt>
            <dd className="m-0">{x.now ? msg(displayMsg(x.now), 'tripnow') : '—'}</dd>
            <dt className="text-muted">{t('trips.drawer.next')}</dt>
            <dd className="m-0">{x.next ? msg(displayMsg(x.next), 'tripnow') : '—'}</dd>
            <dt className="text-muted">{t('trips.drawer.plan')}</dt>
            <dd className="tabular m-0">{x.plannedStart && x.plannedEnd ? `${f.dateTime(x.plannedStart)} → ${f.dateTime(x.plannedEnd)}` : f.date(`${x.planDate}T12:00:00Z`)}</dd>
            <dt className="text-muted">{t('trips.cols.executor')}</dt>
            <dd className="m-0">{[x.carrierType === 'own' ? x.vehicle : x.subcontractor, x.trailer, x.driver].filter(Boolean).join(' · ') || '—'}</dd>
            <dt className="text-muted">{t('trips.cols.orders')}</dt>
            <dd className="id-mono m-0">{x.orderNumbers.join(', ') || '—'}</dd>
            <dt className="text-muted">{t('trips.cols.load')}</dt>
            <dd className="tabular m-0">{x.capacityPallets ? `${x.maxPallets}/${x.capacityPallets} pal` : `${x.maxPallets} pal`}</dd>
            {x.driverMustAcknowledge && (
              <>
                <dt className="text-muted">{t('trips.drawer.driver')}</dt>
                <dd className="m-0 font-semibold text-warn-ink">{t('trips.drawer.ackMissing')}</dd>
              </>
            )}
          </dl>
        </>
      )}
    </Drawer>
  );
}

export function TripsPage() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const quick = (params.get('quick') as Quick | null) ?? 'all';
  const viewId = params.get('view');
  const openNumber = params.get('trip');
  const [kind, setKind] = useState<Kind>('all');
  const [period, setPeriod] = useState<Period>(openNumber ? 'all' : 'week');
  const all = useColumns();
  const [prefs, setPrefs] = useColumnPrefs('trips', DEFAULT_COLUMNS);
  const query = useMemo(() => ({ ...range(period), ...(kind === 'all' ? {} : { carrierType: kind }) }), [period, kind]);
  const list = useTripList(query);
  const enriched = list.data?.enriched ?? true;
  const items = list.data?.items ?? [];
  const rows = items.filter(QUICK[quick]);
  const columns = prefs.columns.map((id) => all.find((c) => c.id === id)).filter((c): c is Column<TripListItem> => !!c && (enriched || !c.needsEnriched));
  const open = items.find((x) => x.number === openNumber) ?? null;

  const setParam = (k: string, v: string | null) =>
    setParams((p) => {
      const n = new URLSearchParams(p);
      if (v) n.set(k, v);
      else n.delete(k);
      return n;
    });
  const current: ListViewState = { quick, filters: { kind, period }, columns: prefs.columns, widths: prefs.widths };
  const applyView = (v: SavedView) => {
    setKind((v.state.filters?.kind as Kind) ?? 'all');
    setPeriod((v.state.filters?.period as Period) ?? 'week');
    if (v.state.columns?.length) setPrefs({ columns: v.state.columns, widths: v.state.widths ?? prefs.widths });
    const n = new URLSearchParams();
    if (v.state.quick && v.state.quick !== 'all') n.set('quick', v.state.quick);
    n.set('view', v.id);
    setParams(n);
  };

  return (
    <div className="flex w-full max-w-[1400px] flex-col">
      <title>{`${t('trips.title')} · TMS`}</title>
      <header className="flex flex-wrap items-end justify-between gap-4 pb-2">
        <div className="flex flex-col gap-1">
          <h1 className="m-0 font-display text-[28px] leading-[34px] font-semibold">{t('trips.title')}</h1>
          <p className="m-0 text-muted">{t('trips.subtitle', { period: t(`trips.periods.${period}`) })}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Segmented
            label={t('trips.kindLabel')}
            value={kind}
            onChange={setKind}
            options={(['all', 'own', 'subcontracted'] as const).map((k) => ({ value: k, label: t(`trips.kinds.${k}`) }))}
          />
          <ViewsMenu
            screen="trips"
            activeId={viewId}
            current={current}
            onApply={applyView}
            onReset={() => {
              setKind('all');
              setPeriod('week');
              setParams(new URLSearchParams());
            }}
          />
          <Button asChild>
            <Link to="/dispatch">
              <Icon d={ICON.dispatch} strokeWidth={2.2} />
              {t('trips.openDispatch')}
            </Link>
          </Button>
        </div>
      </header>
      <Tabs
        label={t('trips.quickLabel')}
        value={quick}
        onChange={(q) => setParam('quick', q === 'all' ? null : q)}
        items={(Object.keys(QUICK) as Quick[]).map((k) => ({ key: k, label: t(`trips.quick.${k}`), count: items.filter(QUICK[k]).length }))}
      />
      <div className="flex flex-wrap items-center gap-2 py-4">
        <SelectField id="trips-period" label={t('trips.period')} value={period} onChange={(v) => setPeriod(v as Period)}>
          {(['today', 'week', 'month', 'all'] as const).map((k) => (
            <option key={k} value={k}>
              {t(`trips.periods.${k}`)}
            </option>
          ))}
        </SelectField>
        <span className="flex-1" />
        <ColumnChooser all={all.filter((c) => enriched || !c.needsEnriched)} prefs={prefs} defaults={DEFAULT_COLUMNS} onChange={setPrefs} />
      </div>
      {!enriched && list.data && <p className="m-0 mb-3 rounded-lg bg-surface-2 px-3.5 py-2.5 text-[13px] text-muted">{t('trips.limitedNote')}</p>}
      <QueryState query={list}>
        {() => (
          <ListTable
            rows={rows}
            columns={columns}
            widths={prefs.widths}
            onWidth={(id, w) => setPrefs((p) => ({ ...p, widths: { ...p.widths, [id]: w } }))}
            rowKey={(x) => x.id}
            rowLabel={(x) => x.number}
            onOpen={(x) => setParam('trip', x.number)}
            activeId={open?.id}
            caption={t('trips.caption')}
            testId="trips-table"
            empty={
              <div role="status" className="px-5 py-12 text-center text-muted">
                <div className="font-semibold text-ink">{t('trips.empty')}</div>
              </div>
            }
          />
        )}
      </QueryState>
      <TripDrawer trip={open} onClose={() => setParam('trip', null)} />
    </div>
  );
}

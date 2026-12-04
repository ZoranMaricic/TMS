import {
  useOverview,
  useTodayResults,
  useTripList,
  workToday,
  type ExceptionCategory,
  type ExceptionItem,
  type Overview,
  type TodayResults,
  type TripListItem,
} from '@tms/api-client';
import { Button, cn, Kbd, Pill, useNow } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { QueryState } from '../components/QueryState';
import { Icon } from '../components/Icon';
import { ICON } from '../lib/icons';
import { displayMsg, tripStatus, urgencyText, urgencyTone } from '../lib/status';
import { useFormat } from '../lib/useFormat';
import { useMessage } from '../lib/useMessage';

function actionHref(item: ExceptionItem): string {
  const { kind, targetType, targetNumber } = item.action;
  const n = targetNumber ?? '';
  switch (targetType) {
    case 'trip':
      return `/dispatch?trip=${n}`;
    case 'order':
      return kind === 'plan' ? '/dispatch' : `/orders/${n}`;
    case 'invoice':
      return `/finance/invoices/${n}`;
    case 'document':
      return '/dispatch';
    default:
      return '/fleet';
  }
}

const card = 'min-w-0 overflow-hidden rounded-xl border border-border bg-surface';
const cardHead = 'flex flex-wrap items-center justify-between gap-3 border-b border-border-subtle px-5 py-4';
const FILTERS: ('all' | ExceptionCategory)[] = ['all', 'plan', 'documents', 'money', 'fleet'];
const LIMIT = 5;

function AttentionRow({ item }: { item: ExceptionItem }) {
  const { t } = useTranslation();
  const msg = useMessage();
  return (
    <li
      className="grid grid-cols-[minmax(0,1fr)] items-center gap-2 border-t border-border-subtle px-5 py-3.5 first:border-t-0 md:grid-cols-[92px_minmax(0,1fr)_auto_auto] md:gap-4"
      data-testid="exception-row"
      data-urgency={item.urgency}
    >
      <span>
        <Pill tone={urgencyTone[item.urgency]}>{t(`overview.urgency.${item.urgency}`)}</Pill>
      </span>
      <div className="min-w-0">
        <div className="font-semibold">
          {msg(item.message, 'work', 'title')}
          {item.action.targetNumber && <span className="id-mono ml-1.5 text-muted">{item.action.targetNumber}</span>}
        </div>
        <div className="text-[13.5px] text-muted md:truncate">{msg(item.message, 'work', 'detail')}</div>
      </div>
      <span className={cn('text-[13.5px] font-semibold whitespace-nowrap', urgencyText[item.urgency])}>{msg(item.due, 'due')}</span>
      <Button asChild variant={item.urgency === 'urgent' ? 'primary' : 'secondary'} size="sm" className="justify-self-start md:justify-self-end">
        <Link to={actionHref(item)}>{t(`action.${item.action.kind}`)}</Link>
      </Button>
    </li>
  );
}

function Attention({ items }: { items: ExceptionItem[] }) {
  const { t } = useTranslation();
  const [filter, setFilter] = useState<'all' | ExceptionCategory>('all');
  const [all, setAll] = useState(false);
  const counts = Object.fromEntries(FILTERS.map((f) => [f, f === 'all' ? items.length : items.filter((i) => i.category === f).length]));
  const filtered = filter === 'all' ? items : items.filter((i) => i.category === filter);
  const shown = all ? filtered : filtered.slice(0, LIMIT);
  return (
    <section aria-labelledby="att-h" className={card}>
      <div className={cardHead}>
        <h2 id="att-h" className="m-0 text-base font-semibold">
          {t('overview.needsAction')}{' '}
          <span className="tabular font-medium text-muted">· {t('overview.shownOf', { shown: shown.length, count: filtered.length })}</span>
        </h2>
        <div className="flex flex-wrap gap-1.5" role="group" aria-label={t('overview.filterLabel')}>
          {FILTERS.filter((f) => f === 'all' || counts[f]).map((f) => (
            <button
              key={f}
              type="button"
              aria-pressed={filter === f}
              onClick={() => setFilter(f)}
              className={cn(
                'h-7 rounded-full border px-2.5 text-[13px] font-medium',
                filter === f ? 'border-primary bg-primary-soft text-primary-ink' : 'border-border bg-surface text-ink-2 hover:bg-surface-2',
              )}
            >
              {t(`overview.filters.${f}`)} {counts[f]}
            </button>
          ))}
        </div>
      </div>
      {shown.length === 0 ? (
        <p className="m-0 px-5 py-8 text-center text-muted">{t('overview.emptyExceptions')}</p>
      ) : (
        <ul className="m-0 list-none p-0">
          {shown.map((item) => (
            <AttentionRow key={item.id} item={item} />
          ))}
        </ul>
      )}
      {filtered.length > LIMIT && (
        <div className="border-t border-border-subtle px-5 py-3">
          <button type="button" className="border-0 bg-transparent p-0 text-[13.5px] font-semibold text-link hover:text-link-hover" aria-expanded={all} onClick={() => setAll((a) => !a)}>
            {all ? t('overview.showFewer') : t('overview.showAll', { count: filtered.length })}
          </button>
        </div>
      )}
    </section>
  );
}

function KpiCell({ label, value, sub, subClass, to }: { label: string; value: string; sub: string; subClass?: string; to: string }) {
  return (
    <Link to={to} className="flex min-w-0 flex-col gap-1.5 border-b border-border-subtle px-5 py-[18px] text-ink last:border-b-0 hover:bg-surface-sunken hover:text-ink sm:border-r sm:border-b-0">
      <span className="label-caps">{label}</span>
      <span className="tabular font-display text-[28px] leading-[34px] font-semibold">{value}</span>
      <span className={cn('text-[13px]', subClass ?? 'text-muted')}>{sub}</span>
    </Link>
  );
}

function Kpis({ overview, results, trips }: { overview: Overview; results: TodayResults | undefined; trips: TripListItem[] | undefined }) {
  const { t } = useTranslation();
  const f = useFormat();
  const k = overview.kpis;
  const month = results?.month;
  const active = trips?.filter((x) => x.executionState === 'inProgress').length ?? 0;
  const planned = trips?.filter((x) => x.executionState === 'notStarted').length ?? 0;
  return (
    <section aria-label={t('overview.kpiLabel')} className={cn(card, 'grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-4')} data-testid="kpis">
      <KpiCell to="/trips" label={t('overview.kpi.activeTrips')} value={String(active)} sub={t('overview.kpi.activeTripsSub', { count: planned })} />
      {month ? (
        <>
          <KpiCell to="/finance" label={t('overview.kpi.revenue')} value={f.money(month.revenue, 0)} sub={t('overview.kpi.revenueSub', { count: month.closedSettlements })} />
          <KpiCell
            to="/finance"
            label={t('overview.kpi.result')}
            value={f.money(month.expectedResult, 0)}
            sub={month.marginPercent === null ? t('overview.kpi.resultNoMargin') : t('overview.kpi.resultSub', { margin: month.marginPercent })}
          />
          <KpiCell
            to="/finance/invoices/F-2026-0098"
            label={t('overview.kpi.receivables')}
            value={f.money(month.openReceivables, 0)}
            sub={t('overview.kpi.receivablesSub', { overdue: f.money(month.overdueReceivables, 0), count: month.openInvoices })}
            subClass={Number(month.overdueReceivables.amount) > 0 ? 'text-danger-ink font-semibold' : undefined}
          />
        </>
      ) : (
        <>
          <KpiCell to="/dispatch" label={t('overview.kpi.unplanned')} value={String(k.unplannedLots.count)} sub={t('overview.kpi.loadingTomorrow', { count: k.unplannedLots.loadingTomorrow })} />
          <KpiCell to="/orders?quick=problem" label={t('overview.kpi.missingDocs')} value={String(k.missingDocuments.orders)} sub={t('overview.kpi.blockInvoicing')} />
          <KpiCell
            to="/finance/invoices/F-2026-0098"
            label={t('overview.kpi.overdue')}
            value={f.money(k.overdueInvoices.open, 0)}
            sub={t('overview.kpi.overdueSub', { count: k.overdueInvoices.count })}
            subClass={k.overdueInvoices.count ? 'text-danger-ink font-semibold' : undefined}
          />
        </>
      )}
    </section>
  );
}

function TripsToday({ trips, loading }: { trips: TripListItem[] | undefined; loading: boolean }) {
  const { t } = useTranslation();
  const msg = useMessage();
  const f = useFormat();
  return (
    <section aria-labelledby="td-h" className={card}>
      <div className={cardHead}>
        <h2 id="td-h" className="m-0 text-base font-semibold">
          {t('overview.tripsToday')} {trips && <span className="tabular font-medium text-muted">· {trips.length}</span>}
        </h2>
        <Button asChild variant="secondary" size="sm">
          <Link to="/trips">{t('overview.allTrips')}</Link>
        </Button>
      </div>
      {loading && !trips ? (
        <p className="m-0 px-5 py-8 text-center text-muted">{t('common:states.loading')}</p>
      ) : !trips?.length ? (
        <p className="m-0 px-5 py-8 text-center text-muted">{t('overview.noTripsToday')}</p>
      ) : (
        <ul className="m-0 list-none p-0" data-testid="trips-today">
          {trips.map((tr) => {
            const st = tripStatus(tr);
            const now = tr.problem ? msg(tr.problem, 'work', 'title') : msg(tr.now && displayMsg(tr.now), 'tripnow');
            return (
              <li key={tr.id} className="grid grid-cols-[56px_minmax(0,1fr)_auto] items-center gap-3.5 border-t border-border-subtle px-5 py-3 first:border-t-0">
                <span className="tabular font-semibold text-ink-2">{tr.plannedStart ? f.time(tr.plannedStart) : '—'}</span>
                <div className="min-w-0">
                  <div className="flex min-w-0 items-center gap-2">
                    <Link to={`/trips?trip=${tr.number}`} className="id-mono text-ink hover:text-link">
                      {tr.number}
                    </Link>
                    <span className="truncate font-medium">{tr.route}</span>
                  </div>
                  <div className={cn('truncate text-[13px]', tr.problemUrgency ? urgencyText[tr.problemUrgency] : 'text-muted')}>{now}</div>
                </div>
                <Pill tone={st.tone}>{t(`trips.status.${st.key}`)}</Pill>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}

function WeeklyChart({ results }: { results: TodayResults | undefined }) {
  const { t } = useTranslation();
  const f = useFormat();
  const weeks = results?.weeks;
  if (!weeks?.length)
    return (
      <section aria-labelledby="wk-h" className={cn(card, 'flex flex-col gap-2 px-5 py-[18px]')}>
        <h2 id="wk-h" className="m-0 text-base font-semibold">
          {t('overview.weeks.titleEmpty')}
        </h2>
        <p className="m-0 text-[13px] text-muted">{t('overview.weeks.unavailable')}</p>
      </section>
    );
  const max = Math.max(...weeks.flatMap((w) => [Number(w.revenue.amount), Number(w.cost.amount)]), 1);
  const total = weeks.reduce((s, w) => s + Number(w.revenue.amount), 0);
  const top = weeks.reduce((a, b) => (Number(b.revenue.amount) > Number(a.revenue.amount) ? b : a));
  const share = total ? Math.round((Number(top.revenue.amount) / total) * 100) : 0;
  const range = (w: (typeof weeks)[number]) => `${f.date(`${w.weekStart}T12:00:00Z`)}–${f.date(`${w.weekEnd}T12:00:00Z`)}`;
  const width = (v: string) => `${Math.max(2, Math.round((Number(v) / max) * 82))}%`;
  return (
    <section aria-labelledby="wk-h" className={cn(card, 'flex flex-col gap-4 px-5 pt-[18px] pb-5')} data-testid="weekly-chart">
      <div className="flex flex-col gap-1">
        <h2 id="wk-h" className="m-0 text-base font-semibold">
          {t('overview.weeks.title', { range: range(top), share })}
        </h2>
        <p className="m-0 text-[13px] text-muted">{t('overview.weeks.subtitle')}</p>
      </div>
      <table className="w-full border-collapse">
        <caption className="sr-only">{t('overview.weeks.caption')}</caption>
        <thead className="sr-only">
          <tr>
            <th scope="col">{t('overview.weeks.week')}</th>
            <th scope="col">{t('overview.weeks.revenue')}</th>
            <th scope="col">{t('overview.weeks.cost')}</th>
          </tr>
        </thead>
        <tbody>
          {weeks.map((w) => (
            <tr key={w.weekStart} className="align-middle">
              <th scope="row" className="w-[112px] py-2 pr-3 text-left text-[13px] font-medium whitespace-nowrap text-ink-2 tabular">
                {range(w)}
              </th>
              <td className="py-2" colSpan={2}>
                <div className="flex flex-col gap-[5px]">
                  <div className="flex items-center gap-2">
                    <span aria-hidden="true" className="h-3 rounded-[3px] bg-primary" style={{ width: width(w.revenue.amount) }} />
                    <span className="tabular text-[12.5px] font-semibold">
                      <span className="sr-only">{t('overview.weeks.revenue')}: </span>
                      {f.money(w.revenue, 0)}
                    </span>
                  </div>
                  <div className="flex items-center gap-2">
                    <span aria-hidden="true" className={cn('h-3 rounded-[3px] bg-chart-cost', !w.costIsActual && 'hatch-mini')} style={{ width: width(w.cost.amount) }} />
                    <span className="tabular text-[12.5px] text-muted">
                      <span className="sr-only">{t('overview.weeks.cost')}: </span>
                      {f.money(w.cost, 0)}
                      {!w.costIsActual && ` · ${t('overview.weeks.planned')}`}
                    </span>
                  </div>
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="flex flex-wrap gap-4 border-t border-border-subtle pt-3 text-[12.5px] text-muted">
        <span className="inline-flex items-center gap-1.5">
          <span aria-hidden="true" className="h-2.5 w-2.5 rounded-sm bg-primary" />
          {t('overview.weeks.revenue')}
        </span>
        <span className="inline-flex items-center gap-1.5">
          <span aria-hidden="true" className="h-2.5 w-2.5 rounded-sm bg-chart-cost" />
          {t('overview.weeks.costLegend')}
        </span>
      </div>
    </section>
  );
}

export function OverviewPage() {
  const { t } = useTranslation();
  const query = useOverview();
  const results = useTodayResults();
  const trips = useTripList({ date: workToday() });
  const f = useFormat();
  const now = useNow(30_000);

  return (
    <div className="flex w-full max-w-[1400px] flex-col gap-6">
      <title>{`${t('overview.title')} · TMS`}</title>
      <header className="flex flex-wrap items-end justify-between gap-4">
        <div className="flex flex-col gap-1">
          <h1 className="m-0 font-display text-[28px] leading-[34px] font-semibold">{t('overview.title')}</h1>
          <p className="m-0 text-muted">
            {query.data ? t('overview.subtitle', { day: f.day(query.data.generatedAt), time: f.time(new Date(query.dataUpdatedAt || now).toISOString()), team: query.data.team }) : ' '}
          </p>
        </div>
        <Button asChild aria-keyshortcuts="N">
          <Link to="/sales/orders/new">
            <Icon d={ICON.plus} strokeWidth={2.2} />
            {t('overview.newOrder')} <Kbd onPrimary>N</Kbd>
          </Link>
        </Button>
      </header>

      <QueryState query={query}>
        {(data) => (
          <>
            <Attention items={data.exceptions} />
            <Kpis overview={data} results={results.data} trips={trips.data?.items} />
            <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-2">
              <TripsToday trips={trips.data?.items} loading={trips.isPending} />
              <WeeklyChart results={results.data} />
            </div>
          </>
        )}
      </QueryState>
    </div>
  );
}

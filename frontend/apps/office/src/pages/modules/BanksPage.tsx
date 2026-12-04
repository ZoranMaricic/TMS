import {
  useBankAccounts,
  useBankAction,
  useBankKpis,
  useBankTransactions,
  useCodeListItems,
  useImportStatement,
  useMe,
  type BankAccount,
  type BankTransaction,
} from '@tms/api-client';
import { Button, cn, Drawer, Input, Pill, useToast } from '@tms/ui';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { Chips, KeyValues, KpiStrip, KpiStripSkeleton, ModuleHeader, Note, QueryGate, SectionTitle } from '../../components/module/ModuleKit';
import { card, table, td, th, useErrorText } from '../../lib/moduleKit';
import { useFormat } from '../../lib/useFormat';

type Tab = 'open' | 'matched' | 'all';
const isOut = (x: BankTransaction) => Number(x.amount.amount) < 0;
/** Suggestions the server can match from here: an invoice (payment + allocation) or an existing cost. */
const MATCH = { invoice: 'match', cost: 'match-cost', payroll: 'match-payroll' } as const;
const matchAction = (x: BankTransaction) => (x.suggestion ? MATCH[x.suggestion.kind] : null);
const confidenceTone = { high: 'success', medium: 'warn', low: 'muted' } as const;

function useReasons() {
  const { t } = useTranslation();
  return (x: BankTransaction) => (x.suggestion?.reasons ?? []).map((r) => t(`banks.reason.${r}`, { defaultValue: r })).join(' · ');
}

export function BanksPage() {
  const { t } = useTranslation();
  const accounts = useBankAccounts();
  const [params] = useSearchParams();
  const me = useMe();
  const canWrite = !!me.data?.permissions.includes('finance.write');
  const toast = useToast();
  const errText = useErrorText();
  const imp = useImportStatement();
  const fileRef = useRef<HTMLInputElement>(null);
  return (
    <div className="flex flex-col gap-5">
      <title>{`${t('banks.title')} · TMS`}</title>
      <ModuleHeader
        title={t('banks.title')}
        subtitle={t('banks.subtitle')}
        actions={
          canWrite && (
            <>
              <input
                ref={fileRef}
                type="file"
                accept=".xml,.csv"
                className="sr-only"
                tabIndex={-1}
                aria-hidden="true"
                data-testid="statement-file"
                onChange={(e) => {
                  const file = e.target.files?.[0];
                  e.target.value = '';
                  if (!file) return;
                  // the statement goes to the chosen account card, otherwise to the main account
                  const accountId = params.get('account') ?? accounts.data?.find((a) => a.primary)?.id ?? accounts.data?.[0]?.id;
                  if (!accountId) return;
                  imp.mutate(
                    { file, accountId },
                    { onSuccess: (r) => toast(t('banks.toast.imported', { number: r.number, count: r.lines, matched: r.matchedSuggestions }), 'success'), onError: (x) => toast(errText(x), 'error') },
                  );
                }}
              />
              <Button size="sm" onClick={() => fileRef.current?.click()} aria-disabled={imp.isPending || undefined}>
                {t('banks.import')}
              </Button>
            </>
          )
        }
      />
      <QueryGate query={accounts}>{(accs) => <BankView accounts={accs} canWrite={canWrite} />}</QueryGate>
    </div>
  );
}

function BankView({ accounts, canWrite }: { accounts: BankAccount[]; canWrite: boolean }) {
  const { t } = useTranslation();
  const f = useFormat();
  const reasons = useReasons();
  const toast = useToast();
  const errText = useErrorText();
  const [params, setParams] = useSearchParams();
  const accountId = params.get('account');
  const tab = (params.get('tab') as Tab | null) ?? 'open';
  const openId = params.get('tx');
  const tx = useBankTransactions(accountId);
  const kpis = useBankKpis();
  const action = useBankAction();
  const set = (k: string, v: string | null) =>
    setParams((p) => {
      const n = new URLSearchParams(p);
      if (v) n.set(k, v);
      else n.delete(k);
      return n;
    });
  const items = tx.data ?? [];
  const nOpen = items.filter((x) => x.state === 'open').length;
  const shown = items.filter((x) => tab === 'all' || (tab === 'open' ? x.state === 'open' : x.state !== 'open'));
  const acc = (id: string) => accounts.find((a) => a.id === id);
  const signed = (x: BankTransaction) => `${isOut(x) ? '' : '+'}${f.money(x.amount)}`;
  const match = (x: BankTransaction) =>
    matchAction(x) &&
    action.mutate(
      { tx: x, action: matchAction(x)! },
      { onSuccess: () => toast(t('banks.toast.matched', { amount: f.money(x.amount), document: x.suggestion?.documentNumber ?? '' }), 'success'), onError: (e) => toast(errText(e), 'error') },
    );
  const k = kpis.data;
  const lastStatement = accounts
    .flatMap((a) => (a.lastStatement ? [{ ...a.lastStatement, account: a }] : []))
    .sort((a, b) => b.date.localeCompare(a.date))[0];
  const open = items.find((x) => x.id === openId) ?? null;

  return (
    <>
      <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
        {accounts.map((a) => {
          const on = accountId === a.id;
          return (
            <button
              key={a.id}
              type="button"
              aria-pressed={on}
              onClick={() => set('account', on ? null : a.id)}
              className={cn(card, 'flex flex-col items-start gap-1 px-5 py-4 text-left', on ? 'border-primary ring-2 ring-primary/30' : 'hover:bg-surface-sunken')}
            >
              <span className="flex w-full items-center gap-2">
                <b className="flex-1">
                  {a.bankName}
                  {a.primary && ` · ${t('banks.primary')}`}
                </b>
                <Pill tone="neutral">{a.currency}</Pill>
              </span>
              <span className="id-mono text-muted">{a.number}</span>
              <span className="tabular font-display text-[22px] leading-7 font-semibold">{f.money(a.balance)}</span>
              {a.lastStatement && <span className="text-[13px] text-muted">{t('banks.statement', { number: a.lastStatement.number, date: f.date(`${a.lastStatement.date}T12:00:00Z`) })}</span>}
            </button>
          );
        })}
      </div>
      <p className="m-0 -mt-2 text-[13px] text-muted">{accountId ? t('banks.accountFiltered') : t('banks.accountAll')}</p>
      {kpis.isPending && <KpiStripSkeleton />}
      {k && (
        <KpiStrip
          label={t('banks.kpiLabel')}
          items={[
            { label: t('banks.kpi.open'), value: String(k.open), sub: t('banks.kpi.openSplit', { incoming: k.openIncoming, outgoing: k.openOutgoing }), tone: k.open ? 'warn' : 'success' },
            { label: t('banks.kpi.suggested'), value: String(k.withSuggestion), sub: t('banks.kpi.suggestedSub') },
            { label: t('banks.kpi.matchedMonth'), value: String(k.matchedThisMonth), sub: t('banks.kpi.matchedMonthSub') },
            {
              label: t('banks.kpi.lastStatement'),
              value: k.lastStatementDate ? f.date(`${k.lastStatementDate}T12:00:00Z`) : '—',
              sub: lastStatement ? t('banks.kpi.lastStatementSub', { number: lastStatement.number, currency: lastStatement.account.currency }) : undefined,
            },
          ]}
        />
      )}
      <Chips
        label={t('banks.tabsLabel')}
        value={tab}
        onChange={(k) => set('tab', k === 'open' ? null : k)}
        items={[
          { key: 'open', label: t('banks.tabs.open'), count: nOpen },
          { key: 'matched', label: t('banks.tabs.matched'), count: items.length - nOpen },
          { key: 'all', label: t('banks.tabs.all'), count: items.length },
        ]}
      />
      <div className={`${card} overflow-x-auto`}>
        <table className={table}>
          <caption className="sr-only">{t('banks.tableCaption')}</caption>
          <thead>
            <tr>
              <th scope="col" className={th}>
                {t('banks.cols.date')}
              </th>
              <th scope="col" className={th}>
                {t('banks.cols.counterparty')}
              </th>
              <th scope="col" className={th}>
                {t('banks.cols.reference')}
              </th>
              <th scope="col" className={`${th} text-right`}>
                {t('banks.cols.amount')}
              </th>
              <th scope="col" className={th}>
                {t('banks.cols.suggestion')}
              </th>
              <th scope="col" className={th}>
                <span className="sr-only">{t('banks.cols.action')}</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {shown.map((x) => {
              const a = acc(x.accountId);
              return (
                <tr key={x.id} data-testid="bank-row" className="hover:bg-surface-sunken">
                  <td className={`${td} tabular whitespace-nowrap`}>{f.date(`${x.date}T12:00:00Z`)}</td>
                  <td className={td}>
                    <button type="button" className="border-0 bg-transparent p-0 text-left font-semibold text-link hover:underline" onClick={() => set('tx', x.id)}>
                      {x.counterparty}
                    </button>
                    {a && <div className="text-[12.5px] text-muted">{`${a.currency} · ${a.bankName}`}</div>}
                  </td>
                  <td className={`${td} id-mono`}>{x.reference}</td>
                  <td className={`${td} tabular text-right font-semibold whitespace-nowrap ${isOut(x) ? '' : 'text-success-ink'}`}>
                    {signed(x)}
                    <span className="sr-only"> {t(isOut(x) ? 'banks.outgoing' : 'banks.incoming')}</span>
                  </td>
                  <td className={td}>
                    {x.suggestion ? (
                      <>
                        <span className="flex flex-wrap items-center gap-1.5">
                          <span className="id-mono font-semibold">{x.suggestion.documentNumber}</span>
                          <Pill tone={confidenceTone[x.suggestion.confidence]}>{t(`banks.confidence.${x.suggestion.confidence}`)}</Pill>
                        </span>
                        <div className="text-[12.5px] text-muted">{reasons(x)}</div>
                      </>
                    ) : x.matched ? (
                      <span className="id-mono text-muted">{x.matched.targetNumber}</span>
                    ) : (
                      <span className="text-[13px] text-warn-ink">{t('banks.noSuggestion')}</span>
                    )}
                  </td>
                  <td className={`${td} text-right whitespace-nowrap`}>
                    {x.state !== 'open' ? (
                      <Pill tone="success">{t(x.state === 'matched' ? 'banks.matched' : 'banks.recorded')}</Pill>
                    ) : x.suggestion && matchAction(x) && canWrite ? (
                      <Button size="sm" variant="soft" onClick={() => match(x)} aria-label={t('banks.matchAria', { counterparty: x.counterparty, document: x.suggestion.documentNumber })}>
                        {t('banks.match')}
                      </Button>
                    ) : null}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
        {tx.isSuccess && shown.length === 0 && (
          <p role="status" className="m-0 px-5 py-8 text-center text-muted">
            {tab === 'open' ? t('banks.emptyOpen') : t('banks.empty')}
          </p>
        )}
      </div>
      {open && <TxDrawer tx={open} account={acc(open.accountId)} canWrite={canWrite} onClose={() => set('tx', null)} />}
    </>
  );
}

function TxDrawer({ tx: x, account, canWrite, onClose }: { tx: BankTransaction; account: BankAccount | undefined; canWrite: boolean; onClose: () => void }) {
  const { t } = useTranslation();
  const f = useFormat();
  const reasons = useReasons();
  const toast = useToast();
  const errText = useErrorText();
  const action = useBankAction();
  const out = isOut(x);
  const asCost = out && x.state === 'open' && !matchAction(x);
  const costTypes = useCodeListItems(asCost ? 'costTypes' : null);
  const [costType, setCostType] = useState('');
  const [description, setDescription] = useState([x.counterparty, x.description || x.reference].filter(Boolean).join(' · '));
  const chosenCost = costType || costTypes.data?.find((c) => c.active)?.code || '';
  return (
    <Drawer
      open
      onOpenChange={(o) => !o && onClose()}
      title={x.counterparty}
      testId="bank-drawer"
      header={
        <div className="flex flex-col gap-1">
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="m-0 text-lg font-semibold">{x.counterparty}</h2>
            <Pill tone={x.state === 'open' ? 'warn' : 'success'}>{t(x.state === 'open' ? 'banks.unmatched' : x.state === 'matched' ? 'banks.matched' : 'banks.recorded')}</Pill>
          </div>
          <p className={`tabular m-0 text-lg font-semibold ${out ? '' : 'text-success-ink'}`}>{`${out ? '' : '+'}${f.money(x.amount)}`}</p>
        </div>
      }
      footer={
        canWrite &&
        x.state === 'open' && (
          <div className="flex flex-wrap items-center justify-end gap-2">
            {asCost && (
              <Button
                size="sm"
                variant="secondary"
                aria-disabled={!chosenCost || action.isPending || undefined}
                onClick={() =>
                  chosenCost &&
                  action.mutate(
                    { tx: x, action: 'record-cost', costTypeCode: chosenCost, description: description.trim() || x.counterparty },
                    {
                      onSuccess: () => {
                        toast(t('banks.toast.recordedCost', { type: costTypes.data?.find((c) => c.code === chosenCost)?.name ?? chosenCost }), 'success');
                        onClose();
                      },
                      onError: (e) => toast(errText(e), 'error'),
                    },
                  )
                }
              >
                {t('banks.recordCost')}
              </Button>
            )}
            {x.suggestion && matchAction(x) && (
              <Button
                size="sm"
                aria-disabled={action.isPending || undefined}
                onClick={() =>
                  action.mutate(
                    { tx: x, action: matchAction(x)! },
                    {
                      onSuccess: () => {
                        toast(t('banks.toast.matched', { amount: f.money(x.amount), document: x.suggestion?.documentNumber ?? '' }), 'success');
                        onClose();
                      },
                      onError: (e) => toast(errText(e), 'error'),
                    },
                  )
                }
              >
                {t('banks.matchWith', { document: x.suggestion.documentNumber })}
              </Button>
            )}
          </div>
        )
      }
    >
      <div className="flex flex-col gap-4">
        <KeyValues
          items={[
            [t('banks.cols.date'), f.date(`${x.date}T12:00:00Z`)],
            [t('banks.drawer.account'), account ? `${account.bankName} · ${account.number}` : '—'],
            [t('banks.cols.reference'), x.reference || '—'],
            [t('banks.drawer.description'), x.description || '—'],
            [t('banks.drawer.counterpartyAccount'), x.counterpartyAccount ? <span className="id-mono">{x.counterpartyAccount}</span> : '—'],
            ...(x.matched ? ([[t('banks.drawer.matchedTo'), x.state === 'recordedAsCost' ? t('banks.drawer.cost', { type: x.matched.targetNumber }) : x.matched.targetNumber]] as [string, string][]) : []),
          ]}
        />
        <SectionTitle>{t('banks.drawer.suggestion')}</SectionTitle>
        {x.suggestion ? (
          <div className="flex flex-col gap-1 rounded-lg bg-surface-2 px-3.5 py-3 text-[13.5px]">
            <span className="id-mono font-semibold">{x.suggestion.documentNumber}</span>
            <span>
              {x.suggestion.counterparty} · <span className="tabular">{f.money(x.suggestion.amount)}</span>
            </span>
            <span className="text-muted">
              {t(`banks.confidence.${x.suggestion.confidence}`)} · {reasons(x)}
            </span>
            {!matchAction(x) && <span className="text-muted">{t('banks.drawer.matchElsewhere')}</span>}
          </div>
        ) : (
          x.state === 'open' && <Note>{t(out ? 'banks.drawer.noSuggestionCost' : 'banks.drawer.noSuggestion')}</Note>
        )}
        {asCost && canWrite && (
          <label className="flex flex-col gap-1.5 text-[13px] font-medium">
            {t('banks.drawer.costType')}
            <select value={chosenCost} onChange={(e) => setCostType(e.target.value)} className="h-9 rounded-lg border border-input-border bg-surface px-3 text-sm text-ink">
              {(costTypes.data ?? [])
                .filter((c) => c.active)
                .map((c) => (
                  <option key={c.id} value={c.code}>
                    {c.code} · {c.name}
                  </option>
                ))}
            </select>
          </label>
        )}
        {asCost && canWrite && (
          <label className="flex flex-col gap-1.5 text-[13px] font-medium">
            {t('banks.drawer.costDescription')}
            <Input value={description} onChange={(e) => setDescription(e.target.value)} />
          </label>
        )}
      </div>
    </Drawer>
  );
}

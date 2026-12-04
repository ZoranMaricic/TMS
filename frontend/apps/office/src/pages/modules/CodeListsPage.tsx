import { errorProps, useAddCodeItem, useCodeListItems, useCodeLists, useMe, useUpdateCodeItem, type CodeListKey, type CodeListSummary } from '@tms/api-client';
import { Button, cn, Dialog, Field, Input, PageSkeleton, Pill, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { ModuleHeader, QueryGate } from '../../components/module/ModuleKit';
import { card, table, td, th, useErrorText } from '../../lib/moduleKit';
import { useFormat } from '../../lib/useFormat';

/** Same rule as the backend catalog: letters, digits, dash, dot, underscore; at most 20. */
const CODE_RE = /^[A-Za-z0-9._-]{1,20}$/;
const norm = (s: string) => s.toLowerCase().replace(/đ/g, 'dj').normalize('NFD').replace(/[̀-ͯ]/g, '');

export function CodeListsPage() {
  const { t } = useTranslation();
  const lists = useCodeLists();
  const [params, setParams] = useSearchParams();
  return (
    <div className="flex flex-col gap-5">
      <title>{`${t('codeLists.title')} · TMS`}</title>
      <ModuleHeader title={t('codeLists.title')} subtitle={t('codeLists.subtitle')} />
      <QueryGate query={lists}>
        {(all) => {
          const current = all.find((l) => l.code === params.get('list')) ?? all[0];
          return current ? <CodeListsView all={all} current={current} onPick={(k) => setParams({ list: k })} /> : null;
        }}
      </QueryGate>
    </div>
  );
}

function CodeListsView({ all, current, onPick }: { all: CodeListSummary[]; current: CodeListSummary; onPick: (k: CodeListKey) => void }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const errText = useErrorText();
  const me = useMe();
  const canWrite = !!me.data?.permissions.includes('users.manage');
  const items = useCodeListItems(current.code);
  const update = useUpdateCodeItem(current.code);
  const [search, setSearch] = useState('');
  const [adding, setAdding] = useState(false);
  const q = norm(search.trim());
  const rows = (items.data ?? []).filter((i) => !q || norm(`${i.code} ${i.name} ${i.extra ?? ''}`).includes(q));
  const title = t(`codeLists.lists.${current.code}`, { defaultValue: current.code });
  const extraLabel = current.extraLabelCode ? t(`codeLists.extra.${current.extraLabelCode}`, { defaultValue: current.extraLabelCode }) : null;

  return (
    <div className="flex flex-wrap items-start gap-5">
      <nav aria-label={t('codeLists.title')} className="flex max-w-[280px] flex-[1_1_220px] flex-col gap-0.5">
        {all.map((l) => {
          const on = l.code === current.code;
          return (
            <button
              key={l.code}
              type="button"
              aria-current={on ? 'page' : undefined}
              onClick={() => {
                onPick(l.code);
                setSearch('');
              }}
              className={cn('flex h-9 items-center gap-2 rounded-lg border-0 px-3 text-left text-[13.5px]', on ? 'bg-primary-soft font-semibold text-primary-ink' : 'bg-transparent text-ink hover:bg-surface-2')}
            >
              <span className="flex-1">{t(`codeLists.lists.${l.code}`, { defaultValue: l.code })}</span>
              <span className={cn('tabular text-xs', on ? 'text-primary-ink' : 'text-muted')}>{l.itemCount}</span>
            </button>
          );
        })}
      </nav>
      <section aria-label={title} className="flex min-w-0 flex-[999_1_520px] flex-col gap-3">
        <div className="flex flex-wrap items-center gap-3">
          <h2 className="m-0 text-lg font-semibold">{title}</h2>
          <span className="text-[13px] text-muted">{t('codeLists.count', { count: rows.length })}</span>
          <span className="flex-1" />
          <label htmlFor="code-q" className="sr-only">
            {t('codeLists.searchLabel')}
          </label>
          <Input id="code-q" type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t('codeLists.searchPlaceholder')} className="w-[min(260px,100%)]" />
          {canWrite && (
            <Button size="sm" onClick={() => setAdding(true)}>
              {t('codeLists.add')}
            </Button>
          )}
        </div>
        {items.isPending ? (
          <PageSkeleton rows={4} />
        ) : (
          <div className={`${card} overflow-x-auto`}>
            <table className={table}>
              <caption className="sr-only">{title}</caption>
              <thead>
                <tr>
                  <th scope="col" className={th}>
                    {t('codeLists.cols.code')}
                  </th>
                  <th scope="col" className={th}>
                    {t('codeLists.cols.name')}
                  </th>
                  {extraLabel && (
                    <th scope="col" className={th}>
                      {extraLabel}
                    </th>
                  )}
                  <th scope="col" className={`${th} text-right`}>
                    {t('codeLists.cols.usage')}
                  </th>
                  <th scope="col" className={th}>
                    {t('codeLists.cols.status')}
                  </th>
                </tr>
              </thead>
              <tbody>
                {rows.map((i) => (
                  <tr key={i.id} data-testid="code-row" className={i.active ? '' : 'text-muted'}>
                    <td className={`${td} id-mono`}>{i.code}</td>
                    <td className={td}>{i.name}</td>
                    {extraLabel && <td className={td}>{i.extra ?? '—'}</td>}
                    <td className={`${td} tabular text-right`}>{i.usageCount ? t('codeLists.used', { count: i.usageCount, n: f.number(i.usageCount) }) : t('codeLists.unused')}</td>
                    <td className={td}>
                      {canWrite ? (
                        <button
                          type="button"
                          role="switch"
                          aria-checked={i.active}
                          aria-label={t(i.active ? 'codeLists.deactivate' : 'codeLists.activate', { name: i.name })}
                          onClick={() =>
                            update.mutate(
                              { ...i, active: !i.active },
                              { onSuccess: () => toast(t(i.active ? 'codeLists.toast.deactivated' : 'codeLists.toast.activated', { name: i.name }), 'success'), onError: (e) => toast(errText(e), 'error') },
                            )
                          }
                          className="inline-flex items-center gap-2 border-0 bg-transparent p-0 text-[13px] font-medium text-ink"
                        >
                          <span aria-hidden="true" className={cn('relative inline-block h-5 w-9 rounded-full transition-colors', i.active ? 'bg-primary' : 'bg-input-border')}>
                            <span className={cn('absolute top-0.5 h-4 w-4 rounded-full bg-white shadow transition-[left]', i.active ? 'left-[18px]' : 'left-0.5')} />
                          </span>
                          {t(i.active ? 'codeLists.active' : 'codeLists.inactive')}
                        </button>
                      ) : (
                        <Pill tone={i.active ? 'success' : 'muted'}>{t(i.active ? 'codeLists.active' : 'codeLists.inactive')}</Pill>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            {rows.length === 0 && (
              <p role="status" className="m-0 px-5 py-8 text-center text-muted">
                {t('codeLists.empty')}
              </p>
            )}
          </div>
        )}
      </section>
      {adding && <NewItemDialog list={current} onClose={() => setAdding(false)} />}
    </div>
  );
}

function NewItemDialog({ list, onClose }: { list: CodeListSummary; onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const add = useAddCodeItem(list.code);
  const [form, setForm] = useState({ code: '', name: '', extra: '' });
  const [errors, setErrors] = useState<{ code?: string; name?: string; form?: string }>({});
  const listName = t(`codeLists.lists.${list.code}`, { defaultValue: list.code });
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) => {
    setForm((x) => ({ ...x, [k]: e.target.value }));
    setErrors((x) => ({ ...x, [k]: undefined, form: undefined }));
  };
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('codeLists.form.title', { list: listName })}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          const code = form.code.trim();
          const next = { code: !code ? t('codeLists.form.codeRequired') : CODE_RE.test(code) ? undefined : t('codeLists.form.codeInvalid'), name: form.name.trim() ? undefined : t('codeLists.form.nameRequired') };
          if (next.code || next.name) return setErrors(next);
          add.mutate(
            { code: form.code.trim(), name: form.name.trim(), extra: form.extra.trim() || null },
            {
              onSuccess: () => {
                toast(t('codeLists.toast.added', { name: form.name.trim(), list: listName }), 'success');
                onClose();
              },
              onError: (x) => {
                const p = errorProps(x);
                if (p.code === 'code_exists') setErrors({ code: t('codeLists.form.codeTaken', { code: form.code.trim() }) });
                else if (p.code === 'invalid_code') setErrors({ code: t('codeLists.form.codeInvalid') });
                else setErrors({ form: t(`common:errors.${p.code ?? 'unknown'}`, { ...(p.params ?? {}), defaultValue: t('common:errors.unknown') }) });
              },
            },
          );
        }}
      >
        <Field label={t('codeLists.cols.code')} error={errors.code}>
          {(p) => <Input {...p} value={form.code} onChange={set('code')} placeholder={t('codeLists.form.codePlaceholder')} autoComplete="off" />}
        </Field>
        <Field label={t('codeLists.cols.name')} error={errors.name}>
          {(p) => <Input {...p} value={form.name} onChange={set('name')} autoComplete="off" />}
        </Field>
        {list.extraLabelCode && (
          <Field label={t(`codeLists.extra.${list.extraLabelCode}`, { defaultValue: list.extraLabelCode })} hint={t('codeLists.form.optional')}>
            {(p) => <Input {...p} value={form.extra} onChange={set('extra')} autoComplete="off" />}
          </Field>
        )}
        {errors.form && (
          <p role="alert" className="m-0 text-[13px] text-warn-ink">
            {errors.form}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={add.isPending || undefined}>
            {t('codeLists.form.save')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

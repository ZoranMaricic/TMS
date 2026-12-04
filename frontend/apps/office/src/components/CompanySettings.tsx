import { errorProps, useIssuerProfile, useSaveIssuerProfile, useSaveTaxRate, useTaxRates, type IssuerProfile, type TaxRate } from '@tms/api-client';
import { Button, Card, CardTitle, ErrorState, Field, Input, Skeleton, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useFormat } from '../lib/useFormat';

const selectClass = 'box-border h-10 w-full rounded-lg border border-input bg-surface px-2.5 font-[inherit] text-sm text-ink';
const EMPTY: Omit<TaxRate, 'version'> = { code: '', kind: 'standard', percent: 20, legalBasisCode: null, appliesToInternationalTransport: false, isDomesticDefault: false, isActive: true };

function IssuerForm({ profile }: { profile: IssuerProfile }) {
  const { t } = useTranslation();
  const toast = useToast();
  const save = useSaveIssuerProfile();
  const [p, setP] = useState(profile);
  const field = (k: keyof IssuerProfile) => (props: { id: string }) => (
    <Input {...props} value={(p[k] as string | null) ?? ''} onChange={(e) => setP({ ...p, [k]: e.target.value || null })} />
  );
  return (
    <form
      className="grid grid-cols-1 gap-3 md:grid-cols-2"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate({ ...p, name: p.name || profile.name }, { onSuccess: () => toast(t('company.saved')) });
      }}
    >
      <Field label={t('company.name')}>{field('name')}</Field>
      <Field label={t('company.taxId')}>{field('taxId')}</Field>
      <Field label={t('company.address')} className="md:col-span-2">
        {field('address')}
      </Field>
      <Field label={t('company.registrationNumber')}>{field('registrationNumber')}</Field>
      <Field label={t('company.bankAccount')}>{field('bankAccount')}</Field>
      <Field label={t('company.documentLanguage')} hint={t('company.documentLanguageHint')}>
        {(props) => (
          <select {...props} value={p.documentLanguage} onChange={(e) => setP({ ...p, documentLanguage: e.target.value as 'sr' | 'en' })} className={selectClass}>
            <option value="sr">{t('invoice.pdfLanguage.sr')}</option>
            <option value="en">{t('invoice.pdfLanguage.en')}</option>
          </select>
        )}
      </Field>
      {save.isError && <ErrorState className="md:col-span-2" {...errorProps(save.error)} />}
      <div className="md:col-span-2">
        <Button type="submit" aria-disabled={save.isPending}>
          {t('company.save')}
        </Button>
      </div>
    </form>
  );
}

function TaxRateForm({ initial, isNew, onDone }: { initial: Omit<TaxRate, 'version'> & { version: number | null }; isNew: boolean; onDone: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const save = useSaveTaxRate();
  const [r, setR] = useState(initial);
  return (
    <form
      className="grid grid-cols-2 gap-3 rounded-lg border border-border p-3 md:grid-cols-4"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate({ rate: r, isNew }, { onSuccess: () => (toast(t('company.taxSaved', { code: r.code })), onDone()) });
      }}
    >
      <Field label={t('company.taxCode')}>{(p) => <Input {...p} readOnly={!isNew} value={r.code} onChange={(e) => setR({ ...r, code: e.target.value })} />}</Field>
      <Field label={t('company.taxKind')}>
        {(p) => (
          <select {...p} value={r.kind} onChange={(e) => setR({ ...r, kind: e.target.value as TaxRate['kind'] })} className={selectClass}>
            {(['standard', 'reduced', 'exempt'] as const).map((k) => (
              <option key={k} value={k}>
                {t(`tax.kindName.${k}`)}
              </option>
            ))}
          </select>
        )}
      </Field>
      <Field label={t('company.taxPercent')}>{(p) => <Input {...p} inputMode="decimal" value={String(r.percent)} onChange={(e) => setR({ ...r, percent: Number(e.target.value.replace(',', '.')) || 0 })} />}</Field>
      <Field label={t('company.legalBasis')}>{(p) => <Input {...p} value={r.legalBasisCode ?? ''} onChange={(e) => setR({ ...r, legalBasisCode: e.target.value || null })} />}</Field>
      <label className="col-span-2 flex items-center gap-2 text-[13px]">
        <input type="checkbox" checked={r.appliesToInternationalTransport} onChange={(e) => setR({ ...r, appliesToInternationalTransport: e.target.checked })} />
        {t('company.international')}
      </label>
      <label className="flex items-center gap-2 text-[13px]">
        <input type="checkbox" checked={r.isDomesticDefault} onChange={(e) => setR({ ...r, isDomesticDefault: e.target.checked })} />
        {t('company.domesticDefault')}
      </label>
      <label className="flex items-center gap-2 text-[13px]">
        <input type="checkbox" checked={r.isActive} onChange={(e) => setR({ ...r, isActive: e.target.checked })} />
        {t('company.active')}
      </label>
      {save.isError && <ErrorState className="col-span-2 md:col-span-4" {...errorProps(save.error)} />}
      <div className="col-span-2 flex gap-2 md:col-span-4">
        <Button type="submit" size="md" aria-disabled={save.isPending || !r.code}>
          {t('company.saveTax')}
        </Button>
        <Button size="md" variant="secondary" onClick={onDone}>
          {t('common:cancel')}
        </Button>
      </div>
    </form>
  );
}

/** Company print settings and tax rates (accounting). */
export function CompanySettings() {
  const { t } = useTranslation();
  const f = useFormat();
  const issuer = useIssuerProfile();
  const rates = useTaxRates();
  const [editing, setEditing] = useState<string | null>(null);
  return (
    <>
      <Card className="flex max-w-3xl flex-col gap-3">
        <CardTitle>{t('company.title')}</CardTitle>
        {issuer.isPending ? <Skeleton className="h-32" /> : issuer.isError ? <ErrorState {...errorProps(issuer.error)} /> : <IssuerForm profile={issuer.data} />}
      </Card>
      <Card className="flex max-w-3xl flex-col gap-3">
        <CardTitle>{t('company.taxRates')}</CardTitle>
        <p className="m-0 text-xs text-muted">{t('company.taxRatesHint')}</p>
        {rates.isPending ? (
          <Skeleton className="h-24" />
        ) : rates.isError ? (
          <ErrorState {...errorProps(rates.error)} />
        ) : (
          <ul className="m-0 flex list-none flex-col gap-2 p-0">
            {rates.data.map((r) => (
              <li key={r.code}>
                {editing === r.code ? (
                  <TaxRateForm initial={r} isNew={false} onDone={() => setEditing(null)} />
                ) : (
                  <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border px-3 py-2 text-[13px]">
                    <div>
                      <span className="font-semibold">{t(`tax.kind.${r.kind}`, { percent: f.number(r.percent) })}</span> · <code>{r.code}</code>
                      <div className="text-xs text-muted">
                        {[r.isDomesticDefault && t('company.domesticDefault'), r.appliesToInternationalTransport && t('company.international'), !r.isActive && t('company.inactive'), r.legalBasisCode && t(`tax.basis.${r.legalBasisCode}`, { defaultValue: r.legalBasisCode })]
                          .filter(Boolean)
                          .join(' · ')}
                      </div>
                    </div>
                    <Button size="sm" variant="secondary" onClick={() => setEditing(r.code)}>
                      {t('company.edit')}
                    </Button>
                  </div>
                )}
              </li>
            ))}
          </ul>
        )}
        {editing === '__new' ? (
          <TaxRateForm initial={{ ...EMPTY, version: null }} isNew onDone={() => setEditing(null)} />
        ) : (
          <div>
            <Button size="md" variant="soft" onClick={() => setEditing('__new')}>
              {t('company.addTax')}
            </Button>
          </div>
        )}
      </Card>
    </>
  );
}

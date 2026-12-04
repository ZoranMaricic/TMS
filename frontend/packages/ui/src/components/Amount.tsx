import { Popover } from 'radix-ui';
import { useTranslation } from 'react-i18next';
import { formatAmount, formatMoney, toLocale, type Money } from '../lib/format';
import { cn } from '../lib/cn';

export type AmountSource = 'estimate' | 'contracted' | 'actual';

/** Displays money in the current locale. */
export function MoneyText({ money, className, fractionDigits }: { money: Money; className?: string; fractionDigits?: number }) {
  const { i18n } = useTranslation();
  return <span className={cn('tabular whitespace-nowrap', className)}>{formatMoney(money, toLocale(i18n.language), fractionDigits)}</span>;
}

/** Plain localized amount without currency. */
export function AmountText({ amount, className }: { amount: string; className?: string }) {
  const { i18n } = useTranslation();
  return <span className={cn('tabular whitespace-nowrap', className)}>{formatAmount(amount, toLocale(i18n.language))}</span>;
}

export function SourceBadge({ source, className }: { source: AmountSource; className?: string }) {
  const { t } = useTranslation('common');
  return (
    <span
      data-source={source}
      className={cn(
        'inline-flex rounded-[10px] px-2 py-0.5 text-xs font-semibold',
        source === 'estimate' ? 'bg-warn-soft text-warn-ink' : source === 'actual' ? 'bg-primary-soft text-primary-ink' : 'bg-surface-2 text-ink',
        className,
      )}
    >
      {t(`amountSource.${source}`)}
    </span>
  );
}

/**
 * "Amount with origin": value + currency + source label; when `parts` are given the value is a button
 * that opens the breakdown "300 + 900 + 40 = 1.240".
 */
export function AmountWithSource({
  money,
  source,
  parts,
  className,
  valueClassName,
}: {
  money: Money;
  source?: AmountSource;
  parts?: string[];
  className?: string;
  valueClassName?: string;
}) {
  const { t, i18n } = useTranslation('common');
  const locale = toLocale(i18n.language);
  const value = formatMoney(money, locale);
  const breakdown = parts?.length ? `${parts.map((p) => formatAmount(p, locale, 0)).join(' + ')} = ${formatAmount(money.amount, locale, 0)}` : null;
  return (
    <span className={cn('inline-flex flex-wrap items-baseline gap-2', className)}>
      {breakdown ? (
        <Popover.Root>
          <Popover.Trigger
            className={cn('tabular cursor-pointer border-0 bg-transparent p-0 text-left text-inherit underline decoration-dotted underline-offset-4', valueClassName)}
          >
            {value}
          </Popover.Trigger>
          <Popover.Portal>
            <Popover.Content
              sideOffset={6}
              className="z-50 rounded-lg bg-tooltip px-3 py-2 text-xs text-tooltip-fg shadow-pop"
            >
              <span className="tabular">{breakdown}</span>
              {source && <span className="ml-2 opacity-80">· {t(`amountSource.${source}`)}</span>}
              <Popover.Arrow className="fill-tooltip" />
            </Popover.Content>
          </Popover.Portal>
        </Popover.Root>
      ) : (
        <span className={cn('tabular', valueClassName)}>{value}</span>
      )}
      {source && <SourceBadge source={source} />}
    </span>
  );
}

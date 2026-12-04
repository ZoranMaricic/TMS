import { Button, cn } from '@tms/ui';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ICON } from '../lib/icons';
import { Icon } from './Icon';

/** Copies `value`; the label names what is copied. "Copied" is announced politely. */
export function CopyButton({ value, what, className, showLabel = false }: { value: string; what: string; className?: string; showLabel?: boolean }) {
  const { t } = useTranslation();
  const [done, setDone] = useState(false);
  useEffect(() => {
    if (!done) return;
    const id = setTimeout(() => setDone(false), 2000);
    return () => clearTimeout(id);
  }, [done]);
  return (
    <>
      <Button
        type="button"
        variant="secondary"
        size="sm"
        className={cn(!showLabel && 'w-8 px-0', className)}
        aria-label={showLabel ? undefined : t('copy.label', { what })}
        title={showLabel ? undefined : t('copy.label', { what })}
        onClick={() =>
          void navigator.clipboard.writeText(value).then(
            () => setDone(true),
            () => setDone(false),
          )
        }
      >
        <Icon d={done ? ICON.check : ICON.copy} className={done ? 'text-success-ink' : 'text-muted'} />
        {showLabel && (done ? t('copy.done') : t('copy.short'))}
      </Button>
      <span role="status" className="sr-only">
        {done ? t('copy.copied', { what }) : ''}
      </span>
    </>
  );
}

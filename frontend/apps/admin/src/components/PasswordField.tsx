import { Button, Field, Input, cn } from '@tms/ui';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { generatePassword, passwordStrength } from '../lib/ui';
import { CopyButton } from './CopyButton';

const TONE = { empty: '', weak: 'text-danger-ink', fair: 'text-warn-ink', strong: 'text-success-ink' } as const;
const BARS = { empty: 0, weak: 1, fair: 2, strong: 3 } as const;

/**
 * New-password input with a strength hint (in words, not only colour) and an optional "Generate" that fills a
 * random password and shows it with a Copy button, so it can be handed over once.
 */
export function PasswordField({
  label,
  value,
  onChange,
  error,
  generated,
  onGenerated,
  allowGenerate = true,
}: {
  label: string;
  value: string;
  onChange: (v: string) => void;
  error?: string;
  generated: boolean;
  onGenerated: (g: boolean) => void;
  allowGenerate?: boolean;
}) {
  const { t } = useTranslation();
  const hintId = useId();
  const s = passwordStrength(value);
  return (
    <div className="flex flex-col gap-1.5">
      <Field label={label} error={error}>
        {(p) => (
          <div className="flex gap-2">
            <Input
              {...p}
              aria-describedby={[p['aria-describedby'], hintId].filter(Boolean).join(' ')}
              type={generated ? 'text' : 'password'}
              autoComplete="new-password"
              spellCheck={false}
              className={cn('flex-1', generated && 'id-mono')}
              value={value}
              readOnly={generated}
              onChange={(e) => onChange(e.target.value)}
            />
            {generated && <CopyButton value={value} what={label} />}
            {allowGenerate && (
              <Button
                type="button"
                variant="secondary"
                size="md"
                onClick={() => {
                  if (generated) {
                    onGenerated(false);
                    onChange('');
                  } else {
                    onChange(generatePassword());
                    onGenerated(true);
                  }
                }}
              >
                {generated ? t('password.typeOwn') : t('password.generate')}
              </Button>
            )}
          </div>
        )}
      </Field>
      <div id={hintId} className="flex items-center gap-2 text-[12.5px]" aria-live="polite">
        <span aria-hidden="true" className="flex gap-1">
          {[1, 2, 3].map((i) => (
            <i key={i} className={cn('inline-block h-1.5 w-6 rounded-full bg-border', i <= BARS[s] && (s === 'weak' ? 'bg-danger' : s === 'fair' ? 'bg-warn' : 'bg-success'))} />
          ))}
        </span>
        <span className={cn('text-muted', TONE[s])}>{generated ? t('password.generatedHint') : t(`password.strength.${s}`)}</span>
      </div>
    </div>
  );
}

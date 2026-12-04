import { useRef, type KeyboardEvent } from 'react';
import { cn } from '../lib/cn';

export interface SegmentedOption<T extends string> {
  value: T;
  label: string;
  /** Short visible text; full label becomes accessible name. */
  short?: string;
}

/** Radio-group style segmented control with roving focus (arrow keys). */
export function Segmented<T extends string>({
  label,
  value,
  options,
  onChange,
  tone = 'surface',
  className,
  testId,
}: {
  label: string;
  value: T;
  options: SegmentedOption<T>[];
  onChange: (v: T) => void;
  tone?: 'surface' | 'chrome';
  className?: string;
  testId?: string;
}) {
  const refs = useRef<(HTMLButtonElement | null)[]>([]);
  const idx = options.findIndex((o) => o.value === value);
  const onKey = (e: KeyboardEvent) => {
    const delta = e.key === 'ArrowRight' || e.key === 'ArrowDown' ? 1 : e.key === 'ArrowLeft' || e.key === 'ArrowUp' ? -1 : 0;
    if (!delta) return;
    e.preventDefault();
    const next = (idx + delta + options.length) % options.length;
    onChange(options[next]!.value);
    refs.current[next]?.focus();
  };
  return (
    <div
      role="radiogroup"
      aria-label={label}
      data-testid={testId}
      onKeyDown={onKey}
      className={cn('inline-flex gap-1 rounded-lg p-[3px]', tone === 'chrome' ? 'bg-chrome-2' : 'bg-surface-2', className)}
    >
      {options.map((o, i) => {
        const checked = o.value === value;
        return (
          <button
            key={o.value}
            ref={(el) => {
              refs.current[i] = el;
            }}
            type="button"
            role="radio"
            aria-checked={checked}
            aria-label={o.short ? o.label : undefined}
            tabIndex={checked ? 0 : -1}
            onClick={() => onChange(o.value)}
            className={cn(
              'min-h-8 flex-1 rounded-md border-0 px-3 text-[13px]',
              tone === 'chrome'
                ? checked
                  ? 'bg-chrome-strong/95 font-semibold text-[#1c1917]'
                  : 'bg-transparent text-chrome-ink hover:text-chrome-strong'
                : checked
                  ? 'bg-surface font-semibold text-ink shadow-[0_1px_2px_rgba(0,0,0,.08)]'
                  : 'bg-transparent text-muted hover:text-ink',
            )}
          >
            {o.short ?? o.label}
          </button>
        );
      })}
    </div>
  );
}

import { forwardRef, useId, type InputHTMLAttributes, type ReactNode, type TextareaHTMLAttributes } from 'react';
import { cn } from '../lib/cn';

export const inputClass =
  'box-border h-9 w-full rounded-lg border border-input bg-surface px-3 font-[inherit] text-sm text-ink read-only:bg-surface-sunken aria-invalid:border-2 aria-invalid:border-warn';

export const Input = forwardRef<HTMLInputElement, InputHTMLAttributes<HTMLInputElement>>(function Input({ className, ...p }, ref) {
  return <input ref={ref} className={cn(inputClass, className)} {...p} />;
});

export const Textarea = forwardRef<HTMLTextAreaElement, TextareaHTMLAttributes<HTMLTextAreaElement>>(function Textarea(
  { className, ...p },
  ref,
) {
  return (
    <textarea
      ref={ref}
      className={cn('box-border w-full resize-y rounded-lg border border-input bg-surface px-3 py-2 font-[inherit] text-sm text-ink', className)}
      {...p}
    />
  );
});

/**
 * Label + control + optional hint/error, wired with aria-describedby / aria-invalid.
 * `children` is a render function receiving the a11y props.
 */
export function Field({
  label,
  error,
  hint,
  className,
  children,
}: {
  label: ReactNode;
  error?: string;
  hint?: string;
  className?: string;
  children: (props: { id: string; 'aria-invalid'?: true; 'aria-describedby'?: string }) => ReactNode;
}) {
  const id = useId();
  const errId = `${id}-err`;
  const hintId = `${id}-hint`;
  const describedBy = [error ? errId : null, hint ? hintId : null].filter(Boolean).join(' ') || undefined;
  return (
    <div className={cn('flex flex-col gap-1.5 text-[13px] font-medium', error && 'text-warn-ink', className)}>
      <label htmlFor={id}>{label}</label>
      {children({ id, 'aria-invalid': error ? true : undefined, 'aria-describedby': describedBy })}
      {error && (
        <span id={errId} className="font-medium">
          {error}
        </span>
      )}
      {hint && !error && (
        <span id={hintId} className="text-xs font-normal text-muted">
          {hint}
        </span>
      )}
    </div>
  );
}

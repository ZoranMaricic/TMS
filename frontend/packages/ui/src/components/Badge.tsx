import { cva, type VariantProps } from 'class-variance-authority';
import type { HTMLAttributes } from 'react';
import { cn } from '../lib/cn';

export const badgeVariants = cva('inline-flex items-center gap-1.5 rounded-xl text-[12.5px] font-semibold whitespace-nowrap', {
  variants: {
    variant: {
      neutral: 'bg-surface-2 text-ink',
      info: 'bg-primary-soft text-primary-ink',
      solid: 'bg-primary text-primary-fg',
      warn: 'bg-warn-soft text-warn-ink',
      danger: 'bg-danger-soft text-danger-ink',
      success: 'bg-success-soft text-success-ink',
      progress: 'bg-info-soft text-info-ink',
      muted: 'bg-surface-2 text-muted',
      outline: 'border border-border text-ink',
    },
    size: { sm: 'px-2 py-0.5', md: 'h-6 px-[9px]' },
  },
  defaultVariants: { variant: 'neutral', size: 'md' },
});

export interface BadgeProps extends HTMLAttributes<HTMLSpanElement>, VariantProps<typeof badgeVariants> {}

export function Badge({ className, variant, size, ...props }: BadgeProps) {
  return <span className={cn(badgeVariants({ variant, size }), className)} {...props} />;
}

export type PillTone = 'neutral' | 'progress' | 'success' | 'muted' | 'danger' | 'warn' | 'info';

/**
 * Status pill: a dot plus the status word. Colour only reinforces the word (WCAG 1.4.1),
 * so the label is always visible text.
 */
export function Pill({ tone = 'neutral', strike, className, children, ...props }: HTMLAttributes<HTMLSpanElement> & { tone?: PillTone; strike?: boolean }) {
  return (
    <span className={cn(badgeVariants({ variant: tone, size: 'md' }), strike && 'line-through', className)} {...props}>
      <i aria-hidden="true" className="inline-block h-1.5 w-1.5 rounded-full bg-current" />
      {children}
    </span>
  );
}

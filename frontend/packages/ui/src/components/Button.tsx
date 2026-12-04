import { cva, type VariantProps } from 'class-variance-authority';
import { Slot } from 'radix-ui';
import { forwardRef, type ButtonHTMLAttributes, type MouseEvent } from 'react';
import { cn } from '../lib/cn';

export const buttonVariants = cva(
  'inline-flex items-center justify-center gap-2 whitespace-nowrap font-semibold transition-colors select-none disabled:cursor-not-allowed aria-disabled:cursor-not-allowed',
  {
    variants: {
      variant: {
        primary:
          'bg-primary text-primary-fg shadow-[0_1px_2px_rgba(0,0,0,.1)] hover:bg-primary-hover hover:text-primary-fg aria-disabled:bg-disabled aria-disabled:text-disabled-fg disabled:bg-disabled disabled:text-disabled-fg',
        secondary:
          'bg-surface text-ink border border-border font-medium hover:bg-surface-2 hover:text-ink aria-disabled:text-muted disabled:text-muted',
        soft: 'bg-surface text-link border border-primary-border hover:bg-primary-soft hover:text-link aria-disabled:text-muted disabled:text-muted',
        warn: 'bg-surface text-ink border border-warn-border font-medium hover:bg-warn-soft hover:text-ink',
        ghost: 'bg-transparent text-link hover:bg-primary-soft p-0 h-auto',
        chrome: 'bg-chrome-2 text-chrome-strong hover:bg-chrome-2/80 hover:text-chrome-strong',
        quiet: 'bg-transparent text-muted font-medium hover:bg-surface-2 hover:text-ink',
      },
      size: {
        sm: 'h-8 px-3 text-[13px] rounded-lg',
        md: 'h-9 px-3.5 text-sm rounded-lg',
        lg: 'h-9 px-3.5 text-sm rounded-lg',
        xl: 'h-11 px-4 text-sm rounded-[10px]',
        touch: 'h-12 px-4 text-[15px] rounded-[10px]',
        action: 'h-[60px] px-5 text-lg font-bold rounded-[14px] w-full',
        icon: 'h-11 w-11 rounded-[10px] text-lg',
      },
    },
    defaultVariants: { variant: 'primary', size: 'lg' },
  },
);

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement>, VariantProps<typeof buttonVariants> {
  asChild?: boolean;
}

/**
 * Button. Prefer `aria-disabled` over `disabled` for actions whose reason must stay
 * focusable and readable (WCAG 4.1.2): clicks are swallowed while aria-disabled is true.
 */
export const Button = forwardRef<HTMLButtonElement, ButtonProps>(function Button(
  { className, variant, size, asChild, onClick, type, ...props },
  ref,
) {
  const Comp = asChild ? Slot.Root : 'button';
  const ariaDisabled = props['aria-disabled'] === true || props['aria-disabled'] === 'true';
  const handleClick = (e: MouseEvent<HTMLButtonElement>) => {
    if (ariaDisabled) {
      e.preventDefault();
      return;
    }
    onClick?.(e);
  };
  return (
    <Comp
      ref={ref}
      type={asChild ? undefined : (type ?? 'button')}
      className={cn(buttonVariants({ variant, size }), className)}
      onClick={handleClick}
      {...props}
    />
  );
});

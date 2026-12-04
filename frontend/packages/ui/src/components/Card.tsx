import { forwardRef, type HTMLAttributes } from 'react';
import { cn } from '../lib/cn';

export const Card = forwardRef<HTMLElement, HTMLAttributes<HTMLElement> & { as?: 'section' | 'div' | 'aside' | 'article' }>(
  function Card({ className, as: As = 'section', ...props }, ref) {
    return (
      <As
        ref={ref as never}
        className={cn('min-w-0 rounded-xl border border-border bg-surface px-5 py-[18px]', className)}
        {...props}
      />
    );
  },
);

export function CardTitle({ className, ...props }: HTMLAttributes<HTMLHeadingElement>) {
  return <h2 className={cn('m-0 text-base font-semibold', className)} {...props} />;
}

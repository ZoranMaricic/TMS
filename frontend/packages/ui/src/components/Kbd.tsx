import type { ReactNode } from 'react';
import { cn } from '../lib/cn';

export function Kbd({ children, className, onPrimary }: { children: ReactNode; className?: string; onPrimary?: boolean }) {
  return (
    <kbd
      className={cn(
        'inline-flex items-center rounded-[5px] border px-1.5 font-sans text-xs font-normal leading-[18px]',
        onPrimary ? 'border-white/40 text-primary-fg/85' : 'border-border text-muted',
        className,
      )}
    >
      {children}
    </kbd>
  );
}

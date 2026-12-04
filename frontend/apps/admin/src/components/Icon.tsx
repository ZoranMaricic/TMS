import { cn } from '@tms/ui';

export function Icon({ d, size = 16, className, strokeWidth = 1.8 }: { d: string; size?: number; className?: string; strokeWidth?: number }) {
  return (
    <svg aria-hidden="true" width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={strokeWidth} strokeLinecap="round" strokeLinejoin="round" className={cn('flex-none', className)}>
      <path d={d} />
    </svg>
  );
}


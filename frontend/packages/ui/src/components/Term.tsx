import { Tooltip } from 'radix-ui';
import { useId, type ReactNode } from 'react';

/**
 * Glossary term in context: a real, focusable button described by its definition (WCAG 2.1.1, 1.4.13).
 * The tooltip is hoverable, dismissable (Esc) and persistent while hovered/focused.
 */
export function InfoTip({ label, definition, children }: { label: string; definition: string; children?: ReactNode }) {
  const id = useId();
  return (
    <Tooltip.Provider delayDuration={150}>
      <Tooltip.Root>
        <Tooltip.Trigger asChild>
          <button
            type="button"
            aria-label={label}
            aria-describedby={id}
            className="inline-flex h-6 min-w-6 cursor-help items-center justify-center rounded border-0 bg-transparent px-1 text-link"
          >
            {children ?? 'ⓘ'}
          </button>
        </Tooltip.Trigger>
        <span id={id} hidden>
          {definition}
        </span>
        <Tooltip.Portal>
          <Tooltip.Content
            sideOffset={6}
            className="z-50 max-w-[360px] rounded-lg bg-tooltip px-3 py-2.5 text-xs leading-[1.45] text-tooltip-fg shadow-pop"
          >
            {definition}
            <Tooltip.Arrow className="fill-tooltip" />
          </Tooltip.Content>
        </Tooltip.Portal>
      </Tooltip.Root>
    </Tooltip.Provider>
  );
}

/** Underlined term with definition tooltip. */
export function Term({ term, definition }: { term: string; definition: string }) {
  const id = useId();
  return (
    <Tooltip.Provider delayDuration={150}>
      <Tooltip.Root>
        <Tooltip.Trigger asChild>
          <button
            type="button"
            aria-describedby={id}
            className="cursor-help border-0 bg-transparent p-0 text-inherit underline decoration-dotted underline-offset-4"
          >
            {term}
          </button>
        </Tooltip.Trigger>
        <span id={id} hidden>
          {definition}
        </span>
        <Tooltip.Portal>
          <Tooltip.Content sideOffset={6} className="z-50 max-w-[320px] rounded-lg bg-tooltip px-3 py-2 text-xs text-tooltip-fg shadow-pop">
            {definition}
            <Tooltip.Arrow className="fill-tooltip" />
          </Tooltip.Content>
        </Tooltip.Portal>
      </Tooltip.Root>
    </Tooltip.Provider>
  );
}

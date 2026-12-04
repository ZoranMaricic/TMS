import { cn } from '@tms/ui';
import { useRef, type KeyboardEvent, type PointerEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';

export interface Column<T> {
  id: string;
  label: string;
  /** default width in px */
  width: number;
  minWidth?: number;
  align?: 'right';
  /** always visible, cannot be hidden in the column chooser */
  required?: boolean;
  /** only shown when the server provides enriched list fields */
  needsEnriched?: boolean;
  render: (row: T) => ReactNode;
  /** plain text for CSV export */
  csv: (row: T) => string;
}

export interface Selection {
  selected: Set<string>;
  toggle: (id: string) => void;
  toggleAll: (ids: string[]) => void;
}

/**
 * Data table with user-chosen columns and resizable widths. Rows open a detail panel through the
 * first-column button (keyboard reachable); the row itself is also clickable for pointer users.
 */
export function ListTable<T>({
  rows,
  columns,
  widths,
  onWidth,
  rowKey,
  rowLabel,
  onOpen,
  activeId,
  selection,
  caption,
  empty,
  testId,
}: {
  rows: T[];
  columns: Column<T>[];
  widths: Record<string, number>;
  onWidth: (id: string, w: number) => void;
  rowKey: (r: T) => string;
  rowLabel: (r: T) => string;
  onOpen: (r: T) => void;
  activeId?: string | null;
  selection?: Selection;
  caption: string;
  empty: ReactNode;
  testId?: string;
}) {
  const { t } = useTranslation();
  const ids = rows.map(rowKey);
  const allSelected = !!selection && ids.length > 0 && ids.every((id) => selection.selected.has(id));
  const someSelected = !!selection && ids.some((id) => selection.selected.has(id));
  const w = (c: Column<T>) => widths[c.id] ?? c.width;
  const total = columns.reduce((s, c) => s + w(c), selection ? 44 : 0);

  return (
    <div className="overflow-x-auto rounded-xl border border-border bg-surface" data-testid={testId}>
      <table className="w-full table-fixed border-separate border-spacing-0" style={{ minWidth: total }}>
        <caption className="sr-only">{caption}</caption>
        <colgroup>
          {selection && <col style={{ width: 44 }} />}
          {columns.map((c) => (
            <col key={c.id} style={{ width: w(c) }} />
          ))}
        </colgroup>
        <thead>
          <tr>
            {selection && (
              <th scope="col" className="sticky top-0 border-b border-border bg-surface-sunken px-3 py-2.5 text-left">
                <input
                  type="checkbox"
                  className="h-4 w-4 accent-primary"
                  aria-label={t('list.selectAll')}
                  checked={allSelected}
                  ref={(el) => {
                    if (el) el.indeterminate = someSelected && !allSelected;
                  }}
                  onChange={() => selection.toggleAll(ids)}
                />
              </th>
            )}
            {columns.map((c) => (
              <th
                key={c.id}
                scope="col"
                className={cn(
                  'relative sticky top-0 border-b border-border bg-surface-sunken px-3.5 py-2.5 text-left text-xs font-semibold whitespace-nowrap text-muted',
                  c.align === 'right' && 'text-right',
                )}
              >
                <span className="block truncate">{c.label}</span>
                <ResizeHandle label={c.label} width={w(c)} min={c.minWidth ?? 80} onChange={(v) => onWidth(c.id, v)} />
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => {
            const id = rowKey(r);
            const active = id === activeId;
            const checked = selection?.selected.has(id) ?? false;
            return (
              <tr
                key={id}
                onClick={(e) => {
                  if ((e.target as HTMLElement).closest('a,button,input,label')) return;
                  onOpen(r);
                }}
                className={cn('group cursor-pointer', active || checked ? '[&>td]:bg-primary-soft' : 'hover:[&>td]:bg-surface-sunken')}
                aria-selected={selection ? checked : undefined}
                data-testid="list-row"
              >
                {selection && (
                  <td className="border-b border-border-subtle px-3 py-[var(--rowpad,13px)] align-middle">
                    <input type="checkbox" className="h-4 w-4 accent-primary" aria-label={t('list.selectRow', { name: rowLabel(r) })} checked={checked} onChange={() => selection.toggle(id)} />
                  </td>
                )}
                {columns.map((c, i) => (
                  <td key={c.id} className={cn('min-w-0 overflow-hidden border-b border-border-subtle px-3.5 py-[var(--rowpad,13px)] align-middle', c.align === 'right' && 'text-right')}>
                    {i === 0 ? (
                      <button
                        type="button"
                        className="block w-full min-w-0 border-0 bg-transparent p-0 text-left"
                        aria-label={t('list.openDetail', { name: rowLabel(r) })}
                        aria-haspopup="dialog"
                        onClick={() => onOpen(r)}
                      >
                        {c.render(r)}
                      </button>
                    ) : (
                      c.render(r)
                    )}
                  </td>
                ))}
              </tr>
            );
          })}
        </tbody>
      </table>
      {rows.length === 0 && empty}
    </div>
  );
}

/** Column resize: drag with the pointer, or focus and use ←/→ (Shift = larger steps). */
function ResizeHandle({ label, width, min, onChange }: { label: string; width: number; min: number; onChange: (w: number) => void }) {
  const { t } = useTranslation();
  const start = useRef<{ x: number; w: number } | null>(null);
  const clamp = (v: number) => Math.max(min, Math.min(640, Math.round(v)));
  const down = (e: PointerEvent<HTMLDivElement>) => {
    e.preventDefault();
    e.currentTarget.setPointerCapture(e.pointerId);
    start.current = { x: e.clientX, w: width };
  };
  const move = (e: PointerEvent<HTMLDivElement>) => {
    if (start.current) onChange(clamp(start.current.w + e.clientX - start.current.x));
  };
  const up = () => {
    start.current = null;
  };
  const key = (e: KeyboardEvent<HTMLDivElement>) => {
    const step = e.shiftKey ? 48 : 16;
    if (e.key === 'ArrowRight') onChange(clamp(width + step));
    else if (e.key === 'ArrowLeft') onChange(clamp(width - step));
    else return;
    e.preventDefault();
  };
  return (
    <div
      role="separator"
      aria-orientation="vertical"
      aria-label={t('list.resize', { name: label })}
      aria-valuenow={width}
      aria-valuemin={min}
      aria-valuemax={640}
      tabIndex={0}
      onPointerDown={down}
      onPointerMove={move}
      onPointerUp={up}
      onKeyDown={key}
      className="absolute top-0 right-0 bottom-0 w-2 cursor-col-resize touch-none after:absolute after:top-2 after:right-[3px] after:bottom-2 after:w-0.5 after:rounded after:bg-transparent hover:after:bg-border-strong focus-visible:after:bg-primary"
    />
  );
}

import { screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../../test/render';
import en from '../../locales/en.json';
import sr from '../../locales/sr-Latn.json';
import { tr } from '../../../../../test/tr';
import { CapacityChart } from './CapacityChart';

const resources = { 'sr-Latn': sr, en };
const stops = [
  { code: 'A', palletsDelta: 8 },
  { code: 'B', palletsDelta: 6 },
  { code: 'C', palletsDelta: -6 },
  { code: 'D', palletsDelta: -8 },
];

describe('CapacityChart (planner segment capacity)', () => {
  it('draws one bar per segment and flags the over-capacity segment in text, not only colour', () => {
    renderWithProviders(<CapacityChart stops={stops} limit={13} />, { namespace: 'office', resources });
    const bars = screen.getAllByTestId('capacity-bar');
    expect(bars).toHaveLength(3);
    expect(bars.map((b) => b.dataset.over)).toEqual(['false', 'true', 'false']);
    expect(bars[1]).toHaveTextContent('14 / 13');
    expect(bars[0]).toHaveTextContent('8');
  });

  it('exposes the same data as an accessible table', () => {
    renderWithProviders(<CapacityChart stops={stops} limit={13} />, { namespace: 'office', resources });
    const table = screen.getByRole('table', { name: tr(sr, 'sr-Latn', 'dispatch.capacity.caption', { limit: 13 }) });
    const row = within(table).getByRole('row', { name: /B → C/ });
    expect(row).toHaveTextContent('14 / 13');
    expect(row).toHaveTextContent(tr(sr, 'sr-Latn', 'dispatch.capacity.over'));
  });

  it('shows no overload when the limit is respected', () => {
    renderWithProviders(<CapacityChart stops={stops} limit={14} />, { namespace: 'office', resources, language: 'en' });
    expect(screen.getAllByTestId('capacity-bar').every((b) => b.dataset.over === 'false')).toBe(true);
    expect(screen.getByRole('figure')).toHaveAccessibleName(tr(en, 'en', 'dispatch.capacity.caption', { limit: 14 }));
  });

  it('renders nothing for a trip without segments', () => {
    const { container } = renderWithProviders(<CapacityChart stops={[]} limit={13} />, { namespace: 'office', resources });
    expect(container.querySelector('figure')).toBeNull();
  });
});

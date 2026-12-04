import { screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import { tr } from '../../../../test/tr';
import en from '../i18n/locales/en.json';
import sr from '../i18n/locales/sr-Latn.json';
import { FlowBar, FlowLegend, FlowMiniBar, type FlowSegment } from './FlowBar';

const s = (key: string) => tr(sr, 'sr-Latn', key);

const segments: FlowSegment[] = [
  { key: 'billing', state: 'partial', label: 'billing-label', detail: 'billing-detail' },
  { key: 'plan', state: 'done', label: 'plan-label' },
  { key: 'execution', state: 'progress', label: 'execution-label' },
  { key: 'documents', state: 'problem', label: 'documents-label', detail: 'documents-detail' },
];

describe('FlowBar', () => {
  it('renders the four segments in fixed order with step numbers', () => {
    renderWithProviders(<FlowBar segments={segments} />);
    const region = screen.getByRole('region', { name: s('flow.label') });
    const titles = within(region)
      .getAllByText(/^\d · /)
      .map((n) => n.textContent);
    expect(titles).toEqual((['plan', 'execution', 'documents', 'billing'] as const).map((k, i) => `${i + 1} · ${s(`flow.segments.${k}`)}`));
  });

  it('never relies on colour alone: each status has a symbol and a spoken state', () => {
    renderWithProviders(<FlowBar segments={segments} />);
    expect(screen.getByTestId('flow-plan-status')).toHaveTextContent(`✓ ${s('flow.states.done')}: plan-label`);
    expect(screen.getByTestId('flow-execution-status')).toHaveTextContent(`● ${s('flow.states.progress')}: execution-label`);
    expect(screen.getByTestId('flow-documents-status')).toHaveTextContent(`! ${s('flow.states.problem')}: documents-label`);
    expect(screen.getByTestId('flow-billing-status')).toHaveTextContent(`◐ ${s('flow.states.partial')}: billing-label`);
  });

  it('marks the problem segment with the warning surface', () => {
    const { container } = renderWithProviders(<FlowBar segments={segments} />);
    const cards = [...container.querySelectorAll<HTMLElement>('[data-state]')].filter((el) => el.className !== 'contents');
    expect(cards).toHaveLength(4);
    expect(cards.find((c) => c.dataset.state === 'problem')!.className).toMatch(/bg-warn-soft/);
    expect(cards.find((c) => c.dataset.state === 'done')!.className).not.toMatch(/bg-warn-soft/);
  });

  it('translates segment names to English', () => {
    renderWithProviders(<FlowBar segments={segments} />, { language: 'en' });
    expect(screen.getByRole('region', { name: tr(en, 'en', 'flow.label') })).toHaveTextContent(`2 · ${tr(en, 'en', 'flow.segments.execution')}`);
    expect(screen.getByTestId('flow-documents-status')).toHaveTextContent(tr(en, 'en', 'flow.states.problem'));
  });
});

describe('FlowMiniBar and legend', () => {
  it('exposes every segment state in its accessible name', () => {
    renderWithProviders(
      <FlowMiniBar
        segments={[
          { key: 'plan', state: 'draft' },
          { key: 'execution', state: 'notStarted' },
          { key: 'documents', state: 'notStarted' },
          { key: 'billing', state: 'notStarted' },
        ]}
      />,
    );
    expect(screen.getByRole('img')).toHaveAccessibleName(
      (['plan', 'execution', 'documents', 'billing'] as const)
        .map((k, i) => `${s(`flow.segments.${k}`)}: ${s(`flow.states.${i === 0 ? 'draft' : 'notStarted'}`)}`)
        .join(', '),
    );
  });

  it('legend pairs colours with words and symbols', () => {
    renderWithProviders(<FlowLegend />);
    for (const st of ['done', 'progress', 'problem', 'notStarted']) expect(screen.getByText(s(`flow.states.${st}`))).toBeInTheDocument();
    expect(screen.getByText('!')).toBeInTheDocument();
  });
});

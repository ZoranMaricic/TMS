import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useTranslation } from 'react-i18next';
import { describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import { useFormatProbe } from './__probe';
import { tr } from '../../../../test/tr';
import en from '../i18n/locales/en.json';
import sr from '../i18n/locales/sr-Latn.json';
import { LanguageSwitcher } from './LanguageSwitcher';

function Probe() {
  const { t } = useTranslation('common');
  const money = useFormatProbe();
  return (
    <p>
      <span data-testid="label">{t('theme.label')}</span> <span data-testid="money">{money}</span>
    </p>
  );
}

describe('LanguageSwitcher', () => {
  it('starts in Serbian Latin and sets <html lang>', () => {
    renderWithProviders(
      <>
        <LanguageSwitcher />
        <Probe />
      </>,
    );
    expect(document.documentElement.lang).toBe('sr-Latn');
    expect(screen.getByTestId('label')).toHaveTextContent(tr(sr, 'sr-Latn', 'theme.label'));
    expect(screen.getByTestId('money')).toHaveTextContent('1.240,00 EUR');
  });

  it('switches to English: text, number format, html lang and persistence', async () => {
    renderWithProviders(
      <>
        <LanguageSwitcher />
        <Probe />
      </>,
    );
    await userEvent.click(screen.getByRole('radio', { name: 'English' }));
    expect(screen.getByTestId('label')).toHaveTextContent(tr(en, 'en', 'theme.label'));
    expect(screen.getByTestId('money')).toHaveTextContent('EUR 1,240.00');
    expect(document.documentElement.lang).toBe('en');
    expect(localStorage.getItem('tms-lang')).toBe('en');
  });

  it('restores a stored language', () => {
    localStorage.setItem('tms-lang', 'en');
    renderWithProviders(<LanguageSwitcher />, { language: undefined });
    expect(screen.getByRole('radio', { name: 'English' })).toHaveAttribute('aria-checked', 'true');
  });
});

import { describe, expect, it } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ThemeProvider } from '@mui/material/styles';
import { createAppTheme } from '@ncodegroup/identity-ui';
import { AppLayout } from './AppLayout.js';

describe('AppLayout', () => {
  it.each(['light', 'dark'] as const)('sets the page on one sheet in the %s theme', (mode) => {
    const theme = createAppTheme({ mode });
    render(
      <ThemeProvider theme={theme}>
        <AppLayout title="Tenants">
          <p data-testid="page">Rows</p>
        </AppLayout>
      </ThemeProvider>,
    );
    const sheet = screen.getByTestId('console-sheet');

    expect(sheet).toContainElement(screen.getByTestId('page'));
    expect(sheet).toHaveStyle({
      backgroundColor: theme.palette.instrument.sheet,
      borderTopColor: theme.palette.instrument.border,
      borderRadius: '14px',
    });
  });
});

import { describe, expect, it } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ThemeProvider } from '@mui/material/styles';
import { createAppTheme } from '../theme/createAppTheme.js';
import { Sheet } from './Sheet.js';

describe('Sheet', () => {
  it.each(['light', 'dark'] as const)('sets its content on one sheet in the %s theme', (mode) => {
    const theme = createAppTheme({ mode });
    render(
      <ThemeProvider theme={theme}>
        <Sheet testId="sheet">
          <p data-testid="content">Rows</p>
        </Sheet>
      </ThemeProvider>,
    );
    const sheet = screen.getByTestId('sheet');

    expect(sheet).toContainElement(screen.getByTestId('content'));
    expect(sheet).toHaveStyle({
      backgroundColor: theme.palette.instrument.sheet,
      borderTopColor: theme.palette.instrument.border,
      borderRadius: `${String(theme.instrument.radius.module)}px`,
    });
  });
});

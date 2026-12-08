import { describe, expect, it } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import { ThemeProvider } from '@mui/material/styles';
import { cssRgb } from '@ncodegroup/identity-test-support';
import { createAppTheme } from '../theme/createAppTheme.js';
import { Status } from './Status.js';

describe('Status', () => {
  it.each([
    ['success', 'CheckCircleIcon', 'success-mark'],
    ['warning', 'WarningIcon', 'warning-mark'],
    ['danger', 'ErrorIcon', 'danger-mark'],
    ['info', 'InfoIcon', 'info-mark'],
    ['off', 'RemoveIcon', 'text-muted'],
  ] as const)('sets a %s word beside its icon in its mark color', (kind, icon, mark) => {
    const theme = createAppTheme();
    render(
      <ThemeProvider theme={theme}>
        <Status kind={kind} testId="status">
          Active
        </Status>
      </ThemeProvider>,
    );
    const status = screen.getByTestId('status');

    expect(status).toHaveTextContent('Active');
    expect(status).toHaveAttribute('data-kind', kind);
    expect(getComputedStyle(within(status).getByTestId(icon)).color).toBe(
      cssRgb(theme.palette.instrument[mark]),
    );
  });

  it('sets the word at weight 500, in the secondary text color when the state is off', () => {
    const theme = createAppTheme();
    render(
      <ThemeProvider theme={theme}>
        <Status kind="off" testId="status">
          Disabled
        </Status>
      </ThemeProvider>,
    );
    const status = screen.getByTestId('status');

    expect(status).toHaveStyle({ fontWeight: '500' });
    expect(getComputedStyle(status).color).toBe(cssRgb(theme.palette.text.secondary));
  });
});

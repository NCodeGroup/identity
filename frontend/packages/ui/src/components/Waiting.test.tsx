import { describe, expect, it } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ThemeProvider } from '@mui/material/styles';
import { cssRgb } from '@ncodegroup/identity-test-support';
import { createAppTheme } from '../theme/createAppTheme.js';
import { Waiting } from './Waiting.js';

describe('Waiting', () => {
  it('says what is awaited in a status live region, with nothing that loops', () => {
    render(<Waiting>Loading clients</Waiting>);

    expect(screen.getByRole('status')).toHaveTextContent('Loading clients');
    expect(screen.queryByRole('progressbar')).not.toBeInTheDocument();
  });

  it('sets the word in the secondary text color', () => {
    const theme = createAppTheme();
    render(
      <ThemeProvider theme={theme}>
        <Waiting testId="waiting">Loading clients</Waiting>
      </ThemeProvider>,
    );

    expect(getComputedStyle(screen.getByTestId('waiting')).color).toBe(
      cssRgb(theme.palette.text.secondary),
    );
  });
});

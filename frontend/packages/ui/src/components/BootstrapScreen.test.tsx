import { describe, expect, it } from 'vitest';
import { render, screen } from '@testing-library/react';
import { BootstrapScreen } from './BootstrapScreen.js';

describe('BootstrapScreen', () => {
  it('says that the configuration is loading', () => {
    render(<BootstrapScreen />);

    expect(screen.getByRole('status')).toHaveTextContent('Loading configuration');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('shows why the configuration could not be loaded instead of the wait', () => {
    render(<BootstrapScreen error="The bootstrap document is invalid." />);

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Configuration error: The bootstrap document is invalid.',
    );
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('treats an empty error as still loading', () => {
    render(<BootstrapScreen error="" />);

    expect(screen.getByRole('status')).toHaveTextContent('Loading configuration');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});

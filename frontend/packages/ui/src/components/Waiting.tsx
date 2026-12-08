import type { ReactNode } from 'react';
import Typography from '@mui/material/Typography';

export type WaitingProps = {
  /** What is awaited, such as "Loading clients" or "Signing 2 of 5". */
  readonly children: ReactNode;
  /** The test id of the live region. */
  readonly testId?: string;
};

/**
 * Stateless wait: a word that says what is awaited, in `text-secondary`, in a live region a screen reader announces,
 * where the result will appear. Nothing loops, so a reader who asks for reduced motion loses nothing (NCode Brand's
 * ADR-1023).
 */
export function Waiting({ children, testId }: WaitingProps) {
  return (
    <Typography role="status" data-testid={testId} sx={{ color: 'text.secondary' }}>
      {children}
    </Typography>
  );
}

import type { ReactNode } from 'react';
import Box from '@mui/material/Box';
import instrument from '@ncodegroup/identity-brand/instrument.json';

export type SheetProps = {
  /** The page's data. */
  readonly children: ReactNode;
  /** The test id of the sheet. */
  readonly testId?: string;
};

/**
 * Stateless sheet that holds a page's data: `sheet` edged by a hairline `border`, with the module's radius (ADR-1516).
 */
export function Sheet({ children, testId }: SheetProps) {
  return (
    <Box
      data-testid={testId}
      sx={{
        p: 3,
        bgcolor: 'instrument.sheet',
        border: '1px solid',
        borderColor: 'instrument.border',
        borderRadius: `${String(instrument.radius.module)}px`,
      }}
    >
      {children}
    </Box>
  );
}

import type { ReactNode } from 'react';
import Box from '@mui/material/Box';
import CheckCircleIcon from '@mui/icons-material/CheckCircle';
import ErrorIcon from '@mui/icons-material/Error';
import InfoIcon from '@mui/icons-material/Info';
import RemoveIcon from '@mui/icons-material/Remove';
import WarningIcon from '@mui/icons-material/Warning';

/** The kind of a status, which picks its icon and the icon's color. */
export type StatusKind = 'success' | 'warning' | 'danger' | 'info' | 'off';

export type StatusProps = {
  readonly kind: StatusKind;
  /** The word that names the state, such as "Active" or "3 failed". */
  readonly children: ReactNode;
  /** The test id of the status. */
  readonly testId?: string;
};

const KINDS = {
  success: { Icon: CheckCircleIcon, mark: 'instrument.success-mark' },
  warning: { Icon: WarningIcon, mark: 'instrument.warning-mark' },
  danger: { Icon: ErrorIcon, mark: 'instrument.danger-mark' },
  info: { Icon: InfoIcon, mark: 'instrument.info-mark' },
  off: { Icon: RemoveIcon, mark: 'instrument.text-muted' },
} as const;

/**
 * Stateless status: a word at weight 500 beside the icon of its kind, the icon in its kind's mark color, so the word
 * and the icon carry the state and color never works alone; an `off` status sets its word in `text-secondary` (NCode
 * Brand's ADR-1023).
 */
export function Status({ kind, children, testId }: StatusProps) {
  const { Icon, mark } = KINDS[kind];
  return (
    <Box
      component="span"
      data-testid={testId}
      data-kind={kind}
      sx={{
        display: 'inline-flex',
        alignItems: 'center',
        gap: 0.5,
        fontWeight: 500,
        whiteSpace: 'nowrap',
        color: kind === 'off' ? 'text.secondary' : 'text.primary',
      }}
    >
      <Icon fontSize="small" sx={{ color: mark }} />
      {children}
    </Box>
  );
}

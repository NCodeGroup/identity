import type { ReactNode } from 'react';
import Box from '@mui/material/Box';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { Status, type StatusKind } from '@ncodegroup/identity-ui';

/** The lifecycle state of a single step in the flow walkthrough. */
export type StepStatus = 'idle' | 'active' | 'done' | 'error';

export type StepCardProps = {
  /** The 1-based step number shown in the leading badge. */
  readonly index: number;
  readonly title: string;
  readonly status: StepStatus;
  readonly description?: string;
  readonly children?: ReactNode;
};

const STATUS_LABEL: Record<StepStatus, string> = {
  idle: 'Pending',
  active: 'Ready',
  done: 'Done',
  error: 'Error',
};

const STATUS_KIND: Record<StepStatus, StatusKind> = {
  idle: 'off',
  active: 'info',
  done: 'success',
  error: 'danger',
};

/**
 * Stateless card for one step of the authorization-code + PKCE walkthrough: a numbered header, a status word, an
 * optional description, and arbitrary content (inputs, artifacts, actions) supplied by the container. Prop-driven so it
 * renders in isolation.
 */
export function StepCard({ index, title, status, description, children }: StepCardProps) {
  return (
    <Card variant="outlined" data-testid={`step-${index}`} data-status={status}>
      <CardContent>
        <Stack
          direction="row"
          spacing={1.5}
          sx={{ alignItems: 'center', mb: description ? 0.5 : 1 }}
        >
          <Typography component="span" sx={{ fontWeight: 600, color: 'text.secondary' }}>
            {index}
          </Typography>
          <Typography variant="h6" component="h2" sx={{ flexGrow: 1 }}>
            {title}
          </Typography>
          <Status kind={STATUS_KIND[status]}>{STATUS_LABEL[status]}</Status>
        </Stack>
        {description ? (
          <Typography sx={{ color: 'text.secondary', mb: 1.5 }}>{description}</Typography>
        ) : null}
        {children ? <Box>{children}</Box> : null}
      </CardContent>
    </Card>
  );
}

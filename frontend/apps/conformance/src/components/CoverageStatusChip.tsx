import type { CoverageStatus } from '@ncodegroup/identity-conformance-core';
import { Status, type StatusKind } from '@ncodegroup/identity-ui';

export type CoverageStatusChipProps = {
  readonly status: CoverageStatus;
};

const STATUS_META: Record<CoverageStatus, { label: string; kind: StatusKind }> = {
  implemented: { label: 'Implemented', kind: 'success' },
  partial: { label: 'Partial', kind: 'info' },
  missing: { label: 'Missing', kind: 'off' },
  'non-conformant': { label: 'Non-conformant', kind: 'danger' },
};

/** Stateless indicator: a {@link CoverageStatus} as a status, its word beside the icon of its kind. */
export function CoverageStatusChip({ status }: CoverageStatusChipProps) {
  const meta = STATUS_META[status];
  return (
    <Status kind={meta.kind} testId={`coverage-${status}`}>
      {meta.label}
    </Status>
  );
}

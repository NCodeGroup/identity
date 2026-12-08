import type { Severity } from '@ncodegroup/identity-conformance-core';
import { Status, type StatusKind } from '@ncodegroup/identity-ui';

export type SeverityChipProps = {
  readonly severity: Severity;
};

const SEVERITY_META: Record<Severity, { label: string; kind: StatusKind }> = {
  pass: { label: 'Pass', kind: 'success' },
  warn: { label: 'Warn', kind: 'warning' },
  fail: { label: 'Fail', kind: 'danger' },
};

/** Stateless severity indicator: an audit {@link Severity} as a status, its word beside the icon of its kind. */
export function SeverityChip({ severity }: SeverityChipProps) {
  const meta = SEVERITY_META[severity];
  return (
    <Status kind={meta.kind} testId={`severity-${severity}`}>
      {meta.label}
    </Status>
  );
}

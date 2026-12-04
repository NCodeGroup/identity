import type { CellResource } from '@ncodegroup/identity-api';
import { localTime } from './directoryFormat.js';

/**
 * A cell's position on the global directory's change feed (ADR-1537 decision 4): the control-plane cell writes the
 * feed, a workload cell reads it, and a cell whose position the directory does not report has none to show. There is no
 * staleness threshold: a cell is current when it has read the newest sequence and behind otherwise, each with the time
 * of its last read.
 *
 * This module is UI-free so the feed rules are unit-tested.
 */
export type CellFeedStatus =
  | { readonly kind: 'writer' }
  | { readonly kind: 'unreported' }
  | { readonly kind: 'never-read'; readonly latestSequence: number }
  | {
      readonly kind: 'current';
      readonly sequence: number;
      readonly readWhen: string | null;
    }
  | {
      readonly kind: 'behind';
      readonly sequence: number;
      readonly latestSequence: number;
      readonly readWhen: string | null;
    };

/** Derives where a cell stands on the change feed from its control-plane marker and its reported position. */
export function cellFeedStatus(
  cell: Pick<CellResource, 'isControlPlane' | 'feed'>,
): CellFeedStatus {
  if (cell.isControlPlane) {
    return { kind: 'writer' };
  }
  const { feed } = cell;
  if (feed === undefined) {
    return { kind: 'unreported' };
  }
  if (feed.sequence === null) {
    return { kind: 'never-read', latestSequence: feed.latestSequence };
  }
  if (feed.sequence === feed.latestSequence) {
    return { kind: 'current', sequence: feed.sequence, readWhen: feed.readWhen };
  }
  return {
    kind: 'behind',
    sequence: feed.sequence,
    latestSequence: feed.latestSequence,
    readWhen: feed.readWhen,
  };
}

/** The sentence that says where a cell stands on the change feed. */
export function describeCellFeed(status: CellFeedStatus): string {
  switch (status.kind) {
    case 'writer':
      return 'Writes the change feed and reads none.';
    case 'unreported':
      return 'No position reported.';
    case 'never-read':
      return `Never read; the feed is at sequence ${status.latestSequence}.`;
    case 'current':
      return `Current at sequence ${status.sequence}, last read ${readTime(status.readWhen)}.`;
    case 'behind':
      return `Behind at sequence ${status.sequence} of ${status.latestSequence}, last read ${readTime(status.readWhen)}.`;
  }
}

function readTime(readWhen: string | null): string {
  return readWhen === null ? 'at an unknown time' : localTime(readWhen);
}

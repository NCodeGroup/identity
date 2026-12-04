import { describe, expect, it } from 'vitest';
import { cellFeedStatus, describeCellFeed } from './cellFeed.js';

const readWhen = '2026-12-04T10:00:00Z';
const readTime = new Date('2026-12-04T10:00:00Z').toLocaleString();

describe('cellFeedStatus', () => {
  it('is the writer for the control-plane cell', () => {
    expect(cellFeedStatus({ isControlPlane: true })).toEqual({ kind: 'writer' });
  });

  it('is unreported when a workload cell has no feed position', () => {
    expect(cellFeedStatus({ isControlPlane: false })).toEqual({ kind: 'unreported' });
  });

  it('is never read when the cell has sent no sequence', () => {
    const feed = { sequence: null, readWhen: null, latestSequence: 9 };

    expect(cellFeedStatus({ isControlPlane: false, feed })).toEqual({
      kind: 'never-read',
      latestSequence: 9,
    });
  });

  it('is current when the cell has read the newest sequence', () => {
    const feed = { sequence: 5, readWhen, latestSequence: 5 };

    expect(cellFeedStatus({ isControlPlane: false, feed })).toEqual({
      kind: 'current',
      sequence: 5,
      readWhen,
    });
  });

  it('is behind when the cell has read an older sequence', () => {
    const feed = { sequence: 3, readWhen, latestSequence: 5 };

    expect(cellFeedStatus({ isControlPlane: false, feed })).toEqual({
      kind: 'behind',
      sequence: 3,
      latestSequence: 5,
      readWhen,
    });
  });
});

describe('describeCellFeed', () => {
  it('says the writer reads none', () => {
    expect(describeCellFeed({ kind: 'writer' })).toBe('Writes the change feed and reads none.');
  });

  it('says no position is reported', () => {
    expect(describeCellFeed({ kind: 'unreported' })).toBe('No position reported.');
  });

  it('says a cell never read and where the feed is', () => {
    expect(describeCellFeed({ kind: 'never-read', latestSequence: 9 })).toBe(
      'Never read; the feed is at sequence 9.',
    );
  });

  it('says a cell is current with its last read time', () => {
    expect(describeCellFeed({ kind: 'current', sequence: 5, readWhen })).toBe(
      `Current at sequence 5, last read ${readTime}.`,
    );
  });

  it('says a cell is behind with its last read time', () => {
    expect(describeCellFeed({ kind: 'behind', sequence: 3, latestSequence: 5, readWhen })).toBe(
      `Behind at sequence 3 of 5, last read ${readTime}.`,
    );
  });

  it('says the read time is unknown for a current cell', () => {
    expect(describeCellFeed({ kind: 'current', sequence: 5, readWhen: null })).toBe(
      'Current at sequence 5, last read at an unknown time.',
    );
  });

  it('says the read time is unknown for a cell that is behind', () => {
    expect(
      describeCellFeed({ kind: 'behind', sequence: 3, latestSequence: 5, readWhen: null }),
    ).toBe('Behind at sequence 3 of 5, last read at an unknown time.');
  });
});

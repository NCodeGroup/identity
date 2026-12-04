import { describe, expect, it } from 'vitest';
import { issuerList, localTime } from './directoryFormat.js';

describe('localTime', () => {
  it('shows a time in the browser locale', () => {
    expect(localTime('2026-12-04T10:00:00Z')).toBe(
      new Date('2026-12-04T10:00:00Z').toLocaleString(),
    );
  });
});

describe('issuerList', () => {
  it('shows a dash for no issuer', () => {
    expect(issuerList([])).toBe('—');
  });

  it('joins the issuers with commas', () => {
    expect(issuerList(['https://a.test', 'https://b.test'])).toBe('https://a.test, https://b.test');
  });
});

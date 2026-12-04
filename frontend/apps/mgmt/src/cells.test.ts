import { describe, expect, it } from 'vitest';
import { createAppStore } from '@ncodegroup/identity-store';
import type { BffRuntimeConfig, OpenIdRuntimeConfig } from '@ncodegroup/identity-config';
import { selectConfiguredCells, yesNo } from './cells.js';

const bff: BffRuntimeConfig = {
  kind: 'bff',
  apiBaseUrl: 'https://api.test',
  bff: { basePath: '/bff', antiforgeryHeader: { name: 'X-CSRF', value: '1' } },
  features: {},
};

const openId: OpenIdRuntimeConfig = {
  kind: 'openid',
  apiBaseUrl: 'https://api.test',
  issuer: 'https://issuer.test',
  authorizationEndpoint: 'https://issuer.test/authorize',
  tokenEndpoint: 'https://issuer.test/token',
  scopes: ['openid'],
  features: {},
};

function stateOf(runtime: BffRuntimeConfig | OpenIdRuntimeConfig) {
  return createAppStore({ config: { runtime } }).getState();
}

describe('selectConfiguredCells', () => {
  it('reads the cells a BFF runtime names', () => {
    expect(selectConfiguredCells(stateOf({ ...bff, cells: ['eu-1', 'us-1'] }))).toEqual([
      'eu-1',
      'us-1',
    ]);
  });

  it('reads no cells from a BFF runtime that names none', () => {
    const first = selectConfiguredCells(stateOf(bff));

    expect(first).toEqual([]);
    expect(selectConfiguredCells(stateOf(bff))).toBe(first);
  });

  it('reads no cells from a runtime that is not a BFF, the same value each time', () => {
    const state = stateOf(openId);
    const first = selectConfiguredCells(state);

    expect(first).toEqual([]);
    expect(selectConfiguredCells(state)).toBe(first);
    expect(selectConfiguredCells(stateOf(bff))).toBe(first);
  });
});

describe('yesNo', () => {
  it('shows true as Yes and false as No', () => {
    expect(yesNo(true)).toBe('Yes');
    expect(yesNo(false)).toBe('No');
  });
});

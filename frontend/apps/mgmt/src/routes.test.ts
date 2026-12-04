import { describe, expect, it } from 'vitest';
import { PLATFORM_SCOPE, teamScope, tenantScope } from '@ncodegroup/identity-api';
import {
  cellRoute,
  CELL_SURFACES,
  DEFAULT_ROUTE,
  HOME_ROUTE,
  parseRoute,
  platformRoute,
  platformCellRoute,
  PLATFORM_SURFACES,
  resolveRoute,
  routePath,
  routeScope,
  teamRoute,
  TEAM_SURFACES,
  tenantRoute,
  TENANT_SURFACES,
} from './routes.js';

describe('routePath', () => {
  it('formats the caller home as /home', () => {
    expect(routePath(HOME_ROUTE)).toBe('/home');
  });

  it('formats the platform surfaces without a scope segment', () => {
    expect(routePath(platformRoute('teams'))).toBe('/teams');
    expect(routePath(platformRoute('settings'))).toBe('/settings');
    expect(routePath(platformRoute('directory'))).toBe('/directory');
  });

  it('nests a team surface under its team', () => {
    expect(routePath(teamRoute('acme', 'usage'))).toBe('/teams/acme/usage');
    expect(routePath(teamRoute('acme', 'settings'))).toBe('/teams/acme/settings');
  });

  it('nests the encryption keys surface under its team', () => {
    expect(routePath(teamRoute('acme', 'encryption-keys'))).toBe('/teams/acme/encryption-keys');
    expect(parseRoute('/teams/acme/encryption-keys')).toEqual(teamRoute('acme', 'encryption-keys'));
  });

  it('nests the access surface under its team', () => {
    expect(routePath(teamRoute('acme', 'access'))).toBe('/teams/acme/access');
    expect(parseRoute('/teams/acme/access')).toEqual(teamRoute('acme', 'access'));
  });

  it('formats the platform clients surface as /clients', () => {
    expect(routePath(platformRoute('clients'))).toBe('/clients');
    expect(parseRoute('/clients')).toEqual(platformRoute('clients'));
  });

  it('formats the platform users surface as /users', () => {
    expect(routePath(platformRoute('users'))).toBe('/users');
    expect(parseRoute('/users')).toEqual(platformRoute('users'));
  });

  it('nests the users surface under its tenant', () => {
    expect(routePath(tenantRoute('acme', 'users'))).toBe('/tenants/acme/users');
    expect(parseRoute('/tenants/acme/users')).toEqual(tenantRoute('acme', 'users'));
  });

  it('nests the clients surface under its team', () => {
    expect(routePath(teamRoute('acme', 'clients'))).toBe('/teams/acme/clients');
    expect(parseRoute('/teams/acme/clients')).toEqual(teamRoute('acme', 'clients'));
  });

  it('nests the child teams surface under its team', () => {
    expect(routePath(teamRoute('acme', 'teams'))).toBe('/teams/acme/teams');
    expect(parseRoute('/teams/acme/teams')).toEqual(teamRoute('acme', 'teams'));
  });

  it('opens a team on its tenants by default', () => {
    expect(routePath(teamRoute('acme'))).toBe('/teams/acme/tenants');
  });

  it('percent-encodes the team id as a single segment', () => {
    expect(routePath(teamRoute('a/b c', 'tenants'))).toBe('/teams/a%2Fb%20c/tenants');
  });

  it('nests a tenant surface under its tenant', () => {
    expect(routePath(tenantRoute('acme', 'resource-servers'))).toBe(
      '/tenants/acme/resource-servers',
    );
  });

  it('nests the connections surface after resource-servers under its tenant', () => {
    expect(routePath(tenantRoute('acme', 'connections'))).toBe('/tenants/acme/connections');
    expect(parseRoute('/tenants/acme/connections')).toEqual(tenantRoute('acme', 'connections'));
    expect(TENANT_SURFACES.indexOf('connections')).toBe(
      TENANT_SURFACES.indexOf('resource-servers') + 1,
    );
  });

  it("nests each of the tenant's own surfaces under its tenant", () => {
    expect(routePath(tenantRoute('acme', 'secrets'))).toBe('/tenants/acme/secrets');
    expect(routePath(tenantRoute('acme', 'encryption-keys'))).toBe('/tenants/acme/encryption-keys');
    expect(routePath(tenantRoute('acme', 'usage'))).toBe('/tenants/acme/usage');
  });

  it('nests the access surface under its tenant', () => {
    expect(routePath(tenantRoute('acme', 'access'))).toBe('/tenants/acme/access');
    expect(parseRoute('/tenants/acme/access')).toEqual(tenantRoute('acme', 'access'));
  });

  it('opens a tenant on its clients by default', () => {
    expect(routePath(tenantRoute('acme'))).toBe('/tenants/acme/clients');
  });

  it('percent-encodes the tenant id as a single segment', () => {
    expect(routePath(tenantRoute('a/b c', 'grants'))).toBe('/tenants/a%2Fb%20c/grants');
  });

  it('nests a tenant surface under its cell', () => {
    expect(routePath(tenantRoute('acme', 'grants', 'eu-1'))).toBe(
      '/cells/eu-1/tenants/acme/grants',
    );
  });

  it('opens a tenant of a cell on its clients by default', () => {
    expect(routePath(tenantRoute('acme', undefined, 'eu-1'))).toBe(
      '/cells/eu-1/tenants/acme/clients',
    );
  });

  it('percent-encodes the cell as a single segment', () => {
    expect(routePath(tenantRoute('a/b c', 'grants', 'e/u 1'))).toBe(
      '/cells/e%2Fu%201/tenants/a%2Fb%20c/grants',
    );
  });

  it('formats the page of a cell with the cell percent-encoded as a single segment', () => {
    expect(routePath(platformCellRoute('e/u 1'))).toBe('/cells/e%2Fu%201');
  });
});

describe('TENANT_SURFACES', () => {
  it('lists the tenant encryption keys right after its secrets', () => {
    expect(TENANT_SURFACES.indexOf('encryption-keys')).toBe(TENANT_SURFACES.indexOf('secrets') + 1);
  });
});

describe('teamRoute', () => {
  it('rejects a blank team id', () => {
    expect(() => teamRoute('  ')).toThrow(/non-empty/);
  });
});

describe('platformCellRoute', () => {
  it('rejects a blank cell', () => {
    expect(() => platformCellRoute(' ')).toThrow('A cell must be a non-empty string.');
  });

  it('carries the cell it is given', () => {
    expect(platformCellRoute('eu-1')).toEqual({ kind: 'platformCell', cell: 'eu-1' });
  });
});

describe('tenantRoute', () => {
  it('rejects a blank tenant id', () => {
    expect(() => tenantRoute('  ')).toThrow(/non-empty/);
  });

  it('rejects a blank cell', () => {
    expect(() => tenantRoute('acme', 'grants', '  ')).toThrow(/non-empty/);
  });

  it('carries no cell without one', () => {
    expect(tenantRoute('acme', 'grants')).toEqual({
      kind: 'tenant',
      tenantId: 'acme',
      surface: 'grants',
    });
    expect('cell' in tenantRoute('acme', 'grants')).toBe(false);
  });

  it('carries the cell it is given', () => {
    expect(tenantRoute('acme', 'grants', 'eu-1')).toEqual({
      kind: 'tenant',
      tenantId: 'acme',
      surface: 'grants',
      cell: 'eu-1',
    });
  });
});

describe('parseRoute', () => {
  it.each(PLATFORM_SURFACES)('round-trips the platform %s surface', (surface) => {
    expect(parseRoute(routePath(platformRoute(surface)))).toEqual(platformRoute(surface));
  });

  it.each(TEAM_SURFACES)('round-trips the team %s surface', (surface) => {
    expect(parseRoute(routePath(teamRoute('acme', surface)))).toEqual(teamRoute('acme', surface));
  });

  it.each(TENANT_SURFACES)('round-trips the tenant %s surface', (surface) => {
    expect(parseRoute(routePath(tenantRoute('acme', surface)))).toEqual(
      tenantRoute('acme', surface),
    );
  });

  it.each(TENANT_SURFACES)('round-trips the tenant %s surface in a cell', (surface) => {
    expect(parseRoute(routePath(tenantRoute('acme', surface, 'eu-1')))).toEqual(
      tenantRoute('acme', surface, 'eu-1'),
    );
  });

  it('decodes a percent-encoded cell and tenant id', () => {
    expect(parseRoute('/cells/e%2Fu%201/tenants/a%2Fb%20c/grants')).toEqual(
      tenantRoute('a/b c', 'grants', 'e/u 1'),
    );
  });

  it('names the default surface for a tenant path of a cell without one', () => {
    expect(parseRoute('/cells/eu-1/tenants/acme')).toEqual(tenantRoute('acme', undefined, 'eu-1'));
  });

  it('tolerates a single trailing slash on a tenant path of a cell', () => {
    expect(parseRoute('/cells/eu-1/tenants/acme/grants/')).toEqual(
      tenantRoute('acme', 'grants', 'eu-1'),
    );
  });

  it('parses a cell path as the cell of the platform', () => {
    expect(parseRoute('/cells/eu-1')).toEqual(platformCellRoute('eu-1'));
    expect(parseRoute('/cells/eu-1/')).toEqual(platformCellRoute('eu-1'));
  });

  it('parses /home as the caller home', () => {
    expect(parseRoute('/home')).toEqual(HOME_ROUTE);
  });

  it('decodes a percent-encoded team id', () => {
    expect(parseRoute('/teams/a%2Fb%20c/usage')).toEqual(teamRoute('a/b c', 'usage'));
  });

  it('decodes a percent-encoded tenant id', () => {
    expect(parseRoute('/tenants/a%2Fb%20c/grants')).toEqual(tenantRoute('a/b c', 'grants'));
  });

  it('tolerates a single trailing slash', () => {
    expect(parseRoute('/settings/')).toEqual(platformRoute('settings'));
    expect(parseRoute('/teams/acme/usage/')).toEqual(teamRoute('acme', 'usage'));
    expect(parseRoute('/tenants/acme/grants/')).toEqual(tenantRoute('acme', 'grants'));
  });

  it('names the default surface for a team path without one', () => {
    expect(parseRoute('/teams/acme')).toEqual(teamRoute('acme'));
  });

  it('names the default surface for a tenant path without one', () => {
    expect(parseRoute('/tenants/acme')).toEqual(tenantRoute('acme'));
  });

  it.each([
    ['the bare origin', '/'],
    ['a relative path', 'teams'],
    ['an unknown platform surface', '/servers'],
    ['an unknown platform root', '/platform/x'],
    ['an unknown team surface', '/teams/acme/servers'],
    ['an unknown tenant surface', '/tenants/acme/servers'],
    ['a surface outside the teams root', '/settings/acme/usage'],
    ['a blank team id', '/teams/%20/tenants'],
    ['an empty team id', '/teams//tenants'],
    ['a malformed team percent-encoding', '/teams/%E0%A4%A/tenants'],
    ['extra team segments', '/teams/acme/tenants/web'],
    ['a blank tenant id', '/tenants/%20/clients'],
    ['an empty tenant id', '/tenants//clients'],
    ['a malformed percent-encoding', '/tenants/%E0%A4%A/clients'],
    ['extra segments', '/tenants/acme/clients/web'],
    ['a blank cell', '/cells/%20/tenants/acme/clients'],
    ['an empty cell', '/cells//tenants/acme/clients'],
    ['a malformed cell percent-encoding', '/cells/%E0%A4%A/tenants/acme/clients'],
    ['a blank cell without a tenant', '/cells/%20'],
    ['a cell with no tenant id', '/cells/eu-1/tenants'],
    ['a cell with a team path', '/cells/eu-1/teams/acme/tenants'],
    ['a cell with a platform surface', '/cells/eu-1/settings'],
    ['a blank tenant id in a cell', '/cells/eu-1/tenants/%20/clients'],
    ['an unknown tenant surface in a cell', '/cells/eu-1/tenants/acme/servers'],
    ['extra segments in a cell', '/cells/eu-1/tenants/acme/clients/web'],
  ])('names no route for %s', (_name, pathname) => {
    expect(parseRoute(pathname)).toBeNull();
  });
});

describe('resolveRoute', () => {
  it('keeps a canonical path', () => {
    expect(resolveRoute('/tenants/acme/grants')).toEqual({
      route: tenantRoute('acme', 'grants'),
      path: '/tenants/acme/grants',
    });
  });

  it('canonicalizes a path that names a route', () => {
    expect(resolveRoute('/tenants/acme').path).toBe('/tenants/acme/clients');
    expect(resolveRoute('/cells/eu-1/tenants/acme').path).toBe('/cells/eu-1/tenants/acme/clients');
    expect(resolveRoute('/teams/acme').path).toBe('/teams/acme/tenants');
  });

  it('falls back to the default route for a path that names none', () => {
    expect(resolveRoute('/nowhere')).toEqual({ route: DEFAULT_ROUTE, path: '/home' });
  });
});

describe('routeScope', () => {
  it('derives the platform scope from a platform route', () => {
    expect(routeScope(platformRoute('settings'))).toEqual(PLATFORM_SCOPE);
  });

  it('derives the platform scope from the route of a cell', () => {
    expect(routeScope(platformCellRoute('eu-1'))).toEqual(PLATFORM_SCOPE);
  });

  it('derives the team scope from a team route', () => {
    expect(routeScope(teamRoute('acme', 'usage'))).toEqual(teamScope('acme'));
  });

  it('derives the tenant scope from a tenant route', () => {
    expect(routeScope(tenantRoute('acme', 'settings'))).toEqual(tenantScope('acme'));
  });

  it('derives the same tenant scope whatever cell the tenant route names', () => {
    expect(routeScope(tenantRoute('acme', 'settings', 'eu-1'))).toEqual(tenantScope('acme'));
  });
});

describe('the cell route', () => {
  it('formats the cell surfaces under /cell and parses them back', () => {
    expect(routePath(cellRoute('admins'))).toBe('/cell/admins');
    for (const surface of CELL_SURFACES) {
      expect(parseRoute(routePath(cellRoute(surface)))).toEqual(cellRoute(surface));
    }
  });

  it('names no route for an unknown cell surface or a longer path', () => {
    expect(parseRoute('/cell')).toBeNull();
    expect(parseRoute('/cell/other')).toBeNull();
    expect(parseRoute('/cell/admins/x')).toBeNull();
  });
});

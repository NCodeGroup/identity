import { describe, expect, it } from 'vitest';
import type { CallerResource, TeamResource } from '@ncodegroup/identity-api';
import type { TenantInCell } from '@ncodegroup/identity-store';
import {
  permittedRoute,
  soleDestination,
  teamExit,
  tenantExit,
  toCallerAccess,
  type CallerAccess,
} from './access.js';
import { CELL_CONSOLE_KIND } from './consoleKind.js';
import {
  cellRoute,
  HOME_ROUTE,
  platformCellRoute,
  platformRoute,
  teamRoute,
  tenantRoute,
} from './routes.js';

const admin: CallerAccess = { isPlatformAdministrator: true, teamIds: [], tenants: [] };
const member: CallerAccess = { isPlatformAdministrator: false, teamIds: ['acme'], tenants: [] };

describe('toCallerAccess', () => {
  it('combines the caller with its teams and tenants', () => {
    const caller: CallerResource = {
      principalId: 'p1',
      isPlatformAdministrator: false,
      assignments: [],
      cellRoles: [],
    };
    const teams = [{ teamId: 'acme' }, { teamId: 'beta' }] as TeamResource[];
    const tenants = [{ tenantId: 'web' }, { tenantId: 'api', cell: 'eu' }] as TenantInCell[];

    expect(toCallerAccess(caller, teams, tenants)).toEqual({
      isPlatformAdministrator: false,
      teamIds: ['acme', 'beta'],
      tenants: [{ tenantId: 'web' }, { tenantId: 'api', cell: 'eu' }],
    });
  });

  it('carries the platform administrator flag', () => {
    const caller: CallerResource = {
      principalId: null,
      isPlatformAdministrator: true,
      assignments: [],
      cellRoles: [],
    };

    expect(toCallerAccess(caller, [], []).isPlatformAdministrator).toBe(true);
  });
});

describe('soleDestination', () => {
  it('is null when the caller has no destination', () => {
    expect(soleDestination({ ...admin, isPlatformAdministrator: false })).toBeNull();
  });

  it('is the platform team list for a lone platform administrator', () => {
    expect(soleDestination(admin)).toEqual(platformRoute('teams'));
  });

  it('is the team of a caller holding one team', () => {
    expect(soleDestination(member)).toEqual(teamRoute('acme'));
  });

  it('is the tenant of a caller holding one tenant', () => {
    expect(soleDestination({ ...member, teamIds: [], tenants: [{ tenantId: 'web' }] })).toEqual(
      tenantRoute('web'),
    );
  });

  it("is the cell of a caller's sole tenant", () => {
    expect(
      soleDestination({ ...member, teamIds: [], tenants: [{ tenantId: 'web', cell: 'eu' }] }),
    ).toEqual(tenantRoute('web', undefined, 'eu'));
  });

  it('is null when the caller has several destinations', () => {
    expect(soleDestination({ ...member, teamIds: ['acme', 'beta'] })).toBeNull();
    expect(soleDestination({ ...member, isPlatformAdministrator: true })).toBeNull();
  });
});

describe('teamExit', () => {
  it('leads to the platform while the access is unknown', () => {
    expect(teamExit(undefined)).toEqual({ route: platformRoute('teams'), label: 'Platform' });
  });

  it('leads a platform administrator to the platform', () => {
    expect(teamExit(admin)).toEqual({ route: platformRoute('teams'), label: 'Platform' });
  });

  it('leads any other caller home', () => {
    expect(teamExit(member)).toEqual({ route: HOME_ROUTE, label: 'Home' });
  });

  it("leads a child team to its parent's teams while the access is unknown", () => {
    expect(teamExit(undefined, 'acme')).toEqual({
      route: teamRoute('acme', 'teams'),
      label: 'Team',
    });
  });

  it("leads a platform administrator's child team to its parent's teams", () => {
    expect(teamExit(admin, 'acme')).toEqual({ route: teamRoute('acme', 'teams'), label: 'Team' });
  });

  it("leads a child team to its parent's teams for a caller with a role at the parent", () => {
    expect(teamExit(member, 'acme')).toEqual({ route: teamRoute('acme', 'teams'), label: 'Team' });
  });

  it('leads a child team home for a caller without a role at its parent', () => {
    const other: CallerAccess = {
      isPlatformAdministrator: false,
      teamIds: ['beta'],
      tenants: [],
    };
    expect(teamExit(other, 'acme')).toEqual({ route: HOME_ROUTE, label: 'Home' });
  });

  it('leads a top-level team where a team without a parent leads', () => {
    expect(teamExit(member, null)).toEqual(teamExit(member));
  });
});

describe('tenantExit', () => {
  it('leads to the team while the access is unknown', () => {
    expect(tenantExit(undefined, 'acme')).toEqual({
      route: teamRoute('acme', 'tenants'),
      label: 'Team',
    });
  });

  it('leads a platform administrator to the team', () => {
    expect(tenantExit(admin, 'acme')).toEqual({
      route: teamRoute('acme', 'tenants'),
      label: 'Team',
    });
  });

  it('leads a caller holding a role at the team to the team', () => {
    expect(tenantExit(member, 'acme')).toEqual({
      route: teamRoute('acme', 'tenants'),
      label: 'Team',
    });
  });

  it('leads a caller without a role at the team where a team leads', () => {
    expect(tenantExit(member, 'beta')).toEqual({ route: HOME_ROUTE, label: 'Home' });
  });

  it('leads where a team leads when the team is unknown', () => {
    expect(tenantExit(member, undefined)).toEqual({ route: HOME_ROUTE, label: 'Home' });
    expect(tenantExit(undefined, undefined)).toEqual({
      route: platformRoute('teams'),
      label: 'Platform',
    });
  });
});

describe('permittedRoute', () => {
  it('keeps a platform route while the access is unknown', () => {
    expect(permittedRoute(platformRoute('settings'), undefined)).toEqual(platformRoute('settings'));
  });

  it('keeps a platform route for a platform administrator', () => {
    expect(permittedRoute(platformRoute('settings'), admin)).toEqual(platformRoute('settings'));
  });

  it('replaces a platform route with home for any other caller', () => {
    expect(permittedRoute(platformRoute('settings'), member)).toEqual(HOME_ROUTE);
  });

  it('keeps a team route for any other caller', () => {
    expect(permittedRoute(teamRoute('acme'), member)).toEqual(teamRoute('acme'));
  });

  it('keeps a platform cell route while the access is unknown', () => {
    expect(permittedRoute(platformCellRoute('eu-1'), undefined)).toEqual(platformCellRoute('eu-1'));
  });

  it('keeps a platform cell route for a platform administrator', () => {
    expect(permittedRoute(platformCellRoute('eu-1'), admin)).toEqual(platformCellRoute('eu-1'));
  });

  it('replaces a platform cell route with home for a member without platform authority', () => {
    expect(permittedRoute(platformCellRoute('eu-1'), member)).toEqual(HOME_ROUTE);
  });
});

describe('permittedRoute in a cell console', () => {
  it('sends a platform or team route home and keeps a cell route', () => {
    expect(permittedRoute(platformRoute('teams'), undefined, CELL_CONSOLE_KIND)).toEqual(
      HOME_ROUTE,
    );
    expect(permittedRoute(teamRoute('acme'), undefined, CELL_CONSOLE_KIND)).toEqual(HOME_ROUTE);
    expect(permittedRoute(platformCellRoute('eu-1'), undefined, CELL_CONSOLE_KIND)).toEqual(
      HOME_ROUTE,
    );
    expect(permittedRoute(cellRoute('admins'), undefined, CELL_CONSOLE_KIND)).toEqual(
      cellRoute('admins'),
    );
  });

  it('sends a cell route home in a console that is not a cell console', () => {
    expect(permittedRoute(cellRoute('admins'), undefined)).toEqual(HOME_ROUTE);
    expect(permittedRoute(cellRoute('admins'), undefined, 'platform')).toEqual(HOME_ROUTE);
  });
});

import type { CallerResource, TeamResource } from '@ncodegroup/identity-api';
import type { TenantInCell } from '@ncodegroup/identity-store';
import { CELL_CONSOLE_KIND } from './consoleKind.js';
import { HOME_ROUTE, platformRoute, teamRoute, tenantRoute, type ConsoleRoute } from './routes.js';

/**
 * Where the signed-in caller holds authority (ADR-1465): whether it administers the platform, and the teams and
 * tenants at which it holds a role assignment. Authority stays per resource; the console only uses this to decide
 * where to send the caller and what its back controls lead to.
 *
 * This module is UI-free so the access rules are unit-tested.
 */
export type CallerAccess = {
  readonly isPlatformAdministrator: boolean;
  readonly teamIds: readonly string[];
  readonly tenants: readonly { readonly tenantId: string; readonly cell?: string }[];
};

/** A back control's destination and its label. */
export type ScopeExit = {
  readonly route: ConsoleRoute;
  readonly label: string;
};

/** Combines the caller's own resource with the teams and tenants it holds a role at. */
export function toCallerAccess(
  caller: CallerResource,
  teams: readonly TeamResource[],
  tenants: readonly TenantInCell[],
): CallerAccess {
  return {
    isPlatformAdministrator: caller.isPlatformAdministrator,
    teamIds: teams.map((team) => team.teamId),
    tenants: tenants.map((tenant) => ({
      tenantId: tenant.tenantId,
      ...(tenant.cell !== undefined && { cell: tenant.cell }),
    })),
  };
}

/**
 * The one place the caller can go, or `null` when it has none or more than one. The destinations are the platform's
 * team list for a platform administrator, each team and each tenant the caller holds a role at.
 */
export function soleDestination(access: CallerAccess): ConsoleRoute | null {
  const destinations: ConsoleRoute[] = [
    ...(access.isPlatformAdministrator ? [platformRoute('teams')] : []),
    ...access.teamIds.map((teamId) => teamRoute(teamId)),
    ...access.tenants.map(({ tenantId, cell }) => tenantRoute(tenantId, undefined, cell)),
  ];
  return destinations.length === 1 ? (destinations[0] ?? null) : null;
}

/**
 * Where a team's back control leads: for a child team, its parent's teams when the caller's access is unknown, the
 * caller administers the platform or holds a role at the parent; otherwise the platform for a platform administrator,
 * or while the caller's access is unknown; otherwise the caller's home.
 */
export function teamExit(
  access: CallerAccess | undefined,
  parentTeamId?: string | null | undefined,
): ScopeExit {
  if (
    typeof parentTeamId === 'string' &&
    parentTeamId !== '' &&
    (access === undefined ||
      access.isPlatformAdministrator ||
      access.teamIds.includes(parentTeamId))
  ) {
    return { route: teamRoute(parentTeamId, 'teams'), label: 'Team' };
  }
  if (access === undefined || access.isPlatformAdministrator) {
    return { route: platformRoute('teams'), label: 'Platform' };
  }
  return { route: HOME_ROUTE, label: 'Home' };
}

/**
 * Where a tenant's back control leads: its team when the caller's access is unknown, the caller administers the
 * platform or holds a role at that team; otherwise the same place a team's back control leads.
 */
export function tenantExit(
  access: CallerAccess | undefined,
  teamId: string | undefined,
): ScopeExit {
  if (
    teamId !== undefined &&
    (access === undefined || access.isPlatformAdministrator || access.teamIds.includes(teamId))
  ) {
    return { route: teamRoute(teamId, 'tenants'), label: 'Team' };
  }
  return teamExit(access);
}

/**
 * The route the caller may open: a platform route, or a cell of the platform, becomes the caller's home once its access
 * is known and it lacks platform authority; a cell console shows no platform or team surface, and a platform console no
 * cell surface, so those routes become the home; every other route is kept.
 */
export function permittedRoute(
  route: ConsoleRoute,
  access: CallerAccess | undefined,
  consoleKind?: string,
): ConsoleRoute {
  const isPlatformRoute = route.kind === 'platform' || route.kind === 'platformCell';
  if (consoleKind === CELL_CONSOLE_KIND && (isPlatformRoute || route.kind === 'team')) {
    return HOME_ROUTE;
  }
  if (consoleKind !== CELL_CONSOLE_KIND && route.kind === 'cell') {
    return HOME_ROUTE;
  }
  if (access !== undefined && !access.isPlatformAdministrator && isPlatformRoute) {
    return HOME_ROUTE;
  }
  return route;
}

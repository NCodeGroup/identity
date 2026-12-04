import { Fragment, lazy, Suspense, useEffect } from 'react';
import CircularProgress from '@mui/material/CircularProgress';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { useAppSelector, useGetTeamQuery, useGetTenantQuery } from '@ncodegroup/identity-store';
import { AppLayout } from './components/AppLayout.js';
import { permittedRoute, teamExit, tenantExit } from './access.js';
import { useCallerAccess } from './useCallerAccess.js';
import { useConsoleKind, useIsCellConsole } from './consoleKind.js';
import { TenantCellProvider } from './tenantCell.js';
import { announceSessionEnded, submitLogout } from './session.js';
import { useConsoleRoute, navigateTo } from './navigation.js';
import {
  HOME_ROUTE,
  platformCellRoute,
  platformRoute,
  routeScope,
  teamRoute,
  tenantRoute,
  type PlatformSurface,
  type TeamSurface,
  type TenantSurface,
} from './routes.js';

// Each surface's container is its own chunk, loaded when the surface is first visited (ADR-1151).
const HomePage = lazy(() =>
  import('./containers/HomePage.js').then((m) => ({ default: m.HomePage })),
);
const CellAdminsPage = lazy(() =>
  import('./containers/CellAdminsPage.js').then((m) => ({ default: m.CellAdminsPage })),
);
const TeamsPage = lazy(() =>
  import('./containers/TeamsPage.js').then((m) => ({ default: m.TeamsPage })),
);
const TeamDetailPage = lazy(() =>
  import('./containers/TeamDetailPage.js').then((m) => ({ default: m.TeamDetailPage })),
);
const PlatformSettingsPage = lazy(() =>
  import('./containers/PlatformSettingsPage.js').then((m) => ({
    default: m.PlatformSettingsPage,
  })),
);
const PlatformEncryptionKeysPage = lazy(() =>
  import('./containers/PlatformEncryptionKeysPage.js').then((m) => ({
    default: m.PlatformEncryptionKeysPage,
  })),
);
const CellsPage = lazy(() =>
  import('./containers/CellsPage.js').then((m) => ({ default: m.CellsPage })),
);
const CellPage = lazy(() =>
  import('./containers/CellPage.js').then((m) => ({ default: m.CellPage })),
);
const DirectoryPage = lazy(() =>
  import('./containers/DirectoryPage.js').then((m) => ({ default: m.DirectoryPage })),
);
const MachineClientsPage = lazy(() =>
  import('./containers/MachineClientsPage.js').then((m) => ({ default: m.MachineClientsPage })),
);
const ClientsPage = lazy(() =>
  import('./containers/ClientsPage.js').then((m) => ({ default: m.ClientsPage })),
);
const ResourceServersPage = lazy(() =>
  import('./containers/ResourceServersPage.js').then((m) => ({ default: m.ResourceServersPage })),
);
const ConnectionsPage = lazy(() =>
  import('./containers/ConnectionsPage.js').then((m) => ({ default: m.ConnectionsPage })),
);
const GrantsPage = lazy(() =>
  import('./containers/GrantsPage.js').then((m) => ({ default: m.GrantsPage })),
);
const UsersPage = lazy(() =>
  import('./containers/UsersPage.js').then((m) => ({ default: m.UsersPage })),
);
const TenantDetailPage = lazy(() =>
  import('./containers/TenantDetailPage.js').then((m) => ({ default: m.TenantDetailPage })),
);

const surfaceFallback = <CircularProgress aria-label="Loading" data-testid="surface-loading" />;

/**
 * Stateful shell. The address bar owns the navigation state (ADR-1255): the route is the caller's home or names the
 * active management scope (the platform, team or tenant security boundary) and, within it, the active surface. The home
 * lists the places the caller holds authority (ADR-1465); once that access is known, a caller without platform
 * authority is sent home from a platform route, and the team and tenant back controls lead to a place the caller can
 * open. In the platform scope that is the teams, the platform's machine clients, its users, its settings, its
 * encryption keys, its cells, a registered cell's page or the global directory's tenant moves and retired identifiers;
 * within a team it is the team's tenants, child teams, machine clients, settings, access, encryption keys or usage;
 * within a tenant it is clients, resource servers, grants, users, or one of the tenant's own surfaces: secrets,
 * encryption keys, settings, access, or usage (ADR-1255). All data fetching lives in the child containers; this
 * component only maps the route to a surface and tab changes to navigation.
 */
export function App() {
  const user = useAppSelector((state) => state.session.user);
  const isSignedIn = useAppSelector((state) => state.session.status === 'signed-in');

  // The signed-in user's label: the display name, else the preferred username, else the subject.
  const preferredUsername = user?.claims['preferred_username'];
  const subject =
    user?.name ?? (typeof preferredUsername === 'string' ? preferredUsername : user?.sub);

  // A console that manages one cell shows no platform or team surface and addresses only its own API.
  const consoleKind = useConsoleKind();
  const isCellConsole = useIsCellConsole();

  const route = useConsoleRoute();
  const scope = route.kind === 'home' || route.kind === 'cell' ? undefined : routeScope(route);

  // The caller's access is unknown until all three queries answer; until then the guard and back controls keep their
  // defaults.
  const access = useCallerAccess(isSignedIn);

  useEffect(() => {
    const permitted = permittedRoute(route, access, consoleKind);
    if (permitted !== route) {
      navigateTo(permitted, { replace: true });
    }
  }, [route, access, consoleKind]);

  // A tenant opens in the cell of its row; a tenant without one opens in the control plane.
  const openTenant = (tenantId: string, cell?: string) =>
    navigateTo(tenantRoute(tenantId, undefined, cell));
  const openTeam = (teamId: string) => navigateTo(teamRoute(teamId));

  // A tenant's enclosing scope is its team; until the tenant loads, the exit leads where a team's exit leads. Only the
  // current tenant's data counts, so a previously viewed tenant's team never labels the exit. The tenant is read from
  // its own cell.
  const tenantId = route.kind === 'tenant' ? route.tenantId : undefined;
  const tenantCell = route.kind === 'tenant' ? route.cell : undefined;
  const { currentData: tenant } = useGetTenantQuery(
    { tenantId: tenantId ?? '', cell: tenantCell },
    { skip: tenantId === undefined },
  );

  // Tell the other tabs the session ended, then post the BFF's logout form: the BFF ends its session, revokes its
  // refresh token and runs RP-Initiated Logout at the OP, which returns the browser to the console's sign-in screen.
  const handleSignOut = () => {
    if (user) {
      announceSessionEnded();
      submitLogout(user);
    }
  };

  // A child team's enclosing scope is its parent team; until the team loads, or for a top-level team, the exit leads
  // where a top-level team's exit leads. Only the current team's data counts.
  const currentTeamId = route.kind === 'team' ? route.teamId : undefined;
  const { currentData: currentTeam } = useGetTeamQuery(currentTeamId ?? '', {
    skip: currentTeamId === undefined,
  });

  const teamBack = teamExit(access, currentTeam?.parentTeamId);
  const tenantBack = isCellConsole
    ? { route: HOME_ROUTE, label: 'Home' }
    : tenantExit(access, tenant?.teamId);

  // The platform tab the route selects; a registered cell's page selects the Cells tab.
  const platformTab = route.kind === 'platform' ? route.surface : 'cells';

  return (
    <AppLayout
      title="Management"
      {...(scope ? { scopeKind: scope.kind } : {})}
      {...(scope?.kind === 'team' ? { scopeLabel: scope.teamId } : {})}
      {...(scope?.kind === 'tenant' ? { scopeLabel: scope.tenantId } : {})}
      {...(route.kind !== 'home' ? { onHome: () => navigateTo(HOME_ROUTE) } : {})}
      {...(route.kind === 'team'
        ? { onExitScope: () => navigateTo(teamBack.route), exitLabel: teamBack.label }
        : {})}
      {...(route.kind === 'platformCell'
        ? { onExitScope: () => navigateTo(platformRoute('cells')), exitLabel: 'Cells' }
        : {})}
      {...(route.kind === 'tenant'
        ? { onExitScope: () => navigateTo(tenantBack.route), exitLabel: tenantBack.label }
        : {})}
      {...(isSignedIn && subject ? { subject } : {})}
      {...(isSignedIn ? { onSignOut: handleSignOut } : {})}
    >
      {route.kind === 'home' ? (
        <Suspense fallback={surfaceFallback}>
          <HomePage onNavigate={navigateTo} />
        </Suspense>
      ) : route.kind === 'cell' ? (
        <Suspense fallback={surfaceFallback}>
          <CellAdminsPage />
        </Suspense>
      ) : route.kind === 'platform' || route.kind === 'platformCell' ? (
        <>
          <Tabs
            value={
              access?.isPlatformAdministrator === false &&
              (platformTab === 'cells' || platformTab === 'directory')
                ? false
                : platformTab
            }
            onChange={(_event, value: PlatformSurface) => navigateTo(platformRoute(value))}
            sx={{ mb: 2 }}
          >
            <Tab value="teams" label="Teams" data-testid="platform-tab-teams" />
            <Tab value="clients" label="Clients" data-testid="platform-tab-clients" />
            <Tab value="users" label="Users" data-testid="platform-tab-users" />
            <Tab value="settings" label="Settings" data-testid="platform-tab-settings" />
            <Tab
              value="encryption-keys"
              label="Encryption keys"
              data-testid="platform-tab-encryption-keys"
            />
            {access?.isPlatformAdministrator !== false && (
              <Tab value="cells" label="Cells" data-testid="platform-tab-cells" />
            )}
            {access?.isPlatformAdministrator !== false && (
              <Tab value="directory" label="Directory" data-testid="platform-tab-directory" />
            )}
          </Tabs>
          <Suspense fallback={surfaceFallback}>
            {route.kind === 'platformCell' ? (
              <CellPage key={route.cell} name={route.cell} onOpenTenant={openTenant} />
            ) : route.surface === 'teams' ? (
              <TeamsPage onOpenTeam={openTeam} />
            ) : route.surface === 'clients' ? (
              <MachineClientsPage owner={{ kind: 'platform' }} />
            ) : route.surface === 'users' ? (
              <UsersPage owner={{ kind: 'platform' }} />
            ) : route.surface === 'settings' ? (
              <PlatformSettingsPage />
            ) : route.surface === 'cells' ? (
              <CellsPage onOpenCell={(name) => navigateTo(platformCellRoute(name))} />
            ) : route.surface === 'encryption-keys' ? (
              <PlatformEncryptionKeysPage />
            ) : (
              <DirectoryPage />
            )}
          </Suspense>
        </>
      ) : route.kind === 'team' ? (
        // Keyed by team, like a tenant: no per-team UI state leaks across the boundary.
        <Fragment key={`team:${route.teamId}`}>
          <Tabs
            value={route.surface}
            onChange={(_event, value: TeamSurface) => navigateTo(teamRoute(route.teamId, value))}
            sx={{ mb: 2 }}
          >
            <Tab value="tenants" label="Tenants" data-testid="team-tab-tenants" />
            <Tab value="teams" label="Teams" data-testid="team-tab-teams" />
            <Tab value="clients" label="Clients" data-testid="team-tab-clients" />
            <Tab value="settings" label="Settings" data-testid="team-tab-settings" />
            <Tab value="access" label="Access" data-testid="team-tab-access" />
            <Tab
              value="encryption-keys"
              label="Encryption keys"
              data-testid="team-tab-encryption-keys"
            />
            <Tab value="usage" label="Usage" data-testid="team-tab-usage" />
          </Tabs>
          <Suspense fallback={surfaceFallback}>
            <TeamDetailPage
              teamId={route.teamId}
              surface={route.surface}
              onOpenTenant={openTenant}
              onOpenTeam={openTeam}
            />
          </Suspense>
        </Fragment>
      ) : (
        // Keyed by tenant: moving between tenants (e.g. back/forward) remounts the surface, so no per-tenant UI state
        // such as an open detail view leaks across the boundary. The tenant's cell is provided to every container
        // beneath it.
        <TenantCellProvider key={`tenant:${route.cell ?? ''}:${route.tenantId}`} cell={route.cell}>
          <Tabs
            value={route.surface}
            onChange={(_event, value: TenantSurface) =>
              navigateTo(tenantRoute(route.tenantId, value, route.cell))
            }
            sx={{ mb: 2 }}
          >
            <Tab value="clients" label="Clients" data-testid="tenant-tab-clients" />
            <Tab
              value="resource-servers"
              label="Resource servers"
              data-testid="tenant-tab-resource-servers"
            />
            <Tab value="connections" label="Connections" data-testid="tenant-tab-connections" />
            <Tab value="grants" label="Grants" data-testid="tenant-tab-grants" />
            <Tab value="users" label="Users" data-testid="tenant-tab-users" />
            <Tab value="secrets" label="Secrets" data-testid="tenant-tab-secrets" />
            <Tab
              value="encryption-keys"
              label="Encryption keys"
              data-testid="tenant-tab-encryption-keys"
            />
            <Tab value="settings" label="Settings" data-testid="tenant-tab-settings" />
            <Tab value="access" label="Access" data-testid="tenant-tab-access" />
            <Tab value="usage" label="Usage" data-testid="tenant-tab-usage" />
          </Tabs>
          <Suspense fallback={surfaceFallback}>
            {route.surface === 'clients' ? (
              <ClientsPage tenantId={route.tenantId} />
            ) : route.surface === 'resource-servers' ? (
              <ResourceServersPage tenantId={route.tenantId} />
            ) : route.surface === 'connections' ? (
              <ConnectionsPage tenantId={route.tenantId} />
            ) : route.surface === 'grants' ? (
              <GrantsPage tenantId={route.tenantId} />
            ) : route.surface === 'users' ? (
              <UsersPage owner={{ kind: 'tenant', tenantId: route.tenantId }} />
            ) : (
              <TenantDetailPage
                tenantId={route.tenantId}
                surface={route.surface}
                onNavigate={navigateTo}
              />
            )}
          </Suspense>
        </TenantCellProvider>
      )}
    </AppLayout>
  );
}

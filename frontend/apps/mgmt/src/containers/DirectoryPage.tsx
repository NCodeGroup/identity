import { useMemo } from 'react';
import Box from '@mui/material/Box';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Typography from '@mui/material/Typography';
import { DataStateBoundary, LoadMoreButton } from '@ncodegroup/identity-ui';
import {
  apiErrorMessage,
  pagedItems,
  useListRetiredTeamIdsInfiniteQuery,
  useListRetiredTenantIdsInfiniteQuery,
  useListTenantMoveOffersInfiniteQuery,
} from '@ncodegroup/identity-store';
import { issuerList, localTime } from '../directoryFormat.js';

/** The open tenant move offers of the global directory, a page at a time. */
function TenantMoveOffersSection() {
  const query = useListTenantMoveOffersInfiniteQuery();
  const items = useMemo(() => pagedItems(query.data), [query.data]);

  return (
    <Box component="section" data-testid="directory-move-offers" sx={{ mb: 3 }}>
      <Typography variant="h6" component="h3" sx={{ mb: 1 }}>
        Tenant moves in flight
      </Typography>
      <DataStateBoundary
        isLoading={query.isLoading}
        error={
          query.error ? apiErrorMessage(query.error, 'Failed to load the tenant moves.') : undefined
        }
        isEmpty={items.length === 0 && !query.hasNextPage}
        emptyMessage="No tenant move is open."
      >
        <Table size="small" aria-label="Tenant moves">
          <TableHead>
            <TableRow>
              <TableCell>Tenant ID</TableCell>
              <TableCell>From cell</TableCell>
              <TableCell>To cell</TableCell>
              <TableCell>Offered</TableCell>
              <TableCell>Expires</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {items.map((offer) => (
              <TableRow key={offer.tenantId} data-testid={`move-offer-row-${offer.tenantId}`}>
                <TableCell>{offer.tenantId}</TableCell>
                <TableCell>{offer.fromCell}</TableCell>
                <TableCell>{offer.toCell}</TableCell>
                <TableCell>{localTime(offer.createdWhen)}</TableCell>
                <TableCell>{localTime(offer.expiresWhen)}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </DataStateBoundary>
      <LoadMoreButton
        hasMore={query.hasNextPage}
        isLoading={query.isFetchingNextPage}
        onLoadMore={() => void query.fetchNextPage()}
        testId="move-offers-load-more"
      />
    </Box>
  );
}

/** The tenant identifiers the global directory retired, a page at a time. */
function RetiredTenantIdsSection() {
  const query = useListRetiredTenantIdsInfiniteQuery();
  const items = useMemo(() => pagedItems(query.data), [query.data]);

  return (
    <Box component="section" data-testid="directory-retired-tenants" sx={{ mb: 3 }}>
      <Typography variant="h6" component="h3" sx={{ mb: 1 }}>
        Retired tenant identifiers
      </Typography>
      <DataStateBoundary
        isLoading={query.isLoading}
        error={
          query.error
            ? apiErrorMessage(query.error, 'Failed to load the retired tenant identifiers.')
            : undefined
        }
        isEmpty={items.length === 0 && !query.hasNextPage}
        emptyMessage="No tenant identifier is retired."
      >
        <Table size="small" aria-label="Retired tenant identifiers">
          <TableHead>
            <TableRow>
              <TableCell>Tenant ID</TableCell>
              <TableCell>Retired</TableCell>
              <TableCell>Retired issuers</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {items.map((tenant) => (
              <TableRow key={tenant.tenantId} data-testid={`retired-tenant-row-${tenant.tenantId}`}>
                <TableCell>{tenant.tenantId}</TableCell>
                <TableCell>{localTime(tenant.retiredWhen)}</TableCell>
                <TableCell>{issuerList(tenant.retiredIssuers)}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </DataStateBoundary>
      <LoadMoreButton
        hasMore={query.hasNextPage}
        isLoading={query.isFetchingNextPage}
        onLoadMore={() => void query.fetchNextPage()}
        testId="retired-tenants-load-more"
      />
    </Box>
  );
}

/** The team identifiers the global directory retired, a page at a time. */
function RetiredTeamIdsSection() {
  const query = useListRetiredTeamIdsInfiniteQuery();
  const items = useMemo(() => pagedItems(query.data), [query.data]);

  return (
    <Box component="section" data-testid="directory-retired-teams" sx={{ mb: 3 }}>
      <Typography variant="h6" component="h3" sx={{ mb: 1 }}>
        Retired team identifiers
      </Typography>
      <DataStateBoundary
        isLoading={query.isLoading}
        error={
          query.error
            ? apiErrorMessage(query.error, 'Failed to load the retired team identifiers.')
            : undefined
        }
        isEmpty={items.length === 0 && !query.hasNextPage}
        emptyMessage="No team identifier is retired."
      >
        <Table size="small" aria-label="Retired team identifiers">
          <TableHead>
            <TableRow>
              <TableCell>Team ID</TableCell>
              <TableCell>Retired</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {items.map((team) => (
              <TableRow key={team.teamId} data-testid={`retired-team-row-${team.teamId}`}>
                <TableCell>{team.teamId}</TableCell>
                <TableCell>{localTime(team.retiredWhen)}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </DataStateBoundary>
      <LoadMoreButton
        hasMore={query.hasNextPage}
        isLoading={query.isFetchingNextPage}
        onLoadMore={() => void query.fetchNextPage()}
        testId="retired-teams-load-more"
      />
    </Box>
  );
}

/**
 * Container: the platform's global directory as only the control-plane cell lists it (ADR-1537): the open tenant move
 * offers, the retired tenant identifiers with the issuers each gave up and the retired team identifiers, each listed
 * page by page on its own, so one list that fails never hides the others.
 */
export function DirectoryPage() {
  return (
    <>
      <Typography variant="h5" component="h2" sx={{ mb: 2 }}>
        Global directory
      </Typography>
      <TenantMoveOffersSection />
      <RetiredTenantIdsSection />
      <RetiredTeamIdsSection />
    </>
  );
}

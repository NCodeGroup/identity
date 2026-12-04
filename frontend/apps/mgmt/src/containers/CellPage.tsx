import Alert from '@mui/material/Alert';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableRow from '@mui/material/TableRow';
import Typography from '@mui/material/Typography';
import { DataStateBoundary } from '@ncodegroup/identity-ui';
import {
  apiErrorMessage,
  useAppSelector,
  useGetCellQuery,
  useGetCellScopeQuery,
} from '@ncodegroup/identity-store';
import { cellFeedStatus, describeCellFeed } from '../cellFeed.js';

/** The props of {@link CellPage}. */
export type CellPageProps = {
  /** The name of the cell the page shows. */
  readonly name: string;
  /** Opens a placed tenant of the cell in its own pages. */
  readonly onOpenTenant: (tenantId: string, cell: string) => void;
};

const yesNo = (value: boolean) => (value ? 'Yes' : 'No');

/**
 * Container: one cell of the platform. It shows the cell's region, kind, control-plane marker, registration and
 * retirement, whether the cell answers this console or is not configured in it, and how far the cell has read the
 * global directory's change feed (ADR-1537 decisions 3 and 4). While the global directory is unavailable it shows that
 * and nothing read from the directory.
 */
export function CellPage({ name }: CellPageProps) {
  const runtime = useAppSelector((state) => state.config.runtime);
  const isConfigured = runtime?.kind === 'bff' && (runtime.cells ?? []).includes(name);
  const probe = useGetCellScopeQuery({ cell: name }, { skip: !isConfigured });
  const { data: cell, isLoading, error } = useGetCellQuery({ name });
  const status = error !== undefined && 'status' in error ? error.status : undefined;

  return (
    <>
      <Typography variant="h5" component="h2" sx={{ mb: 1 }}>
        Cell {name}
      </Typography>
      {status === 503 ? (
        <Alert severity="error" data-testid="directory-unavailable">
          {apiErrorMessage(error)}
        </Alert>
      ) : (
        <>
          {!isConfigured && (
            <Alert severity="info" sx={{ mb: 2 }} data-testid="cell-not-configured">
              This console is not configured to reach {name}, so its tenants open no pages here.
            </Alert>
          )}
          {isConfigured && probe.error !== undefined && (
            <Alert severity="warning" sx={{ mb: 2 }} data-testid="cell-unanswered">
              The cell {name} does not answer this console. Its tenants below come from the global
              directory.
            </Alert>
          )}
          {isConfigured && probe.data !== undefined && (
            <Alert severity="success" sx={{ mb: 2 }} data-testid="cell-answers">
              The cell {name} answers this console.
            </Alert>
          )}
          <DataStateBoundary
            isLoading={isLoading}
            error={
              error === undefined
                ? undefined
                : status === 404
                  ? `No cell is named ${name}.`
                  : 'Failed to load the cell.'
            }
          >
            {cell && (
              <Table size="small" aria-label="Cell">
                <TableBody>
                  <TableRow>
                    <TableCell component="th" scope="row">
                      Region
                    </TableCell>
                    <TableCell>{cell.region}</TableCell>
                  </TableRow>
                  <TableRow>
                    <TableCell component="th" scope="row">
                      Kind
                    </TableCell>
                    <TableCell>{cell.kind}</TableCell>
                  </TableRow>
                  <TableRow>
                    <TableCell component="th" scope="row">
                      Control plane
                    </TableCell>
                    <TableCell>{yesNo(cell.isControlPlane)}</TableCell>
                  </TableRow>
                  <TableRow>
                    <TableCell component="th" scope="row">
                      Registered
                    </TableCell>
                    <TableCell>{yesNo(cell.isRegistered)}</TableCell>
                  </TableRow>
                  <TableRow>
                    <TableCell component="th" scope="row">
                      Retired
                    </TableCell>
                    <TableCell>{yesNo(cell.isRetired)}</TableCell>
                  </TableRow>
                  <TableRow>
                    <TableCell component="th" scope="row">
                      Change feed
                    </TableCell>
                    <TableCell data-testid="cell-feed">
                      {describeCellFeed(cellFeedStatus(cell))}
                    </TableCell>
                  </TableRow>
                </TableBody>
              </Table>
            )}
          </DataStateBoundary>
        </>
      )}
    </>
  );
}

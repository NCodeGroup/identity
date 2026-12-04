# 1537. The platform console reads the global directory's placements, moves, retired names and feed reads through the control-plane cell

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

The platform console runs from the control-plane cell's release as a client of the control-plane tenant
([ADR-1536](1536-a-platforms-global-plane-is-a-standalone-directory-and-a-dedicated-control-plane-cell-and-every-other-cell-runs-and-is-managed-on-its-own.md)
decision 11). Its Cells page lists the cells that `GET /api/cells` reads from the directory, registers and retires a
cell and shows whether each cell `ManagementConsole:Cells` names answers; its Tenants page lists the tenants of those
configured cells by calling each one
([ADR-1437](1437-the-management-console-is-a-confidential-client-whose-own-bff-host-serves-only-the-console.md) decision
6). That configuration is an optional overview, so it may name some cells or none.

The directory holds what no single cell shows: the cell each tenant is reserved for or placed in, a tenant reserved and
not yet placed included; the unexpired tenant move offers
([ADR-1514](1514-a-tenant-moves-between-cells-of-one-region-through-an-encrypted-export-and-import.md)); the retired
tenant identifiers and the issuers each tenant gave up, by its retirement or by a change of issuer, none of which is
reissued ([ADR-1160](1160-a-tenant-is-named-by-its-creator-validated-by-its-strategy-and-never-reissued.md)); the
retired team identifiers; and the newest sequence of its change feed. Its tenant and team routes look up one identifier
at a time (`GET /directory/v1/tenants/{tenantId}`, `GET /directory/v1/tenants/retired-ids/{tenantId}`,
`GET /directory/v1/retired-issuers?issuer=`, `GET /directory/v1/teams/{teamId}/retired`), so a caller sees only names it
already knows.

Each cell reads the feed every `Directory:PollInterval`, 30 seconds by default: `DirectoryChangeFeedService` sends the
sequence it has applied (`IDirectoryFeedCheckpoint`) as `after` and reads page by page until a page is empty, so the
`after` of a pass's last read is the cell's applied sequence. The cell reports the age of its last applied page as a
metric and in its readiness detail (ADR-1536 decision 9), which only a reader of that cell's telemetry sees.

The forces:

- **A cell's failure never hides another cell.** A cell fails alone
  ([ADR-1134](1134-the-platform-and-the-host-follow-written-cloud-native-operating-principles.md), point 12), so the
  platform's view of a cell depends neither on that cell answering nor on the console's configuration naming it.
- **No cell depends on the control-plane cell.** No cell calls it at run time, and the control-plane cell calls no
  workload cell (ADR-1536).
- **A cell trusts no other cell.** A workload cell that could list the directory would learn every cell's tenants
  (ADR-1536).
- **A management route follows the management API's rules.** It authorizes at its node before it reads
  ([ADR-1424](1424-a-management-route-authorizes-at-the-node-it-names-before-it-reads-through-replaceable-validators.md)),
  lists keyset pages under an opaque cursor
  ([ADR-1014](1014-management-resources-carry-opaque-server-identifiers-and-list-one-keyset-page-at-a-time.md)) and
  answers a directory it cannot reach with `503` and `Retry-After`, as `GET /api/cells` does.
- **A wire contract is public.** No wire contract carries a surrogate key
  ([ADR-1517](1517-internal-surrogate-keys-are-uuidv7-minted-in-process-behind-one-seam-and-never-reach-a-caller.md),
  analyzer `NCID0005`), no route returns a cell's management URL (ADR-1437 decision 6, ADR-1536 decision 5), and the
  directory holds no personal data (ADR-1536 decision 7).

## Decision

**The directory lists its placements, move offers and retired names, and reports each cell's last read of its change
feed, to the control-plane cell alone; the control-plane cell serves them to a platform administrator; and the platform
console shows a cell's tenants and feed position from them for every registered cell, whether or not its configuration
names the cell or the cell answers.**

1. **The directory lists to the anchor cell alone.** Its routes, each a page:

   - `GET /directory/v1/cells/{name}/tenants` lists the tenants reserved for or placed in the cell, each `tenantId`,
     `issuer`, `teamId`, `state` (`reserved` or `placed`) and `retiredIssuers` (the issuers it gave up by a change of
     issuer).
   - `GET /directory/v1/tenant-move-offers` lists the offers whose `expiresWhen` is later than the time of the read,
     each `tenantId`, `fromCell`, `toCell`, `createdWhen` and `expiresWhen`.
   - `GET /directory/v1/retired-tenant-ids` lists each `tenantId`, `retiredWhen` and `retiredIssuers` (every issuer the
     tenant gave up).
   - `GET /directory/v1/retired-team-ids` lists each `teamId` and `retiredWhen`. The directory records the time it
     retires a team, as it records a tenant's.

   A page is ordered by the normalized tenant or team identifier; the request takes `after`, the continuation of the
   previous page, and `limit`, clamped to 1 to 1000 with 100 by default; the answer is `{ items, continuation }`, with
   `continuation` null on the last page. The continuation is the normalized identifier of the last record the directory
   read for the page, which for the retired listings is the last item and for the tenant move offers can be an expired
   offer that the page omits, and it is opaque to a caller; one that does not read answers `400`. A page of tenant move
   offers can hold fewer offers than `limit`, or none, and still carry a continuation, so a caller follows the
   continuation until it is null.

   Only the anchor cell (`DirectoryServer:ControlPlane:Cell`) calls them, and any other cell gets `403`, as with
   `GET /directory/v1/replicated-revisions` (ADR-1536 decision 7): they enumerate every cell's tenants, and a workload
   cell needs none of it.

   The paths are literal and never under `tenants/`, where the last segment would bind to `{tenantId}`: tenant rules
   accept `move-offers` as an identifier. `cells/{name}/tenants` answers `404` for a cell the directory holds no record
   of; a retired cell holds no tenant, so its list is empty.

   An item carries identifiers, issuers, cell names, states and times: never a surrogate key, a management URL, a key
   set or personal data.
2. **The control-plane cell serves them to a platform administrator.** Its routes, mapped only on the control-plane cell
   (`Cell:IsControlPlane`), through `ControlPlaneScopeEndpointFilter`, tagged as platform routes:

   - `GET /api/cells/{name}/tenants` answers `CollectionResource<CellTenantResource>` (`tenantId`, `issuer`, `teamId`,
     `state`, `retiredIssuers`).
   - `GET /api/directory/tenant-move-offers` answers `CollectionResource<TenantMoveOfferResource>`.
   - `GET /api/directory/retired-tenant-ids` answers `CollectionResource<RetiredTenantIdResource>`.
   - `GET /api/directory/retired-team-ids` answers `CollectionResource<RetiredTeamIdResource>`.

   Each item carries its directory item's fields.

   Each route authorizes `List` at the platform node before it calls the directory: `401` to an anonymous caller, `403`
   to a caller without that authority, for any cell name; a `GlobalAdmin` holds it. `404` for an unregistered cell comes
   only after authorization. A directory it cannot reach answers `503` with `Retry-After`.

   Paging is the management API's (ADR-1014): `cursor` and `limit`, 50 by default and 100 at most, and
   `continuationToken`. The directory's continuation is protected into the cursor through `IPageCursorProtector`, bound
   to its collection, and a cursor that does not read starts the list.

   The contracts live in `NCode.Identity.OpenId.Management.Contracts` and carry no `Guid` (`NCID0005`). The routes only
   read: starting, finishing or cancelling a move (ADR-1514) and reissuing a name (ADR-1160) have no route here.
3. **The console lists a cell's tenants from the directory's placements.** The platform console opens each registered
   cell at an address of its own
   ([ADR-1255](1255-the-management-consoles-url-is-its-navigation-state-and-every-scopes-surface-has-its-own-address.md))
   and lists its tenants from `GET /api/cells/{name}/tenants`, page by page: identifier, team, issuer, state and retired
   issuers.

   A row links into the tenant's pages only when `ManagementConsole:Cells` names the cell and the tenant is placed, as
   the console opens a tenant's pages only in a cell its configuration names (ADR-1536 decision 11). A reserved tenant,
   and a tenant of a cell the configuration does not name, has no link.

   The list never calls the cell. Whether the cell answers comes from the console's own call to a configured cell, as
   the Tenants page's `UnavailableCellsAlert` shows it; a cell the configuration does not name is shown as not
   configured in this console. The tenant's display name and disabled flag are on its own pages, read from its cell.

   The Tenants page keeps listing the configured cells' tenants from each cell (ADR-1437 decision 6). The directory's
   move offers and retired names are a platform surface of their own, at an address of their own, shown only to a
   platform administrator, as the Cells page is.
4. **The directory records each cell's feed reads, and the console shows them.** When a cell reads
   `GET /directory/v1/teams/changes`, the directory records on that cell's record the `after` it sent and the time of
   the read. The write is its own; a failure to record is logged and never fails the read.

   `GET /directory/v1/cells/{name}/feed`, for the anchor cell alone (`403` otherwise, `404` for an unknown cell),
   answers `{ sequence, readWhen, latestSequence }`: `sequence` and `readWhen` are null before the cell's first read,
   and `latestSequence` is the newest sequence of the feed.

   `GET /api/cells/{name}`, authorized at the platform node, carries that position as `feed` (`CellFeedResource`:
   `sequence`, `readWhen`, `latestSequence`) for every cell but the control-plane cell, which writes the feed and reads
   none. `GET /api/cells`, which answers any authenticated management caller, carries none.

   The cell's page shows the cell as current when `sequence` equals `latestSequence`, otherwise as behind, with the time
   of its last read, and as never read before its first read. It shows this the same way for every registered cell,
   configured or not, answering or not; a retired cell shows its last read. When the directory does not answer, the page
   shows the directory as unavailable and nothing read from it.

   The position is the cell's applied sequence as of its last read, at most one `Directory:PollInterval` old while the
   cell reaches the directory. A read time that ages shows a cell that has stopped reading; a fresh read time with an
   unchanged `sequence` behind `latestSequence` shows a cell that reads and fails to apply. The console sets no
   staleness threshold: alerting on a stalled cell belongs to the cell's metric (ADR-1536 decision 9).

## Options considered

- **Lookups by identifier only** (the directory's `tenants/retired-ids/{tenantId}` and `teams/{teamId}/retired`).
  Rejected: a caller sees only names it already knows, so a reserved tenant, an open move or a retired name stays
  unseen.
- **A read-only copy of the directory's tables in the control-plane cell.** Rejected: a second replica of the
  directory's state with its own replication and lag, stale exactly when the directory is down, while the listings
  answer `503` then and are never stale.
- **Listings that every cell may call.** Rejected: a workload cell, which trusts no other cell, would enumerate the
  tenants of every cell.
- **Listings under `/directory/v1/tenants/`.** Rejected: the last segment binds to `{tenantId}`, and a tenant may be
  named `move-offers`.
- **Retired issuers as a listing of their own.** Rejected: a tenant's names would sit in two lists; each issuer is
  listed with the tenant that gave it up, live or retired.
- **Paged directory listings for the anchor cell, served by the control-plane cell (chosen).** Every reserved tenant,
  open move and retired name is visible, read from the directory when asked and never stale; only the anchor cell
  enumerates every cell's tenants, and a platform administrator reads them through the management API's own
  authorization and paging.
- **A cell's tenants from the cell's own `GET /api/cell/tenants`.** Rejected: only the cells the configuration names
  answer, so a reserved tenant and every tenant of a cell that does not answer or is not configured vanish, and the
  console's configuration decides what the platform's view holds.
- **The directory's placements enriched from the cell's answer.** Rejected: the two lists page in different keyset
  orders, so enriching a page needs a lookup per row at the cell or a batch route on every cell, and a row's shape would
  depend on the cell's availability. A tenant's identifier is chosen by its creator and readable (ADR-1160), and its own
  pages show the rest.
- **The directory's placements (chosen).** The directory names every tenant of every cell, a reserved one and one in a
  cell that does not answer or that the configuration does not name included, so one cell's failure hides no tenant and
  the list pages in one order; the tenant's own pages, read from its cell, show the rest.
- **Each cell's `GET /api/cell` reports its applied sequence and the age of its last page.** Rejected: it reaches only
  the cells the configuration names and that answer, so a cell that does not answer shows nothing exactly when its
  position matters, and the control-plane cell would call workload cells.
- **Both the cell's report and the directory's record.** Rejected: two reports of one position, and the cell's own
  report already exists as its metric and readiness detail.
- **The position on `GET /api/cells`.** Rejected: that list answers any authenticated management caller, and a cell's
  feed position is platform operations data, read at the platform node.
- **A staleness threshold in the console.** Rejected: the poll interval is each cell's setting, which the directory does
  not know; thresholds and alerts live with the cell's metric.
- **The directory records each cell's feed reads (chosen).** The directory sees every cell's read, so the console shows
  a position for every registered cell, answering or not, and no cell calls the control-plane cell or is called by it.

## Consequences

- A platform administrator sees every registered cell's tenants and feed position whichever cells are down or
  unconfigured; only a directory outage hides them, with `503`.
- The directory writes one row per feed read, so each cell causes one write every `Directory:PollInterval`; its cell
  record holds the last read's sequence and time, its team record the retirement time, and its retired issuers an index
  by tenant.
- A cell that runs on its own records when it retires a tenant or a team and lists its own retired names; it holds no
  move offer.
- No workload cell gains a route, a call or a dependency, and the control-plane cell calls no workload cell for any of
  it.
- The routes only read; a move and a name keep the flows of ADR-1514 and ADR-1160.
- The work is [#1003](https://github.com/NCodeGroup/identity/issues/1003),
  [#1004](https://github.com/NCodeGroup/identity/issues/1004) and
  [#1005](https://github.com/NCodeGroup/identity/issues/1005) for the server, and
  [#1006](https://github.com/NCodeGroup/identity/issues/1006) and
  [#1007](https://github.com/NCodeGroup/identity/issues/1007) for the console.
- Smell: a listing a workload cell may call, a route that returns a management URL, or a platform view of a cell built
  from the configured cells only.

## References

- [ADR-1536](1536-a-platforms-global-plane-is-a-standalone-directory-and-a-dedicated-control-plane-cell-and-every-other-cell-runs-and-is-managed-on-its-own.md)
  — the global plane, the anchor-only revisions listing, the feed and the consoles
- [ADR-1437](1437-the-management-console-is-a-confidential-client-whose-own-bff-host-serves-only-the-console.md) — the
  console's cell forwarders and its Tenants page
- [ADR-1424](1424-a-management-route-authorizes-at-the-node-it-names-before-it-reads-through-replaceable-validators.md)
  — authorization before a read
- [ADR-1014](1014-management-resources-carry-opaque-server-identifiers-and-list-one-keyset-page-at-a-time.md) — keyset
  pages and protected cursors
- [ADR-1517](1517-internal-surrogate-keys-are-uuidv7-minted-in-process-behind-one-seam-and-never-reach-a-caller.md) — no
  surrogate key on the wire
- [ADR-1514](1514-a-tenant-moves-between-cells-of-one-region-through-an-encrypted-export-and-import.md) — tenant moves
- [ADR-1160](1160-a-tenant-is-named-by-its-creator-validated-by-its-strategy-and-never-reissued.md) — names never
  reissued
- [ADR-1134](1134-the-platform-and-the-host-follow-written-cloud-native-operating-principles.md) — a cell fails alone
- [ADR-1255](1255-the-management-consoles-url-is-its-navigation-state-and-every-scopes-surface-has-its-own-address.md) —
  a surface's own address
- [`DirectoryEndpoints`](../../src/NCode.Identity.OpenId.GlobalDirectory.Server/DirectoryEndpoints.cs) — the directory's
  routes
- [`DefaultDirectoryStore`](../../src/NCode.Identity.OpenId.GlobalDirectory.Server/Stores/DefaultDirectoryStore.cs) —
  the directory's store
- [`DirectoryChangeFeedService`](../../src/NCode.Identity.OpenId.GlobalDirectory/DirectoryChangeFeedService.cs) — a
  cell's reads of the feed
- [`CellApiEndpointHandler`](../../src/NCode.Identity.OpenId.Management/Endpoints/Cells/CellApiEndpointHandler.cs) — the
  control-plane cell's `GET /api/cells`
- [`CellScopeApiEndpointHandler`](../../src/NCode.Identity.OpenId.Management/Endpoints/Cell/CellScopeApiEndpointHandler.cs)
  — a cell's own `GET /api/cell`
- [#922](https://github.com/NCodeGroup/identity/issues/922) (the console's view of cells)

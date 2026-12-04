import { describe, expect, it, beforeEach, vi } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { Provider } from 'react-redux';
import { createAppStore } from '@ncodegroup/identity-store';
import type { BffRuntimeConfig } from '@ncodegroup/identity-config';
import { DirectoryPage } from './DirectoryPage.js';
import { issuerList, localTime } from '../directoryFormat.js';

const runtime: BffRuntimeConfig = {
  kind: 'bff',
  apiBaseUrl: 'https://api.test',
  bff: { basePath: '/bff', antiforgeryHeader: { name: 'X-CSRF', value: '1' } },
  features: {},
  console: 'platform',
  cells: [],
};

function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  });
}

const unavailable = () =>
  jsonResponse(
    {
      status: 503,
      detail: 'The global directory is unavailable. Retry the request.',
      retryAfterSeconds: 30,
    },
    503,
  );

const unavailableText =
  'The global directory is unavailable. Retry the request. Try again in 30 seconds.';

const offer = {
  tenantId: 'acme',
  fromCell: 'eu-1',
  toCell: 'eu-2',
  createdWhen: '2026-12-04T10:00:00Z',
  expiresWhen: '2026-12-05T10:00:00Z',
};

const secondOffer = {
  tenantId: 'globex',
  fromCell: 'us-1',
  toCell: 'us-2',
  createdWhen: '2026-12-03T10:00:00Z',
  expiresWhen: '2026-12-06T10:00:00Z',
};

const retiredTenant = {
  tenantId: 'initech',
  retiredWhen: '2026-11-01T08:30:00Z',
  retiredIssuers: ['https://old.initech.test', 'https://older.initech.test'],
};

const secondRetiredTenant = {
  tenantId: 'umbrella',
  retiredWhen: '2026-11-02T08:30:00Z',
  retiredIssuers: [],
};

const retiredTeam = { teamId: 'sales', retiredWhen: '2026-10-01T07:00:00Z' };

const secondRetiredTeam = { teamId: 'ops', retiredWhen: '2026-10-02T07:00:00Z' };

type Answer = (search: string) => Response | Promise<Response>;

type Options = {
  readonly offers?: Answer;
  readonly retiredTenants?: Answer;
  readonly retiredTeams?: Answer;
};

function installFetch({ offers, retiredTenants, retiredTeams }: Options = {}) {
  const urls: string[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const { url } = input as Request;
      const { pathname, search } = new URL(url);
      urls.push(url);
      if (pathname === '/api/directory/tenant-move-offers') {
        if (offers) return offers(search);
        return search.includes('cursor=o1')
          ? jsonResponse({ items: [secondOffer] })
          : jsonResponse({ items: [offer], continuationToken: 'o1' });
      }
      if (pathname === '/api/directory/retired-tenant-ids') {
        if (retiredTenants) return retiredTenants(search);
        return search.includes('cursor=t1')
          ? jsonResponse({ items: [secondRetiredTenant] })
          : jsonResponse({ items: [retiredTenant], continuationToken: 't1' });
      }
      if (pathname === '/api/directory/retired-team-ids') {
        if (retiredTeams) return retiredTeams(search);
        return search.includes('cursor=m1')
          ? jsonResponse({ items: [secondRetiredTeam] })
          : jsonResponse({ items: [retiredTeam], continuationToken: 'm1' });
      }
      throw new Error(`Unexpected ${url}`);
    }),
  );
  return urls;
}

function renderPage() {
  const store = createAppStore({ config: { runtime } });
  render(
    <Provider store={store}>
      <DirectoryPage />
    </Provider>,
  );
}

const pending = () => new Promise<Response>(() => {});

const sections = ['directory-move-offers', 'directory-retired-tenants', 'directory-retired-teams'];

describe('DirectoryPage', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it('shows a heading for the directory and each of its lists', async () => {
    installFetch();

    renderPage();

    expect(screen.getByRole('heading', { name: 'Global directory' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Tenant moves in flight' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Retired tenant identifiers' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Retired team identifiers' })).toBeInTheDocument();
    expect(await screen.findByTestId('move-offer-row-acme')).toBeInTheDocument();
  });

  it.each(sections)('shows %s as loading while the directory answers', (section) => {
    installFetch({ offers: pending, retiredTenants: pending, retiredTeams: pending });

    renderPage();

    expect(within(screen.getByTestId(section)).getByTestId('data-loading')).toBeInTheDocument();
  });

  it('lists the open tenant moves', async () => {
    installFetch();

    renderPage();

    const row = await screen.findByTestId('move-offer-row-acme');
    expect(row).toHaveTextContent('eu-1');
    expect(row).toHaveTextContent('eu-2');
    expect(row).toHaveTextContent(localTime(offer.createdWhen));
    expect(row).toHaveTextContent(localTime(offer.expiresWhen));
  });

  it('lists the retired tenant identifiers with the issuers each gave up', async () => {
    installFetch({
      retiredTenants: () => jsonResponse({ items: [retiredTenant, secondRetiredTenant] }),
    });

    renderPage();

    const row = await screen.findByTestId('retired-tenant-row-initech');
    expect(row).toHaveTextContent(localTime(retiredTenant.retiredWhen));
    expect(row).toHaveTextContent(issuerList(retiredTenant.retiredIssuers));
    expect(row).toHaveTextContent('https://old.initech.test, https://older.initech.test');
    expect(screen.getByTestId('retired-tenant-row-umbrella')).toHaveTextContent('—');
  });

  it('lists the retired team identifiers', async () => {
    installFetch();

    renderPage();

    const row = await screen.findByTestId('retired-team-row-sales');
    expect(row).toHaveTextContent(localTime(retiredTeam.retiredWhen));
  });

  it.each([
    ['directory-move-offers', 'No tenant move is open.'],
    ['directory-retired-tenants', 'No tenant identifier is retired.'],
    ['directory-retired-teams', 'No team identifier is retired.'],
  ])('shows %s as empty', async (section, message) => {
    const empty = () => jsonResponse({ items: [] });
    installFetch({ offers: empty, retiredTenants: empty, retiredTeams: empty });

    renderPage();

    const empties = await within(screen.getByTestId(section)).findByTestId('data-empty');
    expect(empties).toHaveTextContent(message);
  });

  it('loads the next page of tenant moves with its own button', async () => {
    const urls = installFetch();

    renderPage();
    fireEvent.click(await screen.findByTestId('move-offers-load-more'));

    expect(await screen.findByTestId('move-offer-row-globex')).toBeInTheDocument();
    expect(urls.some((url) => url.endsWith('/api/directory/tenant-move-offers?cursor=o1'))).toBe(
      true,
    );
  });

  it('loads the next page of retired tenant identifiers with its own button', async () => {
    const urls = installFetch();

    renderPage();
    fireEvent.click(await screen.findByTestId('retired-tenants-load-more'));

    expect(await screen.findByTestId('retired-tenant-row-umbrella')).toBeInTheDocument();
    expect(urls.some((url) => url.endsWith('/api/directory/retired-tenant-ids?cursor=t1'))).toBe(
      true,
    );
  });

  it('loads the next page of retired team identifiers with its own button', async () => {
    const urls = installFetch();

    renderPage();
    fireEvent.click(await screen.findByTestId('retired-teams-load-more'));

    expect(await screen.findByTestId('retired-team-row-ops')).toBeInTheDocument();
    expect(urls.some((url) => url.endsWith('/api/directory/retired-team-ids?cursor=m1'))).toBe(
      true,
    );
  });

  it('shows no empty list for a page of moves that holds no offer but names the next', async () => {
    installFetch({
      offers: (search) =>
        search.includes('cursor=o1')
          ? jsonResponse({ items: [offer] })
          : jsonResponse({ items: [], continuationToken: 'o1' }),
    });

    renderPage();

    const section = within(screen.getByTestId('directory-move-offers'));
    fireEvent.click(await screen.findByTestId('move-offers-load-more'));

    expect(await screen.findByTestId('move-offer-row-acme')).toBeInTheDocument();
    expect(section.queryByTestId('data-empty')).not.toBeInTheDocument();
  });

  it('keeps the empty table and Load more for a page of moves that holds no offer', async () => {
    installFetch({ offers: () => jsonResponse({ items: [], continuationToken: 'o1' }) });

    renderPage();

    const section = within(screen.getByTestId('directory-move-offers'));
    expect(await screen.findByTestId('move-offers-load-more')).toBeInTheDocument();
    expect(section.queryByTestId('data-empty')).not.toBeInTheDocument();
    expect(section.queryByTestId('data-loading')).not.toBeInTheDocument();
    expect(section.getByRole('table', { name: 'Tenant moves' })).toBeInTheDocument();
  });

  it('shows that the directory is unavailable in every list', async () => {
    installFetch({ offers: unavailable, retiredTenants: unavailable, retiredTeams: unavailable });

    renderPage();

    for (const section of sections) {
      expect(
        await within(screen.getByTestId(section)).findByTestId('data-error'),
      ).toHaveTextContent(unavailableText);
    }
  });

  it('shows a failed list on its own while the others show their rows', async () => {
    installFetch({ offers: () => new Response(null, { status: 500 }) });

    renderPage();

    expect(
      await within(screen.getByTestId('directory-move-offers')).findByTestId('data-error'),
    ).toHaveTextContent('The server rejected the request (HTTP 500).');
    expect(await screen.findByTestId('retired-tenant-row-initech')).toBeInTheDocument();
    expect(await screen.findByTestId('retired-team-row-sales')).toBeInTheDocument();
    expect(screen.queryByTestId(/^move-offer-row-/)).not.toBeInTheDocument();
  });
});

import { describe, expect, it, beforeEach, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { Provider } from 'react-redux';
import { createAppStore } from '@ncodegroup/identity-store';
import type { BffRuntimeConfig } from '@ncodegroup/identity-config';
import { CellPage } from './CellPage.js';

const runtime: BffRuntimeConfig = {
  kind: 'bff',
  apiBaseUrl: 'https://api.test',
  bff: { basePath: '/bff', antiforgeryHeader: { name: 'X-CSRF', value: '1' } },
  features: {},
  console: 'platform',
  cells: ['eu-1'],
};

function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  });
}

const cell = {
  name: 'eu-1',
  region: 'eu',
  kind: 'shared',
  isControlPlane: false,
  isRegistered: true,
  isRetired: false,
  feed: { sequence: 7, readWhen: '2026-05-01T10:00:00Z', latestSequence: 7 },
};

const placed = {
  tenantId: 'acme',
  issuer: 'https://acme.test',
  teamId: 'sales',
  state: 'placed',
  retiredIssuers: ['https://old.acme.test', 'https://older.acme.test'],
};

const reserved = {
  tenantId: 'globex',
  issuer: null,
  teamId: null,
  state: 'reserved',
  retiredIssuers: [],
};

const secondPage = {
  tenantId: 'initech',
  issuer: 'https://initech.test',
  teamId: 'ops',
  state: 'placed',
  retiredIssuers: [],
};

type Options = {
  readonly cellResponse?: () => Response;
  readonly tenantsResponse?: () => Response;
  readonly probeStatus?: number;
};

function installFetch({ cellResponse, tenantsResponse, probeStatus = 200 }: Options = {}) {
  const urls: string[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const { url } = input as Request;
      const { pathname, search } = new URL(url);
      urls.push(url);
      if (pathname === '/api/cells/eu-1' || pathname === '/api/cells/ap-1') {
        return cellResponse ? cellResponse() : jsonResponse(cell);
      }
      if (pathname === '/api/cells/eu-1/tenants' || pathname === '/api/cells/ap-1/tenants') {
        if (tenantsResponse) return tenantsResponse();
        return search.includes('cursor=t1')
          ? jsonResponse({ items: [secondPage] })
          : jsonResponse({ items: [placed, reserved], continuationToken: 't1' });
      }
      if (pathname === '/cells/eu-1/api/cell') {
        return probeStatus === 200
          ? jsonResponse({ name: 'eu-1', region: 'eu', kind: 'shared', hasManagementTenant: true })
          : jsonResponse({ title: 'Bad Gateway', status: probeStatus }, probeStatus);
      }
      throw new Error(`Unexpected ${url}`);
    }),
  );
  return urls;
}

function renderPage(name = 'eu-1') {
  const store = createAppStore({ config: { runtime } });
  const onOpenTenant = vi.fn();
  render(
    <Provider store={store}>
      <CellPage name={name} onOpenTenant={onOpenTenant} />
    </Provider>,
  );
  return onOpenTenant;
}

describe('CellPage', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it('loads a configured cell with its reach and its current feed position', async () => {
    installFetch();

    renderPage();

    expect(await screen.findByRole('heading', { name: 'Cell eu-1' })).toBeInTheDocument();
    expect(await screen.findByTestId('cell-answers')).toHaveTextContent('eu-1 answers');
    expect(await screen.findByRole('table', { name: 'Cell' })).toHaveTextContent('eu');
    expect(screen.getByTestId('cell-feed')).toHaveTextContent('Current at sequence 7');
  });

  it('warns when a configured cell does not answer', async () => {
    installFetch({ probeStatus: 502 });

    renderPage();

    expect(await screen.findByTestId('cell-unanswered')).toHaveTextContent('does not answer');
    expect(await screen.findByTestId('cell-feed')).toBeInTheDocument();
    expect(screen.queryByTestId('cell-answers')).not.toBeInTheDocument();
  });

  it('shows a cell the console is not configured for without calling it', async () => {
    const urls = installFetch();

    renderPage('ap-1');

    expect(await screen.findByTestId('cell-not-configured')).toHaveTextContent('ap-1');
    expect(await screen.findByTestId('cell-feed')).toBeInTheDocument();
    expect(urls.some((url) => url.includes('/cells/ap-1/api/'))).toBe(false);
  });

  it('shows a cell that is behind on the feed', async () => {
    installFetch({
      cellResponse: () =>
        jsonResponse({
          ...cell,
          feed: { sequence: 3, readWhen: '2026-05-01T10:00:00Z', latestSequence: 7 },
        }),
    });
    renderPage();
    expect(await screen.findByTestId('cell-feed')).toHaveTextContent('Behind at sequence 3 of 7');
  });

  it('shows a cell that never read the feed', async () => {
    installFetch({
      cellResponse: () =>
        jsonResponse({ ...cell, feed: { sequence: null, readWhen: null, latestSequence: 7 } }),
    });
    renderPage();
    expect(await screen.findByTestId('cell-feed')).toHaveTextContent('Never read');
  });

  it('shows the control-plane cell as the writer of the feed', async () => {
    installFetch({
      cellResponse: () => jsonResponse({ ...cell, isControlPlane: true, feed: undefined }),
    });
    renderPage();
    expect(await screen.findByTestId('cell-feed')).toHaveTextContent('Writes the change feed');
  });

  it('shows the directory as unavailable and reads nothing from it', async () => {
    const urls = installFetch({
      cellResponse: () =>
        jsonResponse(
          {
            status: 503,
            detail: 'The global directory is unavailable. Retry the request.',
            retryAfterSeconds: 30,
          },
          503,
        ),
    });

    renderPage();

    expect(await screen.findByTestId('directory-unavailable')).toHaveTextContent(
      'Try again in 30 seconds',
    );
    expect(screen.queryByTestId('cell-feed')).not.toBeInTheDocument();
    expect(urls.some((url) => url.endsWith('/tenants'))).toBe(false);
  });

  it('says no cell is named that for an unknown cell', async () => {
    installFetch({ cellResponse: () => jsonResponse({ status: 404 }, 404) });

    renderPage();

    expect(await screen.findByTestId('data-error')).toHaveTextContent('No cell is named eu-1.');
  });

  it('lists the tenants the directory holds in the cell', async () => {
    installFetch();

    renderPage();

    const acme = await screen.findByTestId('cell-tenant-row-acme');
    expect(acme).toHaveTextContent('sales');
    expect(acme).toHaveTextContent('https://acme.test');
    expect(acme).toHaveTextContent('placed');
    expect(acme).toHaveTextContent('https://old.acme.test, https://older.acme.test');
    const globex = screen.getByTestId('cell-tenant-row-globex');
    expect(globex).toHaveTextContent('reserved');
    expect(globex).toHaveTextContent('—');
  });

  it('opens a placed tenant of a configured cell', async () => {
    installFetch();

    const onOpenTenant = renderPage();
    fireEvent.click(await screen.findByTestId('cell-tenant-row-acme'));

    expect(onOpenTenant).toHaveBeenCalledExactlyOnceWith('acme', 'eu-1');
  });

  it('opens no reserved tenant', async () => {
    installFetch();

    const onOpenTenant = renderPage();
    fireEvent.click(await screen.findByTestId('cell-tenant-row-globex'));

    expect(onOpenTenant).not.toHaveBeenCalled();
  });

  it('opens no tenant of a cell the console is not configured for', async () => {
    installFetch();

    const onOpenTenant = renderPage('ap-1');
    fireEvent.click(await screen.findByTestId('cell-tenant-row-acme'));

    expect(onOpenTenant).not.toHaveBeenCalled();
  });

  it('loads the next page of tenants', async () => {
    const urls = installFetch();

    renderPage();
    fireEvent.click(await screen.findByTestId('load-more'));

    expect(await screen.findByTestId('cell-tenant-row-initech')).toBeInTheDocument();
    expect(urls.some((url) => url.endsWith('/api/cells/eu-1/tenants?cursor=t1'))).toBe(true);
  });

  it("shows the tenants as failed when the directory's list fails after the cell loads", async () => {
    installFetch({ tenantsResponse: () => new Response(null, { status: 500 }) });

    renderPage();

    expect(await screen.findByTestId('cell-feed')).toBeInTheDocument();
    expect(
      await screen.findByText('The server rejected the request (HTTP 500).'),
    ).toBeInTheDocument();
    expect(screen.queryByTestId(/^cell-tenant-row-/)).not.toBeInTheDocument();
  });

  it('says the cell failed to load for any other error', async () => {
    installFetch({ cellResponse: () => jsonResponse({ status: 500 }, 500) });

    renderPage();

    expect(await screen.findByTestId('data-error')).toHaveTextContent('Failed to load the cell.');
  });
});

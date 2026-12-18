import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import { setStoredToken } from './api/session';
import { AuthProvider } from './auth/AuthContext';

const ADMIN_ACCOUNT: AccountSummary = {
  userId: 'admin-1',
  email: 'admin@paylink.test',
  fullName: 'System Admin',
  accountType: 'Admin',
  verificationLevel: null,
};

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function renderAdminWorkspace(initialEntry = '/admin?tab=audit') {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <MemoryRouter initialEntries={[initialEntry]}>
          <App />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

describe('Admin audit log viewer', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('admin-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('loads audit entries on the Audit Log tab, applies filters, and paginates', async () => {
    const requestedUrls: string[] = [];

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse([]);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url.startsWith('/api/admin/audit')) {
        requestedUrls.push(url);
        if (url.includes('page=2')) {
          return jsonResponse({
            items: [
              {
                id: 2,
                actorId: 'admin-1',
                action: 'PromotionDisabled',
                entityType: 'Promotion',
                entityId: '10',
                occurredAt: '2026-12-18T09:00:00Z',
                details: 'Disabled',
              },
            ],
            page: 2,
            pageSize: 20,
            totalCount: 25,
          });
        }
        return jsonResponse({
          items: [
            {
              id: 1,
              actorId: 'admin-1',
              action: 'PromotionCreated',
              entityType: 'Promotion',
              entityId: '10',
              occurredAt: '2026-12-18T10:00:00Z',
              details: 'BillerServiceId=1',
            },
          ],
          page: 1,
          pageSize: 20,
          totalCount: 25,
        });
      }
      return jsonResponse({ detail: `Unhandled ${url}` }, 404);
    });

    renderAdminWorkspace('/admin');

    const auditTab = await screen.findByRole('tab', { name: /audit log/i });
    fireEvent.click(auditTab);

    const section = await screen.findByRole('region', { name: /audit log/i });
    expect(await within(section).findByText('PromotionCreated')).toBeInTheDocument();
    expect(within(section).getByText('BillerServiceId=1')).toBeInTheDocument();

    fireEvent.change(within(section).getByLabelText(/^actor$/i), {
      target: { value: 'admin-1' },
    });
    fireEvent.change(within(section).getByLabelText(/^action$/i), {
      target: { value: 'PromotionCreated' },
    });
    fireEvent.change(within(section).getByLabelText(/^entity$/i), {
      target: { value: 'Promotion' },
    });
    fireEvent.change(within(section).getByLabelText(/from date/i), {
      target: { value: '2026-12-18' },
    });
    fireEvent.change(within(section).getByLabelText(/to date/i), {
      target: { value: '2026-12-18' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /apply filters/i }));

    await waitFor(() => {
      expect(requestedUrls).toContain(
        '/api/admin/audit?actor=admin-1&action=PromotionCreated&entity=Promotion&from=2026-12-18&to=2026-12-18&page=1&pageSize=20',
      );
    });

    const nextButton = await within(section).findByRole('button', { name: /next/i });
    fireEvent.click(nextButton);
    expect(await within(section).findByText('PromotionDisabled')).toBeInTheDocument();
  });
});

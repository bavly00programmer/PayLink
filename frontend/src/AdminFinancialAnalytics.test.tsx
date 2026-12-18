import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import type { BillerSummary } from './api/billers';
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

function makeBillers(): BillerSummary[] {
  return [
    {
      id: 1,
      code: 'ELECTROCO',
      name: 'ElectroCo',
      isActive: true,
      services: [
        {
          serviceId: 10,
          billerId: 1,
          billerCode: 'ELECTROCO',
          billerName: 'ElectroCo',
          billerIsActive: true,
          code: 'ELEC_BILL',
          name: 'Electricity Bill',
          feeCategory: 'Electricity',
          integrationMode: 'LiveSync',
          minAmount: 10,
          maxAmount: 5000,
          isActive: true,
          requiredInputFields: [],
        },
        {
          serviceId: 11,
          billerId: 1,
          billerCode: 'ELECTROCO',
          billerName: 'ElectroCo',
          billerIsActive: true,
          code: 'WATER_BILL',
          name: 'Water Bill',
          feeCategory: 'Water',
          integrationMode: 'LiveSync',
          minAmount: 5,
          maxAmount: 2000,
          isActive: true,
          requiredInputFields: [],
        },
      ],
    },
  ];
}

const ANALYTICS = {
  from: '2026-12-01',
  to: '2026-12-18',
  paymentCount: 2,
  grossPaymentVolume: 305.5,
  feeRevenue: 5.5,
  agentCommissions: 1.2,
  failureRate: 0.5,
  byBiller: [
    {
      billerServiceId: 10,
      paymentCount: 2,
      failureCount: 1,
      failureRate: 0.5,
      failuresByStatus: { Timeout: 1 },
    },
    {
      billerServiceId: 11,
      paymentCount: 4,
      failureCount: 2,
      failureRate: 0.5,
      failuresByStatus: { BillerRefusal: 1, FormatError: 1 },
    },
  ],
};

function renderAdminWorkspace() {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <MemoryRouter initialEntries={['/admin?tab=analytics']}>
          <App />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

describe('Admin financial analytics dashboard', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('admin-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  async function findSection() {
    return screen.findByRole('region', { name: /financial analytics/i });
  }

  it('fetches analytics for the selected range and renders formatted KPI cards', async () => {
    const requestedUrls: string[] = [];

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(makeBillers());
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url.startsWith('/api/admin/analytics/financial')) {
        requestedUrls.push(url);
        return jsonResponse(ANALYTICS);
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText(/from/i), {
      target: { value: '2026-12-01' },
    });
    fireEvent.change(within(section).getByLabelText(/to/i), {
      target: { value: '2026-12-18' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /view analytics/i }));

    expect(await within(section).findByText('Completed Payments')).toBeInTheDocument();
    await waitFor(() => {
      expect(requestedUrls).toContain(
        '/api/admin/analytics/financial?from=2026-12-01&to=2026-12-18',
      );
    });

    // KPI cards: counts render raw, money as EGP, failure rate as a percentage.
    const completedPaymentsCard = within(section).getByText('Completed Payments').parentElement!;
    expect(within(completedPaymentsCard).getByText('2')).toBeInTheDocument();
    expect(within(section).getByText('EGP 305.50')).toBeInTheDocument();
    expect(within(section).getByText('EGP 5.50')).toBeInTheDocument();
    expect(within(section).getByText('EGP 1.20')).toBeInTheDocument();
    expect(within(section).getAllByText('50.0%').length).toBeGreaterThanOrEqual(1);
  });

  it('validates that both dates are present and to is on or after from before fetching', async () => {
    const requestedUrls: string[] = [];

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(makeBillers());
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url.startsWith('/api/admin/analytics/financial')) {
        requestedUrls.push(url);
        return jsonResponse(ANALYTICS);
      }
      return jsonResponse({ detail: `Unhandled ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();
    const fromInput = within(section).getByLabelText(/from/i);
    const toInput = within(section).getByLabelText(/to/i);

    await waitFor(() => {
      expect(requestedUrls.length).toBeGreaterThanOrEqual(1);
    });
    const viewButton = await within(section).findByRole('button', { name: /view analytics/i });
    requestedUrls.length = 0;

    fireEvent.change(fromInput, { target: { value: '' } });
    fireEvent.change(toInput, { target: { value: '' } });
    fireEvent.click(viewButton);
    expect(
      await within(section).findByText(/'from' date is required/i),
    ).toBeInTheDocument();
    expect(requestedUrls).toHaveLength(0);

    fireEvent.change(fromInput, {
      target: { value: '2026-12-19' },
    });
    fireEvent.click(viewButton);
    expect(
      await within(section).findByText(/'to' date is required/i),
    ).toBeInTheDocument();
    expect(requestedUrls).toHaveLength(0);

    fireEvent.change(toInput, {
      target: { value: '2026-12-18' },
    });
    fireEvent.click(viewButton);
    expect(
      await within(section).findByText(/'to' date must be on or after 'from'/i),
    ).toBeInTheDocument();
    expect(requestedUrls).toHaveLength(0);

    // Equal boundaries are valid: to == from fetches the single-day range.
    fireEvent.change(toInput, {
      target: { value: '2026-12-19' },
    });
    fireEvent.click(viewButton);
    await waitFor(() => {
      expect(requestedUrls).toContain(
        '/api/admin/analytics/financial?from=2026-12-19&to=2026-12-19',
      );
    });
  });

  it('renders the per-biller breakdown with counts, failure rates, and categorized failures', async () => {
    const payload = {
      ...ANALYTICS,
      byBiller: [
        ...ANALYTICS.byBiller,
        {
          billerServiceId: 99,
          paymentCount: 3,
          failureCount: 0,
          failureRate: 0,
          failuresByStatus: {},
        },
      ],
    };

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(makeBillers());
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url.startsWith('/api/admin/analytics/financial')) return jsonResponse(payload);
      return jsonResponse({ detail: `Unhandled ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText(/from/i), {
      target: { value: '2026-12-01' },
    });
    fireEvent.change(within(section).getByLabelText(/to/i), {
      target: { value: '2026-12-18' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /view analytics/i }));

    const table = await within(section).findByRole('table', { name: /per-biller/i });

    // Biller Services are resolved to names from the Biller Catalog when known.
    expect(within(table).getByText(/ElectroCo.*Electricity Bill/)).toBeInTheDocument();
    expect(within(table).getByText(/ElectroCo.*Water Bill/)).toBeInTheDocument();
    // Unknown service ids fall back to a labelled id rather than a blank cell.
    expect(within(table).getByText(/Biller Service #99/)).toBeInTheDocument();

    // Categorized failure reasons per biller.
    expect(within(table).getByText('Timeout: 1')).toBeInTheDocument();
    expect(within(table).getByText('BillerRefusal: 1, FormatError: 1')).toBeInTheDocument();
    expect(within(table).getByText('None')).toBeInTheDocument();

    // Failure rates are percentages, including the zero-failure biller.
    expect(within(table).getAllByText('50.0%')).toHaveLength(2);
    expect(within(table).getByText('0.0%')).toBeInTheDocument();
  });

  it('surfaces an analytics fetch error instead of stale KPI cards', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(makeBillers());
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url.startsWith('/api/admin/analytics/financial')) {
        return jsonResponse({ message: 'Analytics unavailable for this range.' }, 400);
      }
      return jsonResponse({ detail: `Unhandled ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText(/from/i), {
      target: { value: '2026-12-01' },
    });
    fireEvent.change(within(section).getByLabelText(/to/i), {
      target: { value: '2026-12-18' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /view analytics/i }));

    expect(
      await within(section).findByText('Analytics unavailable for this range.'),
    ).toBeInTheDocument();
    expect(within(section).queryByText('Completed Payments')).not.toBeInTheDocument();
  });

  it('clears previously loaded KPIs when a later range fails validation', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(makeBillers());
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url.startsWith('/api/admin/analytics/financial')) return jsonResponse(ANALYTICS);
      return jsonResponse({ detail: `Unhandled ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText(/from/i), {
      target: { value: '2026-12-01' },
    });
    fireEvent.change(within(section).getByLabelText(/to/i), {
      target: { value: '2026-12-18' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /view analytics/i }));
    expect(await within(section).findByText('EGP 305.50')).toBeInTheDocument();

    // Inverted range: error shown and the previous figures are no longer presented.
    fireEvent.change(within(section).getByLabelText(/from/i), {
      target: { value: '2026-12-19' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /view analytics/i }));
    expect(
      await within(section).findByText(/'to' date must be on or after 'from'/i),
    ).toBeInTheDocument();
    expect(within(section).queryByText('EGP 305.50')).not.toBeInTheDocument();
    expect(within(section).queryByText('Completed Payments')).not.toBeInTheDocument();
  });

  it('renders zeroed KPIs and an empty breakdown for a range with no activity', async () => {
    const emptyPayload = {
      from: '2026-12-01',
      to: '2026-12-18',
      paymentCount: 0,
      grossPaymentVolume: 0,
      feeRevenue: 0,
      agentCommissions: 0,
      failureRate: 0,
      byBiller: [],
    };

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(makeBillers());
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url.startsWith('/api/admin/analytics/financial')) return jsonResponse(emptyPayload);
      return jsonResponse({ detail: `Unhandled ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText(/from/i), {
      target: { value: '2026-12-01' },
    });
    fireEvent.change(within(section).getByLabelText(/to/i), {
      target: { value: '2026-12-18' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /view analytics/i }));

    expect(
      await within(section).findByText(/no payment activity in this date range/i),
    ).toBeInTheDocument();
    expect(within(section).getAllByText('EGP 0.00')).toHaveLength(3);
    expect(within(section).getByText('0.0%')).toBeInTheDocument();
  });

  it('defaults to today UTC on mount and supports Today, Last 7 Days, and This Month presets', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-18T22:30:00Z'));
    try {
      const requestedUrls: string[] = [];
      vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
        const url = typeof input === 'string' ? input : input.toString();
        if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
        if (url === '/api/admin/billers') return jsonResponse(makeBillers());
        if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
        if (url.startsWith('/api/admin/analytics/financial')) {
          requestedUrls.push(url);
          return jsonResponse(ANALYTICS);
        }
        return jsonResponse({ detail: `Unhandled ${url}` }, 404);
      });

      renderAdminWorkspace();
      const section = await findSection();

      expect(within(section).getByLabelText(/from/i)).toHaveValue('2026-12-18');
      expect(within(section).getByLabelText(/to/i)).toHaveValue('2026-12-18');
      await waitFor(() => {
        expect(requestedUrls).toContain(
          '/api/admin/analytics/financial?from=2026-12-18&to=2026-12-18',
        );
      });

      fireEvent.click(within(section).getByRole('button', { name: 'Last 7 Days' }));
      expect(within(section).getByLabelText(/from/i)).toHaveValue('2026-12-12');
      expect(within(section).getByLabelText(/to/i)).toHaveValue('2026-12-18');
      await waitFor(() => {
        expect(requestedUrls).toContain(
          '/api/admin/analytics/financial?from=2026-12-12&to=2026-12-18',
        );
      });

      fireEvent.click(within(section).getByRole('button', { name: 'This Month' }));
      expect(within(section).getByLabelText(/from/i)).toHaveValue('2026-12-01');
      expect(within(section).getByLabelText(/to/i)).toHaveValue('2026-12-18');
      await waitFor(() => {
        expect(requestedUrls).toContain(
          '/api/admin/analytics/financial?from=2026-12-01&to=2026-12-18',
        );
      });

      fireEvent.click(within(section).getByRole('button', { name: 'Today' }));
      expect(within(section).getByLabelText(/from/i)).toHaveValue('2026-12-18');
      expect(within(section).getByLabelText(/to/i)).toHaveValue('2026-12-18');
    } finally {
      vi.useRealTimers();
    }
  });
});

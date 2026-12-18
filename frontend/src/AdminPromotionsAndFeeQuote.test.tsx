import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import type { BillerSummary } from './api/billers';
import type { PromotionView } from './api/fees';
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
        <MemoryRouter initialEntries={['/admin?tab=promotions']}>
          <App />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

describe('Admin Service Fee promotions and Fee Quote preview', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('admin-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('lists promotions for the selected Biller Service and updates when switching services', async () => {
    const billers = makeBillers();
    const promotionsByService: Record<number, PromotionView[]> = {
      10: [
        {
          id: 'promo-active',
          billerServiceId: 10,
          name: 'Active Zero Fee',
          startsAt: '2020-01-01T00:00:00.000Z',
          endsAt: '2099-01-01T00:00:00.000Z',
          isEnabled: true,
        },
        {
          id: 'promo-scheduled',
          billerServiceId: 10,
          name: 'Future Holiday Promo',
          startsAt: '2098-01-01T00:00:00.000Z',
          endsAt: '2098-12-31T23:59:59.000Z',
          isEnabled: true,
        },
      ],
      11: [
        {
          id: 'promo-disabled',
          billerServiceId: 11,
          name: 'Old Water Promo',
          startsAt: '2020-01-01T00:00:00.000Z',
          endsAt: '2099-01-01T00:00:00.000Z',
          isEnabled: false,
        },
      ],
    };

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      const promoMatch = url.match(/^\/api\/admin\/fees\/promotions\/(\d+)$/);
      if (promoMatch) {
        const serviceId = Number(promoMatch[1]);
        return jsonResponse(promotionsByService[serviceId] ?? []);
      }
      return jsonResponse({ detail: `Unhandled ${url}` }, 404);
    });

    renderAdminWorkspace();

    const section = await screen.findByRole('region', {
      name: /service fee promotions & quote preview/i,
    });
    expect(await within(section).findByText('Active Zero Fee')).toBeInTheDocument();
    expect(within(section).getByText('Future Holiday Promo')).toBeInTheDocument();

    const serviceSelect = within(section).getByLabelText('Biller Service');
    fireEvent.change(serviceSelect, { target: { value: '11' } });

    await waitFor(() => {
      expect(within(section).getByText('Old Water Promo')).toBeInTheDocument();
    });
    expect(within(section).queryByText('Active Zero Fee')).not.toBeInTheDocument();
  });

  it('validates promotion creation bounds, creates a promotion, and disables it', async () => {
    const billers = makeBillers();
    const store: PromotionView[] = [];
    let postCount = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();

      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url === '/api/admin/fees/promotions/10' && method === 'GET') {
        return jsonResponse([...store]);
      }
      if (url === '/api/admin/fees/promotions/11' && method === 'GET') {
        return jsonResponse([]);
      }
      if (url === '/api/admin/fees/promotions' && method === 'POST') {
        postCount += 1;
        const body = JSON.parse(String(init?.body)) as {
          billerServiceId: number;
          name: string;
          startsAt: string;
          endsAt: string;
        };
        const created: PromotionView = {
          id: `promo-${postCount}`,
          billerServiceId: body.billerServiceId,
          name: body.name,
          startsAt: body.startsAt,
          endsAt: body.endsAt,
          isEnabled: true,
        };
        store.push(created);
        return jsonResponse(created, 201);
      }
      const deleteMatch = url.match(/^\/api\/admin\/fees\/promotions\/([^/]+)$/);
      if (deleteMatch && method === 'DELETE') {
        const promo = store.find((p) => p.id === deleteMatch[1]);
        if (!promo) return jsonResponse({ detail: 'Not found' }, 404);
        promo.isEnabled = false;
        return new Response(null, { status: 204 });
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();

    const section = await screen.findByRole('region', {
      name: /service fee promotions & quote preview/i,
    });
    expect(
      await within(section).findByText('No promotions configured for this Biller Service.'),
    ).toBeInTheDocument();

    const nameInput = within(section).getByLabelText('Promotion Name');
    const startInput = within(section).getByLabelText('Starts At');
    const endInput = within(section).getByLabelText('Ends At');
    const submitBtn = within(section).getByRole('button', { name: 'Create Promotion' });

    // Empty name validation
    fireEvent.change(startInput, { target: { value: '2026-07-01T00:00' } });
    fireEvent.change(endInput, { target: { value: '2026-07-10T00:00' } });
    fireEvent.click(submitBtn);
    expect(await within(section).findByText(/promotion name is required/i)).toBeInTheDocument();
    expect(postCount).toBe(0);

    // End before or equal to start validation
    fireEvent.change(nameInput, { target: { value: 'July Zero Fee' } });
    fireEvent.change(endInput, { target: { value: '2026-06-30T00:00' } });
    fireEvent.click(submitBtn);
    expect(
      await within(section).findByText(/promotion end must be after its start/i),
    ).toBeInTheDocument();
    expect(postCount).toBe(0);

    // Valid submission
    fireEvent.change(endInput, { target: { value: '2026-07-10T23:59' } });
    fireEvent.click(submitBtn);

    expect(await within(section).findByText('July Zero Fee')).toBeInTheDocument();
    expect(postCount).toBe(1);

    // Delete/disable promotion with confirmation prompt
    fireEvent.click(within(section).getByRole('button', { name: /delete promotion/i }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /cancel/i }));
    expect(within(section).queryByText('Disabled')).not.toBeInTheDocument();

    fireEvent.click(within(section).getByRole('button', { name: /delete promotion/i }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /delete promotion/i }));
    await waitFor(() => {
      expect(within(section).getByText('Disabled')).toBeInTheDocument();
    });
  });

  it('previews a live Service Fee quote for a Biller Service, category, and bill amount', async () => {
    const billers = makeBillers();

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url === '/api/fees/quote?billerServiceId=10&category=Electricity&billAmount=500') {
        return jsonResponse({
          billAmount: 500,
          serviceFee: 0,
          totalAmount: 500,
          promotionApplied: true,
          promotionName: 'Summer Zero Fee',
        });
      }
      if (url === '/api/fees/quote?billerServiceId=11&category=Water&billAmount=120') {
        return jsonResponse({
          billAmount: 120,
          serviceFee: 3.5,
          totalAmount: 123.5,
          promotionApplied: false,
          promotionName: null,
        });
      }
      return jsonResponse({ detail: `Unhandled ${url}` }, 404);
    });

    renderAdminWorkspace();

    const section = await screen.findByRole('region', {
      name: /service fee promotions & quote preview/i,
    });
    await within(section).findByText('No promotions configured for this Biller Service.');

    const amountInput = within(section).getByLabelText('Bill Amount (EGP)');
    const previewBtn = within(section).getByRole('button', { name: 'Preview Fee Quote' });

    // Non-positive amount validation
    fireEvent.change(amountInput, { target: { value: '0' } });
    fireEvent.click(previewBtn);
    expect(
      await within(section).findByText(/bill amount must be greater than 0/i),
    ).toBeInTheDocument();

    // Promotional 0-fee quote
    fireEvent.change(amountInput, { target: { value: '500' } });
    fireEvent.click(previewBtn);

    const quoteCard = await within(section).findByTestId('fee-quote-result');
    expect(within(quoteCard).getAllByText('EGP 500.00')).toHaveLength(2);
    expect(within(quoteCard).getByText('EGP 0.00')).toBeInTheDocument();
    expect(within(quoteCard).getByText(/promotion applied: summer zero fee/i)).toBeInTheDocument();

    // Switch service & category to Water and preview standard fee
    fireEvent.change(within(section).getByLabelText('Biller Service'), {
      target: { value: '11' },
    });
    fireEvent.change(within(section).getByLabelText('Fee Category'), {
      target: { value: 'Water' },
    });
    fireEvent.change(amountInput, { target: { value: '120' } });
    fireEvent.click(previewBtn);

    const updatedQuoteCard = await within(section).findByTestId('fee-quote-result');
    expect(within(updatedQuoteCard).getByText('EGP 3.50')).toBeInTheDocument();
    expect(within(updatedQuoteCard).getByText('EGP 123.50')).toBeInTheDocument();
    expect(within(updatedQuoteCard).getByText(/standard service fee/i)).toBeInTheDocument();
  });
});

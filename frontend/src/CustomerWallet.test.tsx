import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import { setStoredToken } from './api/session';
import type { LedgerEntryDto } from './api/wallet';

const CUSTOMER_ACCOUNT: AccountSummary = {
  userId: 'cust-1',
  email: 'cust@paylink.test',
  fullName: 'Nadia Hassan',
  accountType: 'Customer',
  verificationLevel: 'Verified',
};

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function renderCustomerWorkspace() {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        retry: false,
      },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/customer']}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

function mockCustomerWalletFetch(options: {
  initialBalance: number;
  heldBalance?: number;
  initialLedger: LedgerEntryDto[];
  verificationLevel?: 'Basic' | 'Verified';
}) {
  let balance = options.initialBalance;
  const ledger = [...options.initialLedger];
  const account: AccountSummary = {
    ...CUSTOMER_ACCOUNT,
    verificationLevel: options.verificationLevel ?? CUSTOMER_ACCOUNT.verificationLevel,
  };

  return vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
    if (url.endsWith('/accounts/me')) {
      return Promise.resolve(jsonResponse(account));
    }
    if (url.endsWith('/wallet')) {
      return Promise.resolve(
        jsonResponse({
          ownerUserId: 'cust-1',
          currency: 'EGP',
          availableBalance: balance,
          heldBalance: options.heldBalance ?? 0,
        }),
      );
    }
    if (url.endsWith('/wallet/ledger')) {
      return Promise.resolve(jsonResponse([...ledger]));
    }
    if (url.endsWith('/billers')) {
      return Promise.resolve(jsonResponse([]));
    }
    if (url.endsWith('/wallet/top-ups') && init?.method === 'POST') {
      const parsed = JSON.parse(String(init.body)) as { amount: number; method: string };
      expect(parsed.method).toBe('SimulatedCard');

      balance += parsed.amount;
      ledger.unshift({
        id: ledger.length + 1,
        amount: parsed.amount,
        entryType: 'TopUp',
        balanceBucket: 'Available',
        referenceType: 'WalletTopUp',
        referenceId: `TOP-NEW-${parsed.amount}`,
        createdAtUtc: '2026-12-18T14:00:00Z',
      });

      return Promise.resolve(
        jsonResponse({
          reference: `TOP-NEW-${parsed.amount}`,
          amount: parsed.amount,
          status: 'Completed',
          completedAtUtc: '2026-12-18T14:00:00Z',
        }),
      );
    }
    return Promise.reject(new Error(`Unexpected fetch to ${url}`));
  });
}

describe('Customer Wallet overview, ledger, and simulated-card top-up', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('valid-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('displays current wallet balance, currency, and ledger entries', async () => {
    mockCustomerWalletFetch({
      initialBalance: 250.5,
      heldBalance: 25,
      initialLedger: [
        {
          id: 2,
          amount: -50,
          entryType: 'Capture',
          balanceBucket: 'Available',
          referenceType: 'Payment',
          referenceId: 'PAY-1002',
          createdAtUtc: '2026-12-18T10:30:00Z',
        },
        {
          id: 1,
          amount: 300.5,
          entryType: 'TopUp',
          balanceBucket: 'Available',
          referenceType: 'WalletTopUp',
          referenceId: 'TOP-1001',
          createdAtUtc: '2026-12-17T08:15:00Z',
        },
      ],
    });

    renderCustomerWorkspace();

    expect(await screen.findByText('EGP 250.50')).toBeInTheDocument();
    expect(screen.getByText('EGP 25.00')).toBeInTheDocument();

    expect(await screen.findByText('Capture')).toBeInTheDocument();
    expect(screen.getByText('TopUp')).toBeInTheDocument();
    expect(screen.getByText(/PAY-1002/)).toBeInTheDocument();
    expect(screen.getByText(/TOP-1001/)).toBeInTheDocument();
    expect(screen.getByText(/\+EGP 300\.50/)).toBeInTheDocument();
    expect(screen.getAllByText(/2026/).length).toBeGreaterThanOrEqual(2);
  });

  it('validates positive top-up amounts before submitting simulated-card top-up', async () => {
    const fetchSpy = mockCustomerWalletFetch({
      initialBalance: 100,
      initialLedger: [],
    });

    renderCustomerWorkspace();

    expect(await screen.findByText('EGP 100.00')).toBeInTheDocument();

    const amountInput = screen.getByLabelText(/top-up amount/i);
    const submitButton = screen.getByRole('button', { name: /top up wallet/i });

    fireEvent.click(submitButton);
    expect(await screen.findByRole('alert')).toHaveTextContent(/positive/i);

    fireEvent.change(amountInput, { target: { value: '0' } });
    fireEvent.click(submitButton);
    expect(await screen.findByRole('alert')).toHaveTextContent(/positive/i);

    fireEvent.change(amountInput, { target: { value: '0.001' } });
    fireEvent.click(submitButton);
    expect(await screen.findByRole('alert')).toHaveTextContent(/positive/i);

    fireEvent.change(amountInput, { target: { value: '-50' } });
    fireEvent.click(submitButton);
    expect(await screen.findByRole('alert')).toHaveTextContent(/positive/i);

    expect(fetchSpy).not.toHaveBeenCalledWith(
      expect.stringContaining('/wallet/top-ups'),
      expect.anything(),
    );
  });

  it('submits simulated-card top-up and invalidates wallet balance and ledger queries', async () => {
    const fetchSpy = mockCustomerWalletFetch({
      initialBalance: 100,
      initialLedger: [
        {
          id: 1,
          amount: 100,
          entryType: 'TopUp',
          balanceBucket: 'Available',
          referenceType: 'WalletTopUp',
          referenceId: 'TOP-INITIAL',
          createdAtUtc: '2026-12-17T08:00:00Z',
        },
      ],
    });

    renderCustomerWorkspace();

    expect(await screen.findByText('EGP 100.00')).toBeInTheDocument();
    expect(screen.getByText('TOP-INITIAL')).toBeInTheDocument();

    const amountInput = screen.getByLabelText(/top-up amount/i);
    fireEvent.change(amountInput, { target: { value: '150' } });
    fireEvent.click(screen.getByRole('button', { name: /top up wallet/i }));

    expect(await screen.findByText('EGP 250.00')).toBeInTheDocument();
    expect(await within(screen.getByRole('table')).findByText('TOP-NEW-150')).toBeInTheDocument();
    expect(fetchSpy).toHaveBeenCalledWith(
      '/api/wallet/top-ups',
      expect.objectContaining({ method: 'POST' }),
    );
  });

  it('displays verification tier, daily limit, and single-payment bounds for Basic and Verified accounts', async () => {
    mockCustomerWalletFetch({
      initialBalance: 100,
      initialLedger: [],
      verificationLevel: 'Basic',
    });

    const firstRender = renderCustomerWorkspace();
    expect(await screen.findByText('EGP 100.00')).toBeInTheDocument();
    const basicWalletSection = screen.getByRole('heading', { name: /^wallet$/i }).closest('section')!;
    expect(within(basicWalletSection).getByText('Basic')).toBeInTheDocument();
    expect(within(basicWalletSection).getByText(/5,000 EGP\/day/i)).toBeInTheDocument();
    expect(within(basicWalletSection).getByText(/5–10,000 EGP/i)).toBeInTheDocument();
    firstRender.unmount();

    vi.restoreAllMocks();
    mockCustomerWalletFetch({
      initialBalance: 100,
      initialLedger: [],
      verificationLevel: 'Verified',
    });

    renderCustomerWorkspace();
    expect(await screen.findByText('EGP 100.00')).toBeInTheDocument();
    const verifiedWalletSection = screen.getByRole('heading', { name: /^wallet$/i }).closest('section')!;
    expect(within(verifiedWalletSection).getByText('Verified')).toBeInTheDocument();
    expect(within(verifiedWalletSection).getByText(/30,000 EGP\/day/i)).toBeInTheDocument();
    expect(within(verifiedWalletSection).getByText(/5–10,000 EGP/i)).toBeInTheDocument();
  });
});

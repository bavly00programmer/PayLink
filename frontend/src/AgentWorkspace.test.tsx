import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import type { BillerSummary } from './api/billers';
import type { PaymentResponse } from './api/payments';
import { setStoredToken } from './api/session';

const AGENT_ACCOUNT: AccountSummary = {
  userId: 'agent-1',
  email: 'agent@paylink.test',
  fullName: 'Karim Agent',
  accountType: 'Agent',
  verificationLevel: null,
};

const TARGET_CUSTOMER = {
  userId: 'cust-42',
  email: 'nadia@paylink.test',
  fullName: 'Nadia Hassan',
  accountType: 'Customer',
  verificationLevel: 'Verified' as const,
  availableBalance: 500,
  heldBalance: 0,
  currency: 'EGP',
  isBlocked: false,
  blockedUntilUtc: null,
};

const SAMPLE_BILLERS: BillerSummary[] = [
  {
    id: 1,
    code: 'ELEC',
    name: 'ElectroCo',
    isActive: true,
    services: [
      {
        serviceId: 10,
        billerId: 1,
        billerCode: 'ELEC',
        billerName: 'ElectroCo',
        billerIsActive: true,
        code: 'ELEC-PRE',
        name: 'Prepaid Meter',
        feeCategory: 'Electricity',
        integrationMode: 'LiveAsync',
        minAmount: 10,
        maxAmount: 5000,
        isActive: true,
        requiredInputFields: [
          {
            fieldName: 'meterNumber',
            displayName: 'Meter Number',
            dataType: 'string',
            isRequired: true,
          },
        ],
      },
    ],
  },
];

const AGENT_PAYMENTS: PaymentResponse[] = [
  {
    reference: 'PAY-AG-500',
    customerId: 'cust-42',
    customerName: 'Nadia Hassan',
    customerEmail: 'nadia@paylink.test',
    billerServiceId: 10,
    billAmount: 200,
    feeAmount: 10,
    totalAmount: 210,
    status: 'Completed',
    history: [
      { status: 'Initiated', occurredAt: '2026-12-18T13:00:00Z' },
      { status: 'Completed', occurredAt: '2026-12-18T13:00:03Z' },
    ],
  },
];

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function renderAgentWorkspace(initialPath = '/agent') {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        retry: false,
      },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialPath]}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('Agent Role Workspace', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('agent-token');
    vi.restoreAllMocks();
  });

  it('looks up a target customer by email or ID, shows balance, and refreshes balance after top-up', async () => {
    let customerBalance = 500;
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();

      if (url === '/api/accounts/me') return jsonResponse(AGENT_ACCOUNT);
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') return jsonResponse([]);
      if (url === '/api/agents/commissions') return jsonResponse([]);
      if (url === '/api/wallet') return jsonResponse({ ownerUserId: 'agent-1', currency: 'EGP', availableBalance: 0, heldBalance: 0 });
      if (url === '/api/wallet/ledger') return jsonResponse([]);
      if (url.startsWith('/api/agents/customers/lookup?')) {
        const params = new URLSearchParams(url.split('?')[1]);
        const query = params.get('query');
        if (query === 'nadia@paylink.test' || query === 'cust-42') {
          return jsonResponse({ ...TARGET_CUSTOMER, availableBalance: customerBalance });
        }
        return jsonResponse({ message: 'Not found' }, 404);
      }
      if (url === '/api/agents/wallet-top-ups' && init?.method === 'POST') {
        const body = JSON.parse(String(init.body));
        expect(body).toEqual({ customerId: 'cust-42', amount: 250 });
        customerBalance += 250;
        return jsonResponse({
          reference: 'TOPUP-AGENT-99',
          amount: 250,
          status: 'Completed',
          completedAtUtc: '2026-12-18T14:00:00Z',
        });
      }

      return jsonResponse({ message: `Unhandled ${url}` }, 404);
    });

    renderAgentWorkspace();

    const lookupInput = await screen.findByLabelText(/customer email or id/i);
    fireEvent.change(lookupInput, { target: { value: 'nadia@paylink.test' } });
    fireEvent.click(screen.getByRole('button', { name: /find customer/i }));

    expect(await screen.findByText('Nadia Hassan')).toBeInTheDocument();
    expect(screen.getByText(/EGP 500\.00/)).toBeInTheDocument();

    const amountInput = screen.getByLabelText(/cash top-up amount/i);
    fireEvent.change(amountInput, { target: { value: '250' } });
    fireEvent.click(screen.getByRole('button', { name: /submit cash top-up/i }));

    expect(await screen.findByText(/TOPUP-AGENT-99/)).toBeInTheDocument();
    expect(await screen.findByText(/EGP 750\.00/)).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/agents/wallet-top-ups',
      expect.objectContaining({ method: 'POST' }),
    );
  });

  it('runs Bill Inquiry and pays on behalf of the selected customer with Idempotency-Key reuse on retry', async () => {
    const seenIdempotencyKeys: string[] = [];
    let paymentAttempt = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();

      if (url === '/api/accounts/me') return jsonResponse(AGENT_ACCOUNT);
      if (url === '/api/billers') return jsonResponse(SAMPLE_BILLERS);
      if (url === '/api/payments') {
        if (init?.method === 'POST') {
          paymentAttempt += 1;
          const headers = new Headers(init.headers);
          seenIdempotencyKeys.push(headers.get('Idempotency-Key') ?? '');
          const body = JSON.parse(String(init.body));
          expect(body.customerId).toBe('cust-42');
          expect(body.billerServiceId).toBe(10);
          expect(body.billAmount).toBe(120);
          expect(body.customerInput).toEqual({ meterNumber: 'MTR-9001' });

          if (paymentAttempt === 1) {
            return jsonResponse({ detail: 'Gateway timeout' }, 504);
          }

          return jsonResponse({
            reference: 'PAY-AG-NEW',
            customerId: 'cust-42',
            billerServiceId: 10,
            billAmount: 120,
            feeAmount: 6,
            totalAmount: 126,
            status: 'Accepted',
            history: [{ status: 'Accepted', occurredAt: '2026-12-18T14:10:00Z' }],
          });
        }
        return jsonResponse([]);
      }
      if (url === '/api/payments/PAY-AG-NEW') {
        return jsonResponse({
          reference: 'PAY-AG-NEW',
          customerId: 'cust-42',
          billerServiceId: 10,
          billAmount: 120,
          feeAmount: 6,
          totalAmount: 126,
          status: 'Completed',
          history: [
            { status: 'Accepted', occurredAt: '2026-12-18T14:10:00Z' },
            { status: 'Completed', occurredAt: '2026-12-18T14:10:02Z' },
          ],
        });
      }
      if (url === '/api/payments/PAY-AG-NEW/notifications') return jsonResponse([]);
      if (url === '/api/agents/commissions') return jsonResponse([]);
      if (url === '/api/wallet') return jsonResponse({ ownerUserId: 'agent-1', currency: 'EGP', availableBalance: 2.4, heldBalance: 0 });
      if (url === '/api/wallet/ledger') return jsonResponse([]);
      if (url.startsWith('/api/agents/customers/lookup?')) {
        return jsonResponse({
          ...TARGET_CUSTOMER,
          availableBalance: paymentAttempt >= 2 ? 374 : 500,
        });
      }
      if (url === '/api/bill-inquiries' && init?.method === 'POST') {
        return jsonResponse({
          billerServiceId: 10,
          billerCode: 'ELEC',
          serviceCode: 'ELEC-PRE',
          billAmount: 120,
          feeAmount: 6,
          totalAmount: 126,
          externalReference: 'INQ-77',
          promotionApplied: false,
          promotionName: null,
        });
      }

      return jsonResponse({ message: `Unhandled ${url}` }, 404);
    });

    renderAgentWorkspace();

    const lookupInput = await screen.findByLabelText(/customer email or id/i);
    fireEvent.change(lookupInput, { target: { value: 'nadia@paylink.test' } });
    fireEvent.click(screen.getByRole('button', { name: /find customer/i }));
    await screen.findByText('Nadia Hassan');

    fireEvent.click(screen.getByRole('tab', { name: /pay on behalf/i }));

    const meterInput = await screen.findByLabelText(/meter number/i);
    fireEvent.change(meterInput, { target: { value: 'MTR-9001' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));

    expect(await screen.findByText(/INQ-77/)).toBeInTheDocument();
    expect(screen.queryByLabelText(/^customer id$/i)).not.toBeInTheDocument();
    expect(screen.getByText('Nadia Hassan')).toBeInTheDocument();
    expect(screen.getByText(/nadia@paylink\.test/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /pay bill/i }));
    expect(await screen.findByText(/gateway timeout/i)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /retry payment/i }));
    expect(await screen.findByText(/PAY-AG-NEW/)).toBeInTheDocument();

    await waitFor(
      () => {
        expect(screen.getAllByText('Completed').length).toBeGreaterThan(0);
      },
      { timeout: 3000 },
    );

    expect(seenIdempotencyKeys).toHaveLength(2);
    expect(seenIdempotencyKeys[0]).not.toBe('');
    expect(seenIdempotencyKeys[0]).toBe(seenIdempotencyKeys[1]);
  });

  it('displays agent initiated payment history from GET /payments with earned commission visibility', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();

      if (url === '/api/accounts/me') return jsonResponse(AGENT_ACCOUNT);
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') return jsonResponse(AGENT_PAYMENTS);
      if (url === '/api/agents/commissions') {
        return jsonResponse([
          {
            paymentReference: 'PAY-AG-500',
            agentId: 'agent-1',
            serviceFee: 10,
            amount: 2.5,
            status: 'Credited',
            decisionReason: null,
            updatedAt: '2026-12-18T13:00:04Z',
          },
        ]);
      }

      return jsonResponse({ message: `Unhandled ${url}` }, 404);
    });

    renderAgentWorkspace('/agent?tab=history');

    const historyHeading = await screen.findByRole('heading', { name: /agent payment history/i });
    const historySection = historyHeading.closest('section')!;
    expect(await within(historySection).findByText('PAY-AG-500')).toBeInTheDocument();
    expect(within(historySection).getByText('Nadia Hassan')).toBeInTheDocument();
    expect(within(historySection).getByText('nadia@paylink.test')).toBeInTheDocument();
    expect(within(historySection).queryByText('cust-42')).not.toBeInTheDocument();
    expect(within(historySection).getByText('EGP 210.00')).toBeInTheDocument();
    expect(within(historySection).getAllByText(/EGP 2\.50/).length).toBeGreaterThan(0);
    expect(within(historySection).getByText('Credited')).toBeInTheDocument();
  });

  it('displays Biller Service labels, closes Agent receipt, and short-polls non-terminal history receipts', async () => {
    let pollCount = 0;
    const pendingAgentPayment: PaymentResponse = {
      reference: 'PAY-AG-POLL',
      customerId: 'cust-42',
      billerServiceId: 10,
      billerName: 'AquaCo',
      serviceName: 'Water Bill',
      billAmount: 80,
      feeAmount: 4,
      totalAmount: 84,
      status: 'SentToBiller',
      failureReason: null,
      history: [
        { status: 'Initiated', occurredAt: '2026-12-18T14:10:00Z' },
        { status: 'SentToBiller', occurredAt: '2026-12-18T14:10:01Z' },
      ],
    };

    const completedAgentPayment: PaymentResponse = {
      ...pendingAgentPayment,
      status: 'Completed',
      history: [
        ...pendingAgentPayment.history,
        { status: 'Completed', occurredAt: '2026-12-18T14:10:03Z' },
      ],
    };

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();

      if (url === '/api/accounts/me') return jsonResponse(AGENT_ACCOUNT);
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') {
        return jsonResponse([pollCount > 0 ? completedAgentPayment : pendingAgentPayment]);
      }
      if (url === '/api/payments/PAY-AG-POLL') {
        pollCount += 1;
        return jsonResponse(completedAgentPayment);
      }
      if (url === '/api/payments/PAY-AG-POLL/notifications') return jsonResponse([]);
      if (url === '/api/agents/commissions') return jsonResponse([]);

      return jsonResponse({ message: `Unhandled ${url}` }, 404);
    });

    renderAgentWorkspace('/agent?tab=history');

    const historyHeading = await screen.findByRole('heading', { name: /agent payment history/i });
    const historySection = historyHeading.closest('section')!;
    expect(await within(historySection).findByText(/AquaCo/)).toBeInTheDocument();
    expect(within(historySection).getByText(/Water Bill/)).toBeInTheDocument();

    fireEvent.click(within(historySection).getByRole('button', { name: 'View Receipt' }));

    await waitFor(
      () => {
        expect(pollCount).toBeGreaterThanOrEqual(1);
        const receipt = within(historySection).getByRole('region', { name: 'Payment Receipt' });
        expect(within(receipt).getAllByText('Completed').length).toBeGreaterThan(0);
      },
      { timeout: 4000 },
    );

    const closeButton = within(historySection).getByRole('button', { name: 'Close Receipt' });
    fireEvent.click(closeButton);
    expect(within(historySection).queryByRole('region', { name: 'Payment Receipt' })).not.toBeInTheDocument();
  });

  it('includes an Agent Wallet & Ledger tab that refreshes when payments complete', async () => {
    let agentBalance = 0;
    let ledgerEntries: Array<{
      id: number;
      amount: number;
      entryType: string;
      balanceBucket: string;
      referenceType: string;
      referenceId: string;
      createdAtUtc: string;
    }> = [];

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();

      if (url === '/api/accounts/me') return jsonResponse(AGENT_ACCOUNT);
      if (url === '/api/billers') return jsonResponse(SAMPLE_BILLERS);
      if (url === '/api/payments' && init?.method === 'POST') {
        agentBalance = 4;
        ledgerEntries = [
          {
            id: 1,
            amount: 4,
            entryType: 'Commission',
            balanceBucket: 'Available',
            referenceType: 'Commission',
            referenceId: 'PAY-AG-COMM-1',
            createdAtUtc: '2026-12-18T14:20:00Z',
          },
        ];
        return jsonResponse({
          reference: 'PAY-AG-COMM-1',
          customerId: 'cust-42',
          billerServiceId: 10,
          billAmount: 100,
          feeAmount: 10,
          totalAmount: 110,
          status: 'Completed',
          history: [{ status: 'Completed', occurredAt: '2026-12-18T14:20:00Z' }],
        });
      }
      if (url === '/api/payments') return jsonResponse([]);
      if (url === '/api/payments/PAY-AG-COMM-1/notifications') return jsonResponse([]);
      if (url === '/api/agents/commissions') return jsonResponse([]);
      if (url === '/api/wallet') {
        return jsonResponse({
          ownerUserId: 'agent-1',
          currency: 'EGP',
          availableBalance: agentBalance,
          heldBalance: 0,
        });
      }
      if (url === '/api/wallet/ledger') return jsonResponse(ledgerEntries);
      if (url.startsWith('/api/agents/customers/lookup?')) return jsonResponse(TARGET_CUSTOMER);
      if (url === '/api/bill-inquiries' && init?.method === 'POST') {
        return jsonResponse({
          billerServiceId: 10,
          billerCode: 'ELEC',
          serviceCode: 'ELEC-PRE',
          billAmount: 100,
          feeAmount: 10,
          totalAmount: 110,
          externalReference: 'INQ-COMM',
          promotionApplied: false,
          promotionName: null,
        });
      }

      return jsonResponse({ message: `Unhandled ${url}` }, 404);
    });

    renderAgentWorkspace();

    const lookupInput = await screen.findByLabelText(/customer email or id/i);
    fireEvent.change(lookupInput, { target: { value: 'nadia@paylink.test' } });
    fireEvent.click(screen.getByRole('button', { name: /find customer/i }));
    await screen.findByText('Nadia Hassan');

    fireEvent.click(screen.getByRole('tab', { name: /agent wallet & ledger/i }));
    expect((await screen.findAllByText('EGP 0.00')).length).toBeGreaterThanOrEqual(1);

    fireEvent.click(screen.getByRole('tab', { name: /pay on behalf/i }));
    fireEvent.change(await screen.findByLabelText(/meter number/i), { target: { value: 'MTR-1' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));
    await screen.findByText(/INQ-COMM/);
    fireEvent.click(screen.getByRole('button', { name: /pay bill/i }));
    await screen.findByText(/PAY-AG-COMM-1/);

    fireEvent.click(screen.getByRole('tab', { name: /agent wallet & ledger/i }));
    expect(await screen.findByText('EGP 4.00')).toBeInTheDocument();
    expect(screen.getByText('Commission')).toBeInTheDocument();
    expect(screen.getByText('PAY-AG-COMM-1')).toBeInTheDocument();
  });

  it('disables cash top-up and pay-on-behalf actions when the looked-up customer is blocked', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') return jsonResponse(AGENT_ACCOUNT);
      if (url === '/api/billers') return jsonResponse(SAMPLE_BILLERS);
      if (url === '/api/payments') return jsonResponse([]);
      if (url === '/api/agents/commissions') return jsonResponse([]);
      if (url.startsWith('/api/agents/customers/lookup?')) {
        return jsonResponse({
          ...TARGET_CUSTOMER,
          isBlocked: true,
          blockedUntilUtc: '2026-12-20T00:00:00Z',
        });
      }
      return jsonResponse({ message: `Unhandled ${url}` }, 404);
    });

    renderAgentWorkspace();

    const lookupInput = await screen.findByLabelText(/customer email or id/i);
    fireEvent.change(lookupInput, { target: { value: 'nadia@paylink.test' } });
    fireEvent.click(screen.getByRole('button', { name: /find customer/i }));

    expect(await screen.findByText('Blocked')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /submit cash top-up/i })).toBeDisabled();

    fireEvent.click(screen.getByRole('tab', { name: /pay on behalf/i }));
    expect(await screen.findByText(/blocked — actions disabled/i)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText(/direct bill amount/i), { target: { value: '100' } });
    expect(screen.getByRole('button', { name: /pay bill/i })).toBeDisabled();
  });
});

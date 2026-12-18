import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import { setStoredToken } from './api/session';

const CUSTOMER_ACCOUNT: AccountSummary = {
  userId: 'cust-1',
  email: 'cust@paylink.test',
  fullName: 'Nadia Hassan',
  accountType: 'Customer',
  verificationLevel: 'Verified',
};

const SAMPLE_BILLERS = [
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
        code: 'ELECTRO_BILL',
        name: 'Electricity Bill',
        feeCategory: 'Electricity',
        integrationMode: 'LiveSync',
        minAmount: 10,
        maxAmount: 10000,
        isActive: true,
        requiredInputFields: [
          {
            fieldName: 'MeterNumber',
            displayName: 'Meter Number',
            dataType: 'string',
            isRequired: true,
          },
        ],
      },
    ],
  },
];

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function renderCustomerWorkspace(initialPath = '/customer?tab=pay-bills') {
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

describe('Idempotent Bill Payment, polling, and Receipt', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('customer-token');
    vi.restoreAllMocks();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('pays a bill after Bill Inquiry, displays the receipt with fee and history, and refreshes wallet balance and ledger', async () => {
    let walletFetchCount = 0;
    let ledgerFetchCount = 0;
    let capturedIdempotencyKey: string | null = null;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';

      if (url === '/api/accounts/me') return jsonResponse(CUSTOMER_ACCOUNT);
      if (url === '/api/wallet') {
        walletFetchCount += 1;
        return jsonResponse({
          ownerUserId: 'cust-1',
          currency: 'EGP',
          availableBalance: walletFetchCount === 1 ? 500 : 397.5,
          heldBalance: 0,
        });
      }
      if (url === '/api/wallet/ledger') {
        ledgerFetchCount += 1;
        return jsonResponse(
          ledgerFetchCount === 1
            ? []
            : [
                {
                  id: 1,
                  amount: 102.5,
                  entryType: 'Capture',
                  balanceBucket: 'Available',
                  referenceType: 'Payment',
                  referenceId: 'PAY-1001',
                  createdAtUtc: '2026-12-18T12:00:05Z',
                },
              ],
        );
      }
      if (url === '/api/billers') return jsonResponse(SAMPLE_BILLERS);
      if (url === '/api/bill-inquiries' && method === 'POST') {
        return jsonResponse({
          billerServiceId: 10,
          billerCode: 'ELECTROCO',
          serviceCode: 'ELECTRO_BILL',
          billAmount: 100,
          feeAmount: 2.5,
          totalAmount: 102.5,
          externalReference: 'EXT-100',
        });
      }
      if (url === '/api/payments' && method === 'POST') {
        const headers = new Headers(init?.headers);
        capturedIdempotencyKey = headers.get('Idempotency-Key');
        return jsonResponse({
          reference: 'PAY-1001',
          customerId: 'cust-1',
          billerServiceId: 10,
          billAmount: 100,
          feeAmount: 2.5,
          totalAmount: 102.5,
          status: 'Completed',
          history: [
            { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
            { status: 'FundsHeld', occurredAt: '2026-12-18T12:00:01Z' },
            { status: 'SentToBiller', occurredAt: '2026-12-18T12:00:02Z' },
            { status: 'Completed', occurredAt: '2026-12-18T12:00:03Z' },
          ],
        });
      }

      return jsonResponse({ message: `Unexpected ${method} ${url}` }, 404);
    });

    renderCustomerWorkspace('/customer');

    await screen.findByText('Available Balance');
    fireEvent.click(screen.getByRole('tab', { name: /pay bills/i }));

    const meterInput = await screen.findByLabelText(/Meter Number/i);
    fireEvent.change(meterInput, { target: { value: '12345678' } });
    fireEvent.click(screen.getByRole('button', { name: /Run Bill Inquiry/i }));

    await screen.findByText('Bill Inquiry Summary');

    fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));

    const receipt = await screen.findByRole('region', { name: /Payment Receipt/i });
    expect(receipt).toHaveTextContent('PAY-1001');
    expect(receipt).toHaveTextContent('EGP 100.00');
    expect(receipt).toHaveTextContent('EGP 2.50');
    expect(receipt).toHaveTextContent('EGP 102.50');
    expect(receipt).toHaveTextContent('Completed');
    expect(receipt).toHaveTextContent('Initiated');
    expect(receipt).toHaveTextContent('FundsHeld');
    expect(receipt).toHaveTextContent('SentToBiller');

    expect(capturedIdempotencyKey).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i,
    );
    fireEvent.click(screen.getByRole('tab', { name: /wallet/i }));
    await waitFor(() => {
      expect(walletFetchCount).toBeGreaterThanOrEqual(2);
      expect(ledgerFetchCount).toBeGreaterThanOrEqual(2);
    });
  });

  it('reuses Idempotency-Key on retry after network error and resets it when inputs change or a new payment starts', async () => {
    const sentKeys: string[] = [];
    let attempt = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';

      if (url === '/api/accounts/me') return jsonResponse(CUSTOMER_ACCOUNT);
      if (url === '/api/wallet') {
        return jsonResponse({
          ownerUserId: 'cust-1',
          currency: 'EGP',
          availableBalance: 500,
          heldBalance: 0,
        });
      }
      if (url === '/api/wallet/ledger') return jsonResponse([]);
      if (url === '/api/billers') return jsonResponse(SAMPLE_BILLERS);

      if (url === '/api/payments' && method === 'POST') {
        attempt += 1;
        const headers = new Headers(init?.headers);
        sentKeys.push(headers.get('Idempotency-Key') ?? '');

        if (attempt === 1) {
          throw new TypeError('Network timeout');
        }

        const body = JSON.parse(String(init?.body)) as { billAmount: number };
        return jsonResponse({
          reference: `PAY-${attempt}`,
          customerId: 'cust-1',
          billerServiceId: 10,
          billAmount: body.billAmount,
          feeAmount: 2.5,
          totalAmount: body.billAmount + 2.5,
          status: 'Completed',
          history: [
            { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
            { status: 'Completed', occurredAt: '2026-12-18T12:00:01Z' },
          ],
        });
      }

      return jsonResponse({ message: `Unexpected ${method} ${url}` }, 404);
    });

    renderCustomerWorkspace('/customer');

    await screen.findByText('Available Balance');
    fireEvent.click(screen.getByRole('tab', { name: /pay bills/i }));

    const meterInput = await screen.findByLabelText(/Meter Number/i);
    fireEvent.change(meterInput, { target: { value: '998877' } });

    const amountInput = screen.getByLabelText(/Direct Bill Amount/i);
    fireEvent.change(amountInput, { target: { value: '75' } });

    // Attempt 1 fails with network error
    fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));
    await screen.findByText(/Network timeout/i);

    // Retry without changing inputs -> same Idempotency-Key
    fireEvent.click(screen.getByRole('button', { name: /Retry Payment/i }));
    await screen.findByRole('region', { name: /Payment Receipt/i });

    expect(sentKeys).toHaveLength(2);
    expect(sentKeys[0]).toBeTruthy();
    expect(sentKeys[1]).toBe(sentKeys[0]);

    // Change input -> resets Idempotency-Key
    fireEvent.change(amountInput, { target: { value: '80' } });
    fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));
    await screen.findByText('PAY-3');
    expect(sentKeys).toHaveLength(3);
    expect(sentKeys[2]).not.toBe(sentKeys[0]);

    // Start New Payment -> resets Idempotency-Key
    fireEvent.click(screen.getByRole('button', { name: /Start New Payment/i }));
    fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));
    await screen.findByText('PAY-4');
    expect(sentKeys).toHaveLength(4);
    expect(sentKeys[3]).not.toBe(sentKeys[2]);
  });

  it('short-polls Accepted/SentToBiller payments until terminal status, then stops polling and refreshes wallet', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    let pollCount = 0;
    let walletFetchCount = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';

      if (url === '/api/accounts/me') return jsonResponse(CUSTOMER_ACCOUNT);
      if (url === '/api/wallet') {
        walletFetchCount += 1;
        return jsonResponse({
          ownerUserId: 'cust-1',
          currency: 'EGP',
          availableBalance: walletFetchCount === 1 ? 500 : 447.5,
          heldBalance: 0,
        });
      }
      if (url === '/api/wallet/ledger') return jsonResponse([]);
      if (url === '/api/billers') return jsonResponse(SAMPLE_BILLERS);

      if (url === '/api/payments' && method === 'POST') {
        return jsonResponse({
          reference: 'PAY-2002',
          customerId: 'cust-1',
          billerServiceId: 10,
          billAmount: 50,
          feeAmount: 2.5,
          totalAmount: 52.5,
          status: 'SentToBiller',
          history: [
            { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
            { status: 'FundsHeld', occurredAt: '2026-12-18T12:00:01Z' },
            { status: 'SentToBiller', occurredAt: '2026-12-18T12:00:02Z' },
          ],
        });
      }

      if (url === '/api/payments/PAY-2002' && method === 'GET') {
        pollCount += 1;
        const isTerminal = pollCount >= 2;
        return jsonResponse({
          reference: 'PAY-2002',
          customerId: 'cust-1',
          billerServiceId: 10,
          billAmount: 50,
          feeAmount: 2.5,
          totalAmount: 52.5,
          status: isTerminal ? 'Completed' : 'SentToBiller',
          history: isTerminal
            ? [
                { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
                { status: 'FundsHeld', occurredAt: '2026-12-18T12:00:01Z' },
                { status: 'SentToBiller', occurredAt: '2026-12-18T12:00:02Z' },
                { status: 'Completed', occurredAt: '2026-12-18T12:00:05Z' },
              ]
            : [
                { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
                { status: 'FundsHeld', occurredAt: '2026-12-18T12:00:01Z' },
                { status: 'SentToBiller', occurredAt: '2026-12-18T12:00:02Z' },
              ],
        });
      }

      return jsonResponse({ message: `Unexpected ${method} ${url}` }, 404);
    });

    renderCustomerWorkspace('/customer');

    await screen.findByText('Available Balance');
    fireEvent.click(screen.getByRole('tab', { name: /pay bills/i }));

    const meterInput = await screen.findByLabelText(/Meter Number/i);
    fireEvent.change(meterInput, { target: { value: '554433' } });
    fireEvent.change(screen.getByLabelText(/Direct Bill Amount/i), { target: { value: '50' } });

    fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));

    await screen.findByText(/Awaiting Biller Callback resolution/i);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1600);
    });

    const receipt = await screen.findByRole('region', { name: /Payment Receipt/i });
    expect(receipt).toHaveTextContent('Completed');
    expect(screen.queryByText(/Awaiting Biller Callback resolution/i)).not.toBeInTheDocument();
    const terminalPollCount = pollCount;
    expect(terminalPollCount).toBe(2);

    // Advance timers further to confirm polling has stopped
    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    expect(pollCount).toBe(terminalPollCount);
    fireEvent.click(screen.getByRole('tab', { name: /wallet/i }));
    await waitFor(() => {
      expect(walletFetchCount).toBeGreaterThanOrEqual(2);
    });
  });

  it('displays immediate Refused (Failed) and Timeout (Unknown) Biller Outcomes without polling', async () => {
    let getPaymentCalls = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';

      if (url === '/api/accounts/me') return jsonResponse(CUSTOMER_ACCOUNT);
      if (url === '/api/wallet') {
        return jsonResponse({
          ownerUserId: 'cust-1',
          currency: 'EGP',
          availableBalance: 500,
          heldBalance: 0,
        });
      }
      if (url === '/api/wallet/ledger') return jsonResponse([]);
      if (url === '/api/billers') return jsonResponse(SAMPLE_BILLERS);

      if (url === '/api/payments' && method === 'POST') {
        const body = JSON.parse(String(init?.body)) as { billAmount: number };
        const status = body.billAmount === 99 ? 'Unknown' : 'Failed';
        return jsonResponse({
          reference: `PAY-${status}`,
          customerId: 'cust-1',
          billerServiceId: 10,
          billAmount: body.billAmount,
          feeAmount: 2.5,
          totalAmount: body.billAmount + 2.5,
          status,
          history: [
            { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
            { status: 'FundsHeld', occurredAt: '2026-12-18T12:00:01Z' },
            { status: 'SentToBiller', occurredAt: '2026-12-18T12:00:02Z' },
            { status, occurredAt: '2026-12-18T12:00:03Z' },
          ],
        });
      }

      if (url.startsWith('/api/payments/') && !url.endsWith('/notifications') && method === 'GET') {
        getPaymentCalls += 1;
      }

      return jsonResponse({ message: `Unexpected ${method} ${url}` }, 404);
    });

    renderCustomerWorkspace('/customer');

    await screen.findByText('Available Balance');
    fireEvent.click(screen.getByRole('tab', { name: /pay bills/i }));

    const meterInput = await screen.findByLabelText(/Meter Number/i);
    fireEvent.change(meterInput, { target: { value: '12345' } });
    const amountInput = screen.getByLabelText(/Direct Bill Amount/i);
    fireEvent.change(amountInput, { target: { value: '13' } });

    fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));
    const refusedReceipt = await screen.findByRole('region', { name: /Payment Receipt/i });
    expect(refusedReceipt).toHaveTextContent('Failed');
    expect(refusedReceipt).toHaveTextContent(/Biller refused this payment/i);

    fireEvent.change(amountInput, { target: { value: '99' } });
    fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));
    const timeoutReceipt = await screen.findByText('PAY-Unknown');
    expect(timeoutReceipt).toBeInTheDocument();
    expect(screen.getByRole('region', { name: /Payment Receipt/i })).toHaveTextContent(
      /Biller request timed out/i,
    );
    expect(getPaymentCalls).toBe(0);
  });

  it('resets Idempotency-Key and keeps Pay Bill wording on non-retryable 4xx payment failures', async () => {
    const sentKeys: string[] = [];
    let attempt = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';

      if (url === '/api/accounts/me') return jsonResponse(CUSTOMER_ACCOUNT);
      if (url === '/api/wallet') {
        return jsonResponse({
          ownerUserId: 'cust-1',
          currency: 'EGP',
          availableBalance: 500,
          heldBalance: 0,
        });
      }
      if (url === '/api/wallet/ledger') return jsonResponse([]);
      if (url === '/api/billers') return jsonResponse(SAMPLE_BILLERS);

      if (url === '/api/payments' && method === 'POST') {
        attempt += 1;
        const headers = new Headers(init?.headers);
        sentKeys.push(headers.get('Idempotency-Key') ?? '');

        if (attempt === 1) {
          return jsonResponse({ detail: 'Insufficient wallet balance.' }, 422);
        }

        return jsonResponse({
          reference: 'PAY-4XX-RECOVERED',
          customerId: 'cust-1',
          billerServiceId: 10,
          billAmount: 75,
          feeAmount: 2.5,
          totalAmount: 77.5,
          status: 'Completed',
          history: [{ status: 'Completed', occurredAt: '2026-12-18T12:00:01Z' }],
        });
      }

      return jsonResponse({ message: `Unexpected ${method} ${url}` }, 404);
    });

    renderCustomerWorkspace('/customer');

    await screen.findByText('Available Balance');
    fireEvent.click(screen.getByRole('tab', { name: /pay bills/i }));

    const meterInput = await screen.findByLabelText(/Meter Number/i);
    fireEvent.change(meterInput, { target: { value: '998877' } });

    const amountInput = screen.getByLabelText(/Direct Bill Amount/i);
    fireEvent.change(amountInput, { target: { value: '75' } });

    fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));
    await screen.findByText(/Insufficient wallet balance\./i);

    expect(screen.queryByRole('button', { name: /Retry Payment/i })).not.toBeInTheDocument();
    const payButton = screen.getByRole('button', { name: /Pay Bill/i });
    fireEvent.click(payButton);

    await screen.findByText('PAY-4XX-RECOVERED');
    expect(sentKeys).toHaveLength(2);
    expect(sentKeys[0]).toBeTruthy();
    expect(sentKeys[1]).toBeTruthy();
    expect(sentKeys[1]).not.toBe(sentKeys[0]);
  });
});

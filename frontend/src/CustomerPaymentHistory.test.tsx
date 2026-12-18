import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import type { PaymentResponse } from './api/payments';
import { setStoredToken } from './api/session';

const CUSTOMER_ACCOUNT: AccountSummary = {
  userId: 'cust-1',
  email: 'cust@paylink.test',
  fullName: 'Nadia Hassan',
  accountType: 'Customer',
  verificationLevel: 'Verified',
};

const SAMPLE_PAYMENTS: PaymentResponse[] = [
  {
    reference: 'PAY-200',
    customerId: 'cust-1',
    billerServiceId: 10,
    billAmount: 150,
    feeAmount: 5,
    totalAmount: 155,
    status: 'Completed',
    history: [
      { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
      { status: 'FundsHeld', occurredAt: '2026-12-18T12:00:01Z' },
      { status: 'SentToBiller', occurredAt: '2026-12-18T12:00:02Z' },
      { status: 'Completed', occurredAt: '2026-12-18T12:00:03Z' },
    ],
  },
  {
    reference: 'PAY-100',
    customerId: 'cust-1',
    billerServiceId: 10,
    billAmount: 50,
    feeAmount: 5,
    totalAmount: 55,
    status: 'Failed',
    history: [
      { status: 'Initiated', occurredAt: '2026-12-18T09:00:00Z' },
      { status: 'Failed', occurredAt: '2026-12-18T09:00:02Z' },
    ],
  },
];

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
      <MemoryRouter initialEntries={['/customer?tab=history']}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('Customer payment history and refund request flow', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('customer-token');
    vi.restoreAllMocks();
  });

  it('lists past payments with status badges and opens the full receipt view', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();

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
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') return jsonResponse(SAMPLE_PAYMENTS);
      if (url === '/api/payments/PAY-200/notifications') {
        return jsonResponse([
          {
            channel: 'SMS',
            status: 'Sent',
            createdAt: '2026-12-18T12:00:03Z',
            updatedAt: '2026-12-18T12:00:04Z',
            sentAt: '2026-12-18T12:00:04Z',
            nextRetryAt: null,
          },
        ]);
      }
      if (url === '/api/payments/PAY-200/refund-requests') return jsonResponse([]);

      throw new Error(`Unexpected fetch to ${url}`);
    });

    renderCustomerWorkspace();

    const historySection = await screen.findByRole('region', { name: 'Payment History' });
    expect(await within(historySection).findByText('PAY-200')).toBeInTheDocument();
    expect(within(historySection).getByText('Completed')).toBeInTheDocument();
    expect(within(historySection).getByText('EGP 155.00')).toBeInTheDocument();

    expect(within(historySection).getByText('PAY-100')).toBeInTheDocument();
    expect(within(historySection).getByText('Failed')).toBeInTheDocument();
    expect(within(historySection).getByText('EGP 55.00')).toBeInTheDocument();

    const viewButtons = within(historySection).getAllByRole('button', { name: 'View Receipt' });
    fireEvent.click(viewButtons[0]);

    const receipt = await within(historySection).findByRole('region', { name: 'Payment Receipt' });
    expect(within(receipt).getByText('PAY-200')).toBeInTheDocument();
    expect(within(receipt).getByText('Status Transition History')).toBeInTheDocument();
    expect(await within(receipt).findByText('SMS')).toBeInTheDocument();
    expect(within(receipt).getByText('Sent')).toBeInTheDocument();
  });

  it('submits a refund request on an eligible Completed payment and displays confirmation', async () => {
    let capturedBody: { amount: number; disputeReason: string } | null = null;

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
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') return jsonResponse(SAMPLE_PAYMENTS);
      if (url === '/api/payments/PAY-200/notifications') return jsonResponse([]);
      if (url === '/api/payments/PAY-200/refund-requests' && method === 'GET') return jsonResponse([]);
      if (url === '/api/payments/PAY-200/refund-requests' && method === 'POST') {
        capturedBody = JSON.parse(String(init?.body)) as { amount: number; disputeReason: string };
        return jsonResponse(
          {
            id: 'ref-123',
            paymentReference: 'PAY-200',
            customerId: 'cust-1',
            amount: capturedBody.amount,
            disputeReason: capturedBody.disputeReason,
            status: 'PendingApproval',
            requestedAtUtc: '2026-12-18T12:05:00Z',
            approvedBy: null,
            approvalRationale: null,
            approvedAtUtc: null,
          },
          201,
        );
      }

      throw new Error(`Unexpected fetch to ${method} ${url}`);
    });

    renderCustomerWorkspace();

    const historySection = await screen.findByRole('region', { name: 'Payment History' });
    const viewButtons = await within(historySection).findAllByRole('button', { name: 'View Receipt' });
    fireEvent.click(viewButtons[0]);

    const refundSection = await within(historySection).findByRole('region', { name: 'Refund Request' });
    const amountInput = await within(refundSection).findByLabelText(/Refund Amount/i);
    const reasonInput = within(refundSection).getByLabelText(/Dispute Reason/i);

    fireEvent.change(amountInput, { target: { value: '155' } });
    fireEvent.change(reasonInput, { target: { value: 'Duplicate charge' } });
    fireEvent.click(within(refundSection).getByRole('button', { name: 'Submit Refund Request' }));

    expect(
      await within(refundSection).findByText(
        /Refund request submitted \(PendingApproval\) for EGP 155\.00/i,
      ),
    ).toBeInTheDocument();
    expect(capturedBody).toEqual({ amount: 155, disputeReason: 'Duplicate charge' });
  });

  it('hides refund form for ineligible payments and displays validation and conflict errors', async () => {
    let refundPostCount = 0;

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
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') return jsonResponse(SAMPLE_PAYMENTS);
      if (url === '/api/payments/PAY-100/notifications') return jsonResponse([]);
      if (url === '/api/payments/PAY-200/notifications') return jsonResponse([]);
      if (url === '/api/payments/PAY-200/refund-requests' && method === 'GET') return jsonResponse([]);
      if (url === '/api/payments/PAY-200/refund-requests' && method === 'POST') {
        refundPostCount += 1;
        return jsonResponse({ message: 'A refund request already exists for this payment.' }, 409);
      }

      throw new Error(`Unexpected fetch to ${method} ${url}`);
    });

    renderCustomerWorkspace();

    const historySection = await screen.findByRole('region', { name: 'Payment History' });
    const viewButtons = await within(historySection).findAllByRole('button', { name: 'View Receipt' });

    // Failed payment (PAY-100) is not eligible for refund request
    fireEvent.click(viewButtons[1]);
    await within(historySection).findByRole('region', { name: 'Payment Receipt' });
    expect(within(historySection).queryByRole('region', { name: 'Refund Request' })).not.toBeInTheDocument();

    // Completed payment (PAY-200) is eligible
    fireEvent.click(within(historySection).getAllByRole('button', { name: 'View Receipt' })[0]);
    const refundSection = await within(historySection).findByRole('region', { name: 'Refund Request' });

    // Client-side validation: missing dispute reason
    fireEvent.click(await within(refundSection).findByRole('button', { name: 'Submit Refund Request' }));
    expect(await within(refundSection).findByRole('alert')).toHaveTextContent(/Dispute reason is required/i);
    expect(refundPostCount).toBe(0);

    // Client-side validation: amount exceeds total
    fireEvent.change(within(refundSection).getByLabelText(/Refund Amount/i), { target: { value: '999' } });
    fireEvent.change(within(refundSection).getByLabelText(/Dispute Reason/i), { target: { value: 'Overcharged' } });
    fireEvent.click(within(refundSection).getByRole('button', { name: 'Submit Refund Request' }));
    expect(await within(refundSection).findByRole('alert')).toHaveTextContent(/cannot exceed/i);
    expect(refundPostCount).toBe(0);

    // Server-side 409 Conflict error
    fireEvent.change(within(refundSection).getByLabelText(/Refund Amount/i), { target: { value: '155' } });
    fireEvent.click(within(refundSection).getByRole('button', { name: 'Submit Refund Request' }));
    expect(await within(refundSection).findByRole('alert')).toHaveTextContent(
      'A refund request already exists for this payment.',
    );
    expect(refundPostCount).toBe(1);
  });

  it('displays Biller Service labels in history and short-polls non-terminal receipts until terminal', async () => {
    let pollCount = 0;
    const pendingPayment: PaymentResponse = {
      reference: 'PAY-POLL-1',
      customerId: 'cust-1',
      billerServiceId: 10,
      billerName: 'ElectroCo',
      serviceName: 'Electricity Bill',
      billAmount: 120,
      feeAmount: 5,
      totalAmount: 125,
      status: 'Accepted',
      failureReason: null,
      history: [
        { status: 'Initiated', occurredAt: '2026-12-18T14:00:00Z' },
        { status: 'Accepted', occurredAt: '2026-12-18T14:00:01Z' },
      ],
    };

    const completedPayment: PaymentResponse = {
      ...pendingPayment,
      status: 'Completed',
      history: [
        ...pendingPayment.history,
        { status: 'Completed', occurredAt: '2026-12-18T14:00:03Z' },
      ],
    };

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();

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
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') {
        return jsonResponse([pollCount > 0 ? completedPayment : pendingPayment]);
      }
      if (url === '/api/payments/PAY-POLL-1') {
        pollCount += 1;
        return jsonResponse(pollCount >= 1 ? completedPayment : pendingPayment);
      }
      if (url === '/api/payments/PAY-POLL-1/notifications') return jsonResponse([]);
      if (url === '/api/payments/PAY-POLL-1/refund-requests') return jsonResponse([]);

      throw new Error(`Unexpected fetch to ${url}`);
    });

    renderCustomerWorkspace();

    const historySection = await screen.findByRole('region', { name: 'Payment History' });
    expect(await within(historySection).findByText(/ElectroCo/)).toBeInTheDocument();
    expect(within(historySection).getByText(/Electricity Bill/)).toBeInTheDocument();

    fireEvent.click(within(historySection).getByRole('button', { name: 'View Receipt' }));

    await waitFor(
      () => {
        expect(pollCount).toBeGreaterThanOrEqual(1);
        const receipt = within(historySection).getByRole('region', { name: 'Payment Receipt' });
        expect(within(receipt).getAllByText('Completed').length).toBeGreaterThan(0);
      },
      { timeout: 4000 },
    );
  });

  it('displays existing refund requests with status badge and Support rationale, and locks form for PendingApproval or Approved', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();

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
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') return jsonResponse(SAMPLE_PAYMENTS);
      if (url === '/api/payments/PAY-200/notifications') return jsonResponse([]);
      if (url === '/api/payments/PAY-200/refund-requests') {
        return jsonResponse([
          {
            id: 'ref-approved',
            paymentReference: 'PAY-200',
            customerId: 'cust-1',
            amount: 155,
            disputeReason: 'Duplicate charge',
            status: 'Approved',
            requestedAtUtc: '2026-12-18T12:05:00Z',
            approvedBy: 'support-1',
            approvalRationale: 'Confirmed duplicate with biller',
            approvedAtUtc: '2026-12-18T12:10:00Z',
            rejectedBy: null,
            rejectionRationale: null,
            rejectedAtUtc: null,
          },
        ]);
      }

      throw new Error(`Unexpected fetch to ${url}`);
    });

    renderCustomerWorkspace();

    const historySection = await screen.findByRole('region', { name: 'Payment History' });
    const viewButtons = await within(historySection).findAllByRole('button', { name: 'View Receipt' });
    fireEvent.click(viewButtons[0]);

    const refundSection = await within(historySection).findByRole('region', { name: 'Refund Request' });
    expect(await within(refundSection).findByText('Approved')).toBeInTheDocument();
    expect(within(refundSection).getByText('EGP 155.00')).toBeInTheDocument();
    expect(within(refundSection).getByText(/Duplicate charge/)).toBeInTheDocument();
    expect(within(refundSection).getByText(/Confirmed duplicate with biller/)).toBeInTheDocument();
    expect(
      within(refundSection).queryByRole('button', { name: 'Submit Refund Request' }),
    ).not.toBeInTheDocument();
  });

  it('displays Rejected refund rationale while keeping the form unlocked for resubmission, then locks after submit', async () => {
    let submitted = false;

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
      if (url === '/api/billers') return jsonResponse([]);
      if (url === '/api/payments') return jsonResponse(SAMPLE_PAYMENTS);
      if (url === '/api/payments/PAY-200/notifications') return jsonResponse([]);
      if (url === '/api/payments/PAY-200/refund-requests' && method === 'GET') {
        return jsonResponse(
          submitted
            ? [
                {
                  id: 'ref-new',
                  paymentReference: 'PAY-200',
                  customerId: 'cust-1',
                  amount: 155,
                  disputeReason: 'Updated evidence',
                  status: 'PendingApproval',
                  requestedAtUtc: '2026-12-18T12:20:00Z',
                  approvedBy: null,
                  approvalRationale: null,
                  approvedAtUtc: null,
                  rejectedBy: null,
                  rejectionRationale: null,
                  rejectedAtUtc: null,
                },
                {
                  id: 'ref-old',
                  paymentReference: 'PAY-200',
                  customerId: 'cust-1',
                  amount: 155,
                  disputeReason: 'First dispute',
                  status: 'Rejected',
                  requestedAtUtc: '2026-12-18T12:05:00Z',
                  approvedBy: null,
                  approvalRationale: null,
                  approvedAtUtc: null,
                  rejectedBy: 'support-1',
                  rejectionRationale: 'Need receipt attachment',
                  rejectedAtUtc: '2026-12-18T12:10:00Z',
                },
              ]
            : [
                {
                  id: 'ref-old',
                  paymentReference: 'PAY-200',
                  customerId: 'cust-1',
                  amount: 155,
                  disputeReason: 'First dispute',
                  status: 'Rejected',
                  requestedAtUtc: '2026-12-18T12:05:00Z',
                  approvedBy: null,
                  approvalRationale: null,
                  approvedAtUtc: null,
                  rejectedBy: 'support-1',
                  rejectionRationale: 'Need receipt attachment',
                  rejectedAtUtc: '2026-12-18T12:10:00Z',
                },
              ],
        );
      }
      if (url === '/api/payments/PAY-200/refund-requests' && method === 'POST') {
        submitted = true;
        return jsonResponse(
          {
            id: 'ref-new',
            paymentReference: 'PAY-200',
            customerId: 'cust-1',
            amount: 155,
            disputeReason: 'Updated evidence',
            status: 'PendingApproval',
            requestedAtUtc: '2026-12-18T12:20:00Z',
            approvedBy: null,
            approvalRationale: null,
            approvedAtUtc: null,
            rejectedBy: null,
            rejectionRationale: null,
            rejectedAtUtc: null,
          },
          201,
        );
      }

      throw new Error(`Unexpected fetch to ${method} ${url}`);
    });

    renderCustomerWorkspace();

    const historySection = await screen.findByRole('region', { name: 'Payment History' });
    const viewButtons = await within(historySection).findAllByRole('button', { name: 'View Receipt' });
    fireEvent.click(viewButtons[0]);

    const refundSection = await within(historySection).findByRole('region', { name: 'Refund Request' });
    expect(await within(refundSection).findByText('Rejected')).toBeInTheDocument();
    expect(within(refundSection).getByText(/Need receipt attachment/)).toBeInTheDocument();

    // Form is still available when only Rejected exists
    fireEvent.change(within(refundSection).getByLabelText(/Dispute Reason/i), {
      target: { value: 'Updated evidence' },
    });
    fireEvent.click(within(refundSection).getByRole('button', { name: 'Submit Refund Request' }));

    expect(
      await within(refundSection).findByText(
        /Refund request submitted \(PendingApproval\) for EGP 155\.00/i,
      ),
    ).toBeInTheDocument();
    await waitFor(() => {
      expect(
        within(refundSection).queryByRole('button', { name: 'Submit Refund Request' }),
      ).not.toBeInTheDocument();
    });
  });
});

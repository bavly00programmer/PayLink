import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import type { RefundRequestDto } from './api/payments';
import { setStoredToken } from './api/session';
import { AuthProvider } from './auth/AuthContext';

const SUPPORT_ACCOUNT: AccountSummary = {
  userId: 'support-1',
  email: 'support@paylink.test',
  fullName: 'Support Employee',
  accountType: 'SupportEmployee',
  verificationLevel: null,
};

interface MockCustomer {
  userId: string;
  email: string;
  fullName: string;
  phoneNumber: string | null;
  verificationLevel: 'Basic' | 'Verified';
  isBlocked: boolean;
  blockedUntilUtc: string | null;
  createdAtUtc: string;
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function makeRefundRequests(): RefundRequestDto[] {
  return [
    {
      id: 'refund-1',
      paymentReference: 'PAY-200',
      customerId: 'cust-1',
      amount: 155,
      disputeReason: 'Duplicate charge',
      status: 'PendingApproval',
      requestedAtUtc: '2026-12-18T12:05:00Z',
      approvedBy: null,
      approvalRationale: null,
      approvedAtUtc: null,
      rejectedBy: null,
      rejectionRationale: null,
      rejectedAtUtc: null,
    },
    {
      id: 'refund-2',
      paymentReference: 'PAY-300',
      customerId: 'cust-2',
      amount: 80,
      disputeReason: 'Paid wrong bill',
      status: 'PendingApproval',
      requestedAtUtc: '2026-12-18T12:10:00Z',
      approvedBy: null,
      approvalRationale: null,
      approvedAtUtc: null,
      rejectedBy: null,
      rejectionRationale: null,
      rejectedAtUtc: null,
    },
  ];
}

function makeCustomers(): MockCustomer[] {
  return [
    {
      userId: 'cust-1',
      email: 'alice@paylink.test',
      fullName: 'Alice Smith',
      phoneNumber: '+201000000201',
      verificationLevel: 'Basic',
      isBlocked: false,
      blockedUntilUtc: null,
      createdAtUtc: '2026-12-18T10:00:00Z',
    },
    {
      userId: 'cust-2',
      email: 'bob@paylink.test',
      fullName: 'Bob Jones',
      phoneNumber: '+201000000202',
      verificationLevel: 'Verified',
      isBlocked: true,
      blockedUntilUtc: null,
      createdAtUtc: '2026-12-18T09:00:00Z',
    },
  ];
}

function renderSupportWorkspace(initialPath = '/support') {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <MemoryRouter initialEntries={[initialPath]}>
          <App />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

describe('Support refund review & approval workspace', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('support-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('renders the pending refund queue with payment reference, amount, and dispute reason', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;

      if (path === '/api/accounts/me') return jsonResponse(SUPPORT_ACCOUNT);
      if (path === '/api/support/refund-requests') return jsonResponse(makeRefundRequests());
      if (path === '/api/admin/customers') return jsonResponse(makeCustomers());
      return jsonResponse({ message: `Unhandled ${path}` }, 404);
    });

    renderSupportWorkspace();

    const queue = await screen.findByRole('region', { name: 'Pending Refund Requests' });
    expect(await within(queue).findByText('PAY-200')).toBeInTheDocument();
    expect(within(queue).getByText('EGP 155.00')).toBeInTheDocument();
    expect(within(queue).getByText('Duplicate charge')).toBeInTheDocument();
    expect(within(queue).getByText('PAY-300')).toBeInTheDocument();
    expect(within(queue).getByText('Paid wrong bill')).toBeInTheDocument();
  });

  it('requires a rationale, then approves a refund request and removes it from the queue', async () => {
    const refunds = makeRefundRequests();
    let approvePostCount = 0;
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (path === '/api/accounts/me') return jsonResponse(SUPPORT_ACCOUNT);
      if (path === '/api/admin/customers') return jsonResponse(makeCustomers());
      if (path === '/api/support/refund-requests' && method === 'GET') {
        return jsonResponse(refunds.filter((r) => r.status === 'PendingApproval'));
      }
      if (path === '/api/support/refund-requests/refund-1/approve' && method === 'POST') {
        approvePostCount += 1;
        const body = JSON.parse(String(init?.body ?? '{}')) as { rationale?: string };
        const target = refunds.find((r) => r.id === 'refund-1')!;
        target.status = 'Approved';
        target.approvedBy = 'support-1';
        target.approvalRationale = body.rationale ?? null;
        return jsonResponse(target);
      }
      return jsonResponse({ message: `Unhandled ${method} ${path}` }, 404);
    });

    renderSupportWorkspace();

    const queue = await screen.findByRole('region', { name: 'Pending Refund Requests' });
    const firstRow = (await within(queue).findByText('PAY-200')).closest('li')!;

    // Blank rationale is rejected client-side; no POST is sent.
    fireEvent.click(within(firstRow).getByRole('button', { name: 'Approve Refund' }));
    expect(await within(queue).findByRole('alert')).toHaveTextContent(/rationale is required/i);
    expect(approvePostCount).toBe(0);

    fireEvent.change(within(firstRow).getByLabelText(/Rationale for PAY-200/i), {
      target: { value: 'Verified duplicate with biller' },
    });
    fireEvent.click(within(firstRow).getByRole('button', { name: 'Approve Refund' }));

    await waitFor(() => {
      expect(within(queue).queryByText('PAY-200')).not.toBeInTheDocument();
    });
    expect(within(queue).getByText('PAY-300')).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent(/PAY-200.*approved/i);
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/support/refund-requests/refund-1/approve',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ rationale: 'Verified duplicate with biller' }),
      }),
    );
  });

  it('rejects a refund request with a rationale and surfaces API conflict errors in the UI', async () => {
    const refunds = makeRefundRequests();
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (path === '/api/accounts/me') return jsonResponse(SUPPORT_ACCOUNT);
      if (path === '/api/admin/customers') return jsonResponse(makeCustomers());
      if (path === '/api/support/refund-requests' && method === 'GET') {
        return jsonResponse(refunds.filter((r) => r.status === 'PendingApproval'));
      }
      if (path === '/api/support/refund-requests/refund-2/reject' && method === 'POST') {
        const body = JSON.parse(String(init?.body ?? '{}')) as { rationale?: string };
        if (!body.rationale?.trim()) {
          return jsonResponse({ message: 'Rejection rationale is required.' }, 400);
        }
        const target = refunds.find((r) => r.id === 'refund-2')!;
        target.status = 'Rejected';
        target.rejectedBy = 'support-1';
        target.rejectionRationale = body.rationale;
        return jsonResponse(target);
      }
      if (path === '/api/support/refund-requests/refund-1/approve' && method === 'POST') {
        return jsonResponse(
          { message: 'Only pending refund requests can be approved.' },
          409,
        );
      }
      return jsonResponse({ message: `Unhandled ${method} ${path}` }, 404);
    });

    renderSupportWorkspace();

    const queue = await screen.findByRole('region', { name: 'Pending Refund Requests' });

    // Reject PAY-300 with a documented rationale.
    const secondRow = (await within(queue).findByText('PAY-300')).closest('li')!;
    fireEvent.change(within(secondRow).getByLabelText(/Rationale for PAY-300/i), {
      target: { value: 'Biller confirmed the charge was valid' },
    });
    fireEvent.click(within(secondRow).getByRole('button', { name: 'Reject Refund' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
    expect(within(queue).getByText('PAY-300')).toBeInTheDocument();

    fireEvent.click(within(secondRow).getByRole('button', { name: 'Reject Refund' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Reject Refund' }));

    await waitFor(() => {
      expect(within(queue).queryByText('PAY-300')).not.toBeInTheDocument();
    });
    expect(screen.getByRole('status')).toHaveTextContent(/PAY-300.*rejected/i);

    // A 409 conflict from the API is surfaced clearly and the request stays queued.
    const firstRow = within(queue).getByText('PAY-200').closest('li')!;
    fireEvent.change(within(firstRow).getByLabelText(/Rationale for PAY-200/i), {
      target: { value: 'Verified duplicate' },
    });
    fireEvent.click(within(firstRow).getByRole('button', { name: 'Approve Refund' }));

    expect(await within(queue).findByRole('alert')).toHaveTextContent(
      'Only pending refund requests can be approved.',
    );
    expect(within(queue).getByText('PAY-200')).toBeInTheDocument();
  });

  it('blocks and unblocks customer accounts from the Support workspace', async () => {
    const customers = makeCustomers();
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (path === '/api/accounts/me') return jsonResponse(SUPPORT_ACCOUNT);
      if (path === '/api/support/refund-requests') return jsonResponse([]);
      if (path === '/api/admin/customers' && method === 'GET') {
        return jsonResponse(customers.map((c) => ({ ...c })));
      }
      if (path === '/api/admin/accounts/customers/cust-1/block' && method === 'POST') {
        customers.find((c) => c.userId === 'cust-1')!.isBlocked = true;
        return new Response(null, { status: 204 });
      }
      if (path === '/api/admin/accounts/customers/cust-2/unblock' && method === 'POST') {
        customers.find((c) => c.userId === 'cust-2')!.isBlocked = false;
        return new Response(null, { status: 204 });
      }
      return jsonResponse({ message: `Unhandled ${method} ${path}` }, 404);
    });

    renderSupportWorkspace('/support?tab=customers');

    const accounts = await screen.findByRole('region', { name: 'Customer Accounts' });
    const aliceRow = (await within(accounts).findByText('alice@paylink.test')).closest('tr')!;
    const bobRow = within(accounts).getByText('bob@paylink.test').closest('tr')!;

    fireEvent.click(within(aliceRow).getByRole('button', { name: /^Block$/i }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /^Cancel$/i }));
    expect(within(aliceRow).getByText('Active')).toBeInTheDocument();

    fireEvent.click(within(aliceRow).getByRole('button', { name: /^Block$/i }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /block customer/i }));
    await waitFor(() => {
      expect(within(aliceRow).getByText('Blocked')).toBeInTheDocument();
    });
    expect(within(accounts).getByRole('status')).toHaveTextContent(/Alice Smith.*blocked/i);

    fireEvent.click(within(bobRow).getByRole('button', { name: /^Unblock$/i }));
    await waitFor(() => {
      expect(within(bobRow).getByText('Active')).toBeInTheDocument();
    });
    expect(within(accounts).getByRole('status')).toHaveTextContent(/Bob Jones.*unblocked/i);

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/admin/accounts/customers/cust-1/block',
      expect.objectContaining({ method: 'POST' }),
    );
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/admin/accounts/customers/cust-2/unblock',
      expect.objectContaining({ method: 'POST' }),
    );
  });

  it('searches a payment by reference in the Search Payment tab and handles 404s', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;

      if (path === '/api/accounts/me') return jsonResponse(SUPPORT_ACCOUNT);
      if (path === '/api/support/refund-requests') return jsonResponse([]);
      if (path === '/api/payments/PAY-MISSING') {
        return jsonResponse({ message: 'Payment not found.' }, 404);
      }
      if (path === '/api/payments/PAY-200') {
        return jsonResponse({
          reference: 'PAY-200',
          customerId: 'cust-1',
          billerServiceId: 1,
          billAmount: 150,
          feeAmount: 5,
          totalAmount: 155,
          status: 'Completed',
          history: [
            { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
            { status: 'Completed', occurredAt: '2026-12-18T12:01:00Z' },
          ],
        });
      }
      if (path === '/api/payments/PAY-200/notifications') {
        return jsonResponse([
          {
            channel: 'SMS',
            status: 'Sent',
            createdAt: '2026-12-18T12:01:01Z',
            updatedAt: '2026-12-18T12:01:02Z',
            sentAt: '2026-12-18T12:01:02Z',
            nextRetryAt: null,
          },
        ]);
      }
      return jsonResponse({ message: `Unhandled GET ${path}` }, 404);
    });

    renderSupportWorkspace('/support');

    const searchTab = await screen.findByRole('tab', { name: 'Search Payment' });
    fireEvent.click(searchTab);

    const searchRegion = await screen.findByRole('region', { name: 'Search Payment' });

    fireEvent.click(within(searchRegion).getByRole('button', { name: /Search Payment/i }));
    expect(await within(searchRegion).findByRole('alert')).toHaveTextContent(/required/i);

    fireEvent.change(within(searchRegion).getByLabelText(/Payment Reference/i), {
      target: { value: 'PAY-MISSING' },
    });
    fireEvent.click(within(searchRegion).getByRole('button', { name: /Search Payment/i }));

    expect(await within(searchRegion).findByRole('alert')).toHaveTextContent(
      /No payment found.*PAY-MISSING/i,
    );

    fireEvent.change(within(searchRegion).getByLabelText(/Payment Reference/i), {
      target: { value: 'PAY-200' },
    });
    fireEvent.click(within(searchRegion).getByRole('button', { name: /Search Payment/i }));

    const receipt = await within(searchRegion).findByRole('region', { name: 'Payment Receipt' });
    expect(within(receipt).getByText('PAY-200')).toBeInTheDocument();
    expect(within(receipt).getByText('EGP 155.00')).toBeInTheDocument();
    expect(within(receipt).getByText('Initiated')).toBeInTheDocument();
    expect(await within(receipt).findByText('SMS')).toBeInTheDocument();
    expect(within(receipt).getByText('Sent')).toBeInTheDocument();

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/payments/PAY-200',
      expect.objectContaining({ headers: expect.any(Headers) }),
    );
  });
});

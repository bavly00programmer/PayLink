import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import type { PaymentNotificationStatus, PaymentStatus } from './api/payments';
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

async function renderReceiptWithNotifications(
  reference: string,
  paymentStatus: PaymentStatus,
  notifications: PaymentNotificationStatus[],
) {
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
    if (url === '/api/bill-inquiries' && method === 'POST') {
      return jsonResponse({
        billerServiceId: 10,
        billerCode: 'ELECTROCO',
        serviceCode: 'ELECTRO_BILL',
        billAmount: 100,
        feeAmount: 2.5,
        totalAmount: 102.5,
        externalReference: 'EXT-200',
      });
    }
    if (url === '/api/payments' && method === 'POST') {
      return jsonResponse({
        reference,
        customerId: 'cust-1',
        billerServiceId: 10,
        billAmount: 100,
        feeAmount: 2.5,
        totalAmount: 102.5,
        status: paymentStatus,
        history: [
          { status: 'Initiated', occurredAt: '2026-12-18T12:00:00Z' },
          { status: paymentStatus, occurredAt: '2026-12-18T12:00:03Z' },
        ],
      });
    }
    if (url === `/api/payments/${reference}/notifications`) {
      return jsonResponse(notifications);
    }

    return jsonResponse({ message: `Unexpected ${method} ${url}` }, 404);
  });

  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/customer?tab=pay-bills']}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );

  const meterInput = await screen.findByLabelText(/Meter Number/i);
  fireEvent.change(meterInput, { target: { value: '12345678' } });
  fireEvent.click(screen.getByRole('button', { name: /Run Bill Inquiry/i }));

  await screen.findByText('Bill Inquiry Summary');
  fireEvent.click(screen.getByRole('button', { name: /Pay Bill/i }));

  const receipt = await screen.findByRole('region', { name: /Payment Receipt/i });
  const notificationSection = await screen.findByRole('region', { name: /Notification Status/i });
  return { receipt, notificationSection };
}

describe('Notification Status on Payment Receipt', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('customer-token');
    vi.restoreAllMocks();
  });

  it('displays read-only Notification Status per channel with statuses and timestamps on the receipt', async () => {
    const sentAt = '2026-12-18T12:00:05Z';
    const nextRetryAt = '2026-12-18T12:01:06Z';
    const createdAt = '2026-12-18T12:00:03Z';

    const { receipt, notificationSection } = await renderReceiptWithNotifications(
      'PAY-2001',
      'Completed',
      [
        {
          channel: 'SMS',
          status: 'Sent',
          createdAt,
          updatedAt: sentAt,
          sentAt,
          nextRetryAt: null,
        },
        {
          channel: 'Email',
          status: 'PendingRetry',
          createdAt,
          updatedAt: '2026-12-18T12:00:06Z',
          sentAt: null,
          nextRetryAt,
        },
        {
          channel: 'Push',
          status: 'Pending',
          createdAt,
          updatedAt: null,
          sentAt: null,
          nextRetryAt: null,
        },
      ],
    );

    expect(receipt).toContainElement(notificationSection);
    expect(await screen.findByText('SMS')).toBeInTheDocument();

    expect(notificationSection).toHaveTextContent('SMS');
    expect(notificationSection).toHaveTextContent('Sent');
    expect(notificationSection).toHaveTextContent(`Sent ${new Date(sentAt).toLocaleString()}`);

    expect(notificationSection).toHaveTextContent('Email');
    expect(notificationSection).toHaveTextContent('PendingRetry');
    expect(notificationSection).toHaveTextContent(
      `Next retry ${new Date(nextRetryAt).toLocaleString()}`,
    );

    expect(notificationSection).toHaveTextContent('Push');
    expect(notificationSection).toHaveTextContent('Pending');
    expect(notificationSection).toHaveTextContent(`Queued ${new Date(createdAt).toLocaleString()}`);
  });

  it('displays Undelivered status and its updated timestamp', async () => {
    const updatedAt = '2026-12-18T12:05:00Z';

    const { notificationSection } = await renderReceiptWithNotifications(
      'PAY-2002',
      'Failed',
      [
        {
          channel: 'SMS',
          status: 'Undelivered',
          createdAt: '2026-12-18T12:00:03Z',
          updatedAt,
          sentAt: null,
          nextRetryAt: null,
        },
      ],
    );

    expect(await screen.findByText('Undelivered')).toBeInTheDocument();
    expect(notificationSection).toHaveTextContent('SMS');
    expect(notificationSection).toHaveTextContent(`Updated ${new Date(updatedAt).toLocaleString()}`);
  });

  it('displays an empty state when no notifications have been dispatched yet', async () => {
    const { notificationSection } = await renderReceiptWithNotifications(
      'PAY-2003',
      'Completed',
      [],
    );

    expect(await screen.findByText('No notifications dispatched yet.')).toBeInTheDocument();
    expect(notificationSection).toHaveTextContent('No notifications dispatched yet.');
  });
});

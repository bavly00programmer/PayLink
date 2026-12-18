import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { PaymentResponse } from './api/payments';
import { PaymentReceiptCard } from './components/PaymentReceiptCard';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function makePayment(overrides: Partial<PaymentResponse>): PaymentResponse {
  return {
    reference: 'PAY-REC-1',
    customerId: 'cust-1',
    billerServiceId: 10,
    billerName: 'ElectroCo',
    serviceName: 'Electricity Bill',
    billAmount: 100,
    feeAmount: 5,
    totalAmount: 105,
    status: 'Failed',
    failureReason: null,
    history: [
      { status: 'Initiated', occurredAt: '2026-12-18T10:00:00Z' },
      { status: 'Failed', occurredAt: '2026-12-18T10:00:02Z' },
    ],
    ...overrides,
  };
}

function renderReceipt(payment: PaymentResponse, onRefreshStatus?: () => void | Promise<unknown>) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <PaymentReceiptCard
        payment={payment}
        isPolling={false}
        onStartNewPayment={() => {}}
        onRefreshStatus={onRefreshStatus}
      />
    </QueryClientProvider>,
  );
}

describe('PaymentReceiptCard failureReason and Unknown recovery', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it.each([
    { status: 'Rejected' as const, failureReason: 'Account blocked by fraud screening.' },
    { status: 'Failed' as const, failureReason: 'Invalid meter number at biller.' },
    { status: 'Unknown' as const, failureReason: 'Biller timeout; outcome is unknown.' },
  ])('displays failureReason prominently for $status outcome', async ({ status, failureReason }) => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/payments/PAY-REC-1/notifications') {
        return jsonResponse([]);
      }
      return jsonResponse({ message: `Unexpected ${url}` }, 404);
    });

    renderReceipt(
      makePayment({
        status,
        failureReason,
        history: [
          { status: 'Initiated', occurredAt: '2026-12-18T10:00:00Z' },
          { status, occurredAt: '2026-12-18T10:00:02Z' },
        ],
      }),
    );

    expect(await screen.findByText(failureReason)).toBeInTheDocument();
  });

  it('explains 1/5/15-minute retry schedule for Unknown payments and refreshes payment + Notification Status', async () => {
    let notificationCalls = 0;
    let paymentCalls = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/payments/PAY-REC-1/notifications') {
        notificationCalls += 1;
        return jsonResponse([
          {
            channel: 'SMS',
            status: notificationCalls === 1 ? 'PendingRetry' : 'Sent',
            createdAt: '2026-12-18T10:00:03Z',
            updatedAt: '2026-12-18T10:01:00Z',
            sentAt: notificationCalls === 1 ? null : '2026-12-18T10:02:00Z',
            nextRetryAt: notificationCalls === 1 ? '2026-12-18T10:05:00Z' : null,
          },
        ]);
      }
      if (url === '/api/payments/PAY-REC-1') {
        paymentCalls += 1;
        return jsonResponse(
          makePayment({
            status: 'Completed',
            failureReason: null,
          }),
        );
      }
      return jsonResponse({ message: `Unexpected ${url}` }, 404);
    });

    renderReceipt(
      makePayment({
        status: 'Unknown',
        failureReason: 'Biller timeout; outcome is unknown.',
      }),
    );

    expect(await screen.findByText(/1,\s*5,\s*(and\s*)?15\s*minute/i)).toBeInTheDocument();
    expect(screen.getByText(/nightly reconciliation/i)).toBeInTheDocument();
    expect(await screen.findByText('PendingRetry')).toBeInTheDocument();

    const refreshButton = screen.getByRole('button', { name: /refresh status/i });
    fireEvent.click(refreshButton);

    await waitFor(() => {
      expect(paymentCalls).toBe(1);
      expect(notificationCalls).toBeGreaterThanOrEqual(2);
    });
    expect(await screen.findByText('Sent')).toBeInTheDocument();
  });
});

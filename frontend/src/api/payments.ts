import type { CustomerInputMap } from './billers';
import { apiFetch } from './client';

export type PaymentStatus =
  | 'Initiated'
  | 'FundsHeld'
  | 'SentToBiller'
  | 'Accepted'
  | 'Completed'
  | 'Failed'
  | 'Unknown'
  | 'Rejected'
  | 'Refunded'
  | (string & {});

export interface PaymentHistoryItem {
  status: PaymentStatus;
  occurredAt: string;
}

export interface InitiatePaymentRequest {
  customerId: string;
  billerServiceId: number;
  billAmount: number;
  customerInput?: CustomerInputMap;
}

export interface PaymentResponse {
  reference: string;
  customerId: string;
  billerServiceId: number;
  billAmount: number;
  feeAmount: number;
  totalAmount: number;
  status: PaymentStatus;
  history: PaymentHistoryItem[];
}

export type NotificationChannel = 'SMS' | 'Email' | 'Push' | (string & {});

export type NotificationStatus =
  | 'Pending'
  | 'PendingRetry'
  | 'Sent'
  | 'Undelivered'
  | (string & {});

export interface PaymentNotificationStatus {
  channel: NotificationChannel;
  status: NotificationStatus;
  createdAt: string;
  updatedAt: string | null;
  sentAt: string | null;
  nextRetryAt: string | null;
}

/** TanStack Query keys for payment status and receipt queries. */
export const paymentKeys = {
  byReference: (reference: string) => ['payments', reference] as const,
  notifications: (reference: string) => ['payments', reference, 'notifications'] as const,
};

/** Returns true while a payment is in an async pending state awaiting Biller Callback resolution. */
export function isPendingPaymentStatus(status: PaymentStatus): boolean {
  return (
    status === 'SentToBiller' ||
    status === 'Accepted' ||
    status === 'Initiated' ||
    status === 'FundsHeld'
  );
}

/** Initiates a bill payment with an explicit retry-safe Idempotency-Key header. */
export function initiatePayment(
  request: InitiatePaymentRequest,
  idempotencyKey: string,
): Promise<PaymentResponse> {
  return apiFetch<PaymentResponse>('/payments', {
    method: 'POST',
    headers: {
      'Idempotency-Key': idempotencyKey,
    },
    body: JSON.stringify(request),
  });
}

/** Fetches a payment and its status transition history by reference. */
export function fetchPaymentByReference(
  reference: string,
  signal?: AbortSignal,
): Promise<PaymentResponse> {
  return apiFetch<PaymentResponse>(`/payments/${encodeURIComponent(reference)}`, { signal });
}

/** Fetches read-only notification delivery statuses per channel for a payment reference. */
export function fetchPaymentNotifications(
  reference: string,
  signal?: AbortSignal,
): Promise<PaymentNotificationStatus[]> {
  return apiFetch<PaymentNotificationStatus[]>(
    `/payments/${encodeURIComponent(reference)}/notifications`,
    { signal },
  );
}

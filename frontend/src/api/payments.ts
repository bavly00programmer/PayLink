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
  customerName?: string | null;
  customerEmail?: string | null;
  billerServiceId: number;
  billerName?: string | null;
  serviceName?: string | null;
  billAmount: number;
  feeAmount: number;
  totalAmount: number;
  status: PaymentStatus;
  failureReason?: string | null;
  history: PaymentHistoryItem[];
}

export interface RefundRequestBody {
  amount: number;
  disputeReason: string;
}

export type RefundRequestStatus = 'PendingApproval' | 'Approved' | 'Rejected' | (string & {});

export interface RefundRequestDto {
  id: string;
  paymentReference: string;
  customerId: string;
  amount: number;
  disputeReason: string;
  status: RefundRequestStatus;
  requestedAtUtc: string;
  approvedBy: string | null;
  approvalRationale: string | null;
  approvedAtUtc: string | null;
  rejectedBy: string | null;
  rejectionRationale: string | null;
  rejectedAtUtc: string | null;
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

/** TanStack Query keys for payment history, status, and receipt queries. */
export const paymentKeys = {
  list: ['payments', 'list'] as const,
  byReference: (reference: string) => ['payments', reference] as const,
  notifications: (reference: string) => ['payments', reference, 'notifications'] as const,
  refundRequests: (reference: string) => ['payments', reference, 'refund-requests'] as const,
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

/** Fetches the authenticated caller's payment history, ordered most-recent first. */
export function fetchPayments(signal?: AbortSignal): Promise<PaymentResponse[]> {
  return apiFetch<PaymentResponse[]>('/payments', { signal });
}

/** Fetches a payment and its status transition history by reference. */
export function fetchPaymentByReference(
  reference: string,
  signal?: AbortSignal,
): Promise<PaymentResponse> {
  return apiFetch<PaymentResponse>(`/payments/${encodeURIComponent(reference)}`, { signal });
}

/** Fetches refund requests submitted for a payment by reference. */
export function fetchPaymentRefundRequests(
  reference: string,
  signal?: AbortSignal,
): Promise<RefundRequestDto[]> {
  return apiFetch<RefundRequestDto[]>(
    `/payments/${encodeURIComponent(reference)}/refund-requests`,
    { signal },
  );
}

/** Submits a customer refund request for a completed payment. */
export function submitRefundRequest(
  reference: string,
  body: RefundRequestBody,
): Promise<RefundRequestDto> {
  return apiFetch<RefundRequestDto>(
    `/payments/${encodeURIComponent(reference)}/refund-requests`,
    {
      method: 'POST',
      body: JSON.stringify(body),
    },
  );
}

/** TanStack Query keys for Support refund review queries. */
export const supportRefundKeys = {
  pending: ['support', 'refund-requests', 'pending'] as const,
  all: ['support', 'refund-requests'] as const,
};

/** Fetches the pending refund review queue for SupportEmployees. */
export function fetchPendingRefundRequests(signal?: AbortSignal): Promise<RefundRequestDto[]> {
  return apiFetch<RefundRequestDto[]>('/support/refund-requests', { signal });
}

/** Approves a pending refund request with a documented Support rationale. */
export function approveRefundRequest(
  id: string,
  rationale: string,
): Promise<RefundRequestDto> {
  return apiFetch<RefundRequestDto>(`/support/refund-requests/${encodeURIComponent(id)}/approve`, {
    method: 'POST',
    body: JSON.stringify({ rationale }),
  });
}

/** Rejects a pending refund request with a documented Support rationale. */
export function rejectRefundRequest(
  id: string,
  rationale: string,
): Promise<RefundRequestDto> {
  return apiFetch<RefundRequestDto>(`/support/refund-requests/${encodeURIComponent(id)}/reject`, {
    method: 'POST',
    body: JSON.stringify({ rationale }),
  });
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

import { useQuery } from '@tanstack/react-query';
import {
  fetchPaymentNotifications,
  paymentKeys,
  type NotificationStatus,
  type PaymentNotificationStatus,
  type PaymentResponse,
  type PaymentStatus,
} from '../api/payments';

interface PaymentReceiptCardProps {
  payment: PaymentResponse;
  isPolling: boolean;
  onStartNewPayment: () => void;
  actionLabel?: string;
}

/** Formats a numeric amount in Egyptian Pounds. */
export function formatEgp(amount: number): string {
  return `EGP ${amount.toFixed(2)}`;
}

/** Returns Tailwind classes for a payment status badge. */
export function getStatusBadgeClasses(status: PaymentStatus): string {
  switch (status) {
    case 'Completed':
      return 'border-emerald-200 bg-emerald-50 text-emerald-800';
    case 'Failed':
    case 'Rejected':
      return 'border-rose-200 bg-rose-50 text-rose-800';
    case 'Unknown':
      return 'border-amber-200 bg-amber-50 text-amber-800';
    default:
      return 'border-sky-200 bg-sky-50 text-sky-800';
  }
}

function getOutcomeHint(status: PaymentStatus): string | null {
  switch (status) {
    case 'Failed':
      return 'Biller refused this payment. Any held funds have been released.';
    case 'Rejected':
      return 'Payment was rejected before reaching the biller.';
    case 'Unknown':
      return 'Biller request timed out; final outcome is uncertain.';
    default:
      return null;
  }
}

function getNotificationBadgeClasses(status: NotificationStatus): string {
  switch (status) {
    case 'Sent':
      return 'border-emerald-200 bg-emerald-50 text-emerald-800';
    case 'PendingRetry':
      return 'border-amber-200 bg-amber-50 text-amber-800';
    case 'Undelivered':
      return 'border-rose-200 bg-rose-50 text-rose-800';
    default:
      return 'border-sky-200 bg-sky-50 text-sky-800';
  }
}

function formatNotificationTimestamp(item: PaymentNotificationStatus): string {
  if (item.sentAt) {
    return `Sent ${new Date(item.sentAt).toLocaleString()}`;
  }
  if (item.nextRetryAt) {
    return `Next retry ${new Date(item.nextRetryAt).toLocaleString()}`;
  }
  if (item.updatedAt) {
    return `Updated ${new Date(item.updatedAt).toLocaleString()}`;
  }
  return `Queued ${new Date(item.createdAt).toLocaleString()}`;
}

/** Displays a payment's reference, fee breakdown, status history, and notification delivery status. */
export function PaymentReceiptCard({
  payment,
  isPolling,
  onStartNewPayment,
  actionLabel = 'Start New Payment',
}: PaymentReceiptCardProps) {
  const outcomeHint = getOutcomeHint(payment.status);
  const notificationsQuery = useQuery({
    queryKey: paymentKeys.notifications(payment.reference),
    queryFn: ({ signal }) => fetchPaymentNotifications(payment.reference, signal),
    refetchInterval: (query) => {
      if (query.state.status === 'error') {
        return false;
      }
      const items = query.state.data;
      if (!items) {
        return false;
      }
      const hasActiveDelivery = items.some(
        (item) => item.status === 'Pending' || item.status === 'PendingRetry',
      );
      return isPolling || hasActiveDelivery ? 2000 : false;
    },
  });

  return (
    <section
      aria-label="Payment Receipt"
      className="mt-5 rounded-lg border border-slate-200 bg-slate-50 p-4"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h3 className="text-sm font-semibold text-slate-900">Payment Receipt</h3>
          {isPolling && (
            <p className="mt-0.5 text-xs font-medium text-sky-700">
              Awaiting Biller Callback resolution...
            </p>
          )}
          {!isPolling && outcomeHint && (
            <p className="mt-0.5 text-xs font-medium text-slate-600">{outcomeHint}</p>
          )}
        </div>
        <span
          className={`inline-flex items-center rounded-full border px-2.5 py-0.5 text-xs font-semibold ${getStatusBadgeClasses(
            payment.status,
          )}`}
        >
          {payment.status}
        </span>
      </div>

      <dl className="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <div>
          <dt className="text-xs font-medium text-slate-500">Payment Reference</dt>
          <dd className="mt-0.5 font-mono text-sm font-semibold text-slate-900">
            {payment.reference}
          </dd>
        </div>
        <div>
          <dt className="text-xs font-medium text-slate-500">Bill Amount</dt>
          <dd className="mt-0.5 text-base font-semibold text-slate-900">
            {formatEgp(payment.billAmount)}
          </dd>
        </div>
        <div>
          <dt className="text-xs font-medium text-slate-500">Service Fee</dt>
          <dd className="mt-0.5 text-base font-semibold text-slate-900">
            {formatEgp(payment.feeAmount)}
          </dd>
        </div>
        <div>
          <dt className="text-xs font-medium text-slate-500">Total Amount</dt>
          <dd className="mt-0.5 text-base font-semibold text-slate-900">
            {formatEgp(payment.totalAmount)}
          </dd>
        </div>
      </dl>

      <div className="mt-4 border-t border-slate-200 pt-3">
        <h4 className="text-xs font-semibold uppercase tracking-wide text-slate-600">
          Status Transition History
        </h4>
        <ol className="mt-2 space-y-1.5">
          {payment.history.map((entry, index) => (
            <li
              key={`${entry.status}-${entry.occurredAt}-${index}`}
              className="flex items-center justify-between text-xs text-slate-700"
            >
              <span className="font-medium text-slate-900">{entry.status}</span>
              <span className="font-mono text-slate-500">
                {new Date(entry.occurredAt).toLocaleString()}
              </span>
            </li>
          ))}
        </ol>
      </div>

      <section
        aria-label="Notification Status"
        className="mt-4 border-t border-slate-200 pt-3"
      >
        <h4 className="text-xs font-semibold uppercase tracking-wide text-slate-600">
          Notification Status
        </h4>
        {notificationsQuery.isLoading ? (
          <p className="mt-2 text-xs text-slate-500">Loading notification status...</p>
        ) : notificationsQuery.isError ? (
          <p className="mt-2 text-xs text-slate-500">
            Notification status is currently unavailable.
          </p>
        ) : !notificationsQuery.data || notificationsQuery.data.length === 0 ? (
          <p className="mt-2 text-xs text-slate-500">No notifications dispatched yet.</p>
        ) : (
          <ul className="mt-2 space-y-1.5">
            {notificationsQuery.data.map((item) => (
              <li
                key={item.channel}
                className="flex flex-wrap items-center justify-between gap-2 text-xs text-slate-700"
              >
                <div className="flex items-center gap-2">
                  <span className="font-medium text-slate-900">{item.channel}</span>
                  <span
                    className={`inline-flex items-center rounded-full border px-2 py-0.5 text-[11px] font-semibold ${getNotificationBadgeClasses(
                      item.status,
                    )}`}
                  >
                    {item.status}
                  </span>
                </div>
                <span className="font-mono text-slate-500">
                  {formatNotificationTimestamp(item)}
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>

      <div className="mt-4 flex justify-end">
        <button
          type="button"
          onClick={onStartNewPayment}
          className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-100"
        >
          {actionLabel}
        </button>
      </div>
    </section>
  );
}

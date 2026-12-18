import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchPaymentByReference,
  fetchPaymentNotifications,
  paymentKeys,
  type PaymentNotificationStatus,
  type PaymentResponse,
  type PaymentStatus,
} from '../api/payments';
import { formatBillerServiceLabel, formatEgp } from '../utils/format';
import {
  getNotificationStatusBadgeClasses,
  getPaymentStatusBadgeClasses,
} from '../utils/statusStyles';

interface PaymentReceiptCardProps {
  payment: PaymentResponse;
  isPolling: boolean;
  onStartNewPayment: () => void;
  actionLabel?: string;
  onRefreshStatus?: () => void | Promise<unknown>;
  isRefreshing?: boolean;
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
  onRefreshStatus,
  isRefreshing = false,
}: PaymentReceiptCardProps) {
  const queryClient = useQueryClient();
  const [localRefreshing, setLocalRefreshing] = useState(false);
  const outcomeHint = getOutcomeHint(payment.status);
  const showFailureReason =
    Boolean(payment.failureReason) &&
    (payment.status === 'Rejected' ||
      payment.status === 'Failed' ||
      payment.status === 'Unknown');
  const billerLabel =
    payment.billerName || payment.serviceName ? formatBillerServiceLabel(payment) : null;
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

  async function handleRefreshStatus() {
    setLocalRefreshing(true);
    try {
      const paymentRefresh = onRefreshStatus
        ? Promise.resolve(onRefreshStatus())
        : queryClient
            .fetchQuery({
              queryKey: paymentKeys.byReference(payment.reference),
              queryFn: ({ signal }) => fetchPaymentByReference(payment.reference, signal),
            })
            .then(() => queryClient.invalidateQueries({ queryKey: paymentKeys.list }));
      await Promise.all([paymentRefresh, notificationsQuery.refetch()]);
    } finally {
      setLocalRefreshing(false);
    }
  }

  const refreshing = isRefreshing || localRefreshing || notificationsQuery.isFetching;

  return (
    <section
      aria-label="Payment Receipt"
      className="mt-5 rounded-lg border border-slate-200 bg-slate-50 p-4"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h3 className="text-sm font-semibold text-slate-900">Payment Receipt</h3>
          {billerLabel && (
            <p className="mt-0.5 text-xs font-medium text-slate-700">{billerLabel}</p>
          )}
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
          className={`inline-flex items-center rounded-full border px-2.5 py-0.5 text-xs font-semibold ${getPaymentStatusBadgeClasses(
            payment.status,
          )}`}
        >
          {payment.status}
        </span>
      </div>

      {showFailureReason && (
        <div
          role="alert"
          className={`mt-3 rounded-lg border px-3 py-2 text-xs font-medium ${
            payment.status === 'Unknown'
              ? 'border-amber-200 bg-amber-50 text-amber-900'
              : 'border-rose-200 bg-rose-50 text-rose-900'
          }`}
        >
          <span className="font-semibold">Reason: </span>
          {payment.failureReason}
        </div>
      )}

      {payment.status === 'Unknown' && (
        <div className="mt-3 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-amber-200 bg-amber-50/70 px-3 py-2.5 text-xs text-amber-900">
          <p>
            PayLink automatically retries uncertain payments at 1, 5, and 15 minutes before nightly reconciliation.
          </p>
          <button
            type="button"
            onClick={() => void handleRefreshStatus()}
            disabled={refreshing}
            className="rounded-md border border-amber-300 bg-white px-2.5 py-1 text-xs font-semibold text-amber-900 hover:bg-amber-100 disabled:opacity-50"
          >
            {refreshing ? 'Refreshing...' : 'Refresh status'}
          </button>
        </div>
      )}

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
                    className={`inline-flex items-center rounded-full border px-2 py-0.5 text-[11px] font-semibold ${getNotificationStatusBadgeClasses(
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

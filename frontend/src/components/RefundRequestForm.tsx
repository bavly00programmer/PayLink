import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../api/client';
import {
  fetchPaymentRefundRequests,
  paymentKeys,
  submitRefundRequest,
  type PaymentResponse,
  type RefundRequestDto,
} from '../api/payments';
import { formatEgp } from '../utils/format';
import { getRefundRequestStatusBadgeClasses } from '../utils/statusStyles';

interface RefundRequestFormProps {
  payment: PaymentResponse;
}

/** Displays existing refund requests for a Completed payment and lets the Customer submit a dispute when eligible. */
export function RefundRequestForm({ payment }: RefundRequestFormProps) {
  const queryClient = useQueryClient();
  const [refundAmount, setRefundAmount] = useState(payment.totalAmount.toFixed(2));
  const [disputeReason, setDisputeReason] = useState('');
  const [validationError, setValidationError] = useState<string | null>(null);

  const refundRequestsQuery = useQuery({
    queryKey: paymentKeys.refundRequests(payment.reference),
    queryFn: ({ signal }) => fetchPaymentRefundRequests(payment.reference, signal),
  });

  const refundMutation = useMutation({
    mutationFn: ({
      reference,
      amount,
      reason,
    }: {
      reference: string;
      amount: number;
      reason: string;
    }) => submitRefundRequest(reference, { amount, disputeReason: reason }),
    onSuccess: (created) => {
      queryClient.setQueryData<RefundRequestDto[]>(
        paymentKeys.refundRequests(payment.reference),
        (prev) => {
          const existing = prev ?? [];
          return existing.some((item) => item.id === created.id)
            ? existing
            : [created, ...existing];
        },
      );
      void queryClient.invalidateQueries({
        queryKey: paymentKeys.refundRequests(payment.reference),
      });
    },
  });

  const existingRequests = refundRequestsQuery.data ?? [];
  const hasBlockingRefundRequest =
    refundMutation.isSuccess ||
    existingRequests.some(
      (req) => req.status === 'PendingApproval' || req.status === 'Approved',
    );

  function handleRefundSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();

    const parsedAmount = Number(refundAmount);
    if (!Number.isFinite(parsedAmount) || parsedAmount <= 0) {
      setValidationError('Enter a positive refund amount.');
      return;
    }
    if (parsedAmount > payment.totalAmount) {
      setValidationError(
        `Refund amount cannot exceed ${formatEgp(payment.totalAmount)}.`,
      );
      return;
    }
    const trimmedReason = disputeReason.trim();
    if (!trimmedReason) {
      setValidationError('Dispute reason is required.');
      return;
    }

    setValidationError(null);
    refundMutation.mutate({
      reference: payment.reference,
      amount: parsedAmount,
      reason: trimmedReason,
    });
  }

  const refundErrorMessage =
    validationError ??
    (refundMutation.isError
      ? refundMutation.error instanceof ApiError
        ? refundMutation.error.message
        : 'Unable to submit refund request.'
      : null);

  return (
    <section
      aria-label="Refund Request"
      className="mt-4 rounded-lg border border-slate-200 bg-slate-50 p-4"
    >
      <h3 className="text-sm font-semibold text-slate-900">Request Refund</h3>
      <p className="mt-0.5 text-xs text-slate-600">
        {hasBlockingRefundRequest
          ? `Refund dispute status for ${payment.reference}.`
          : `Submit a dispute for ${payment.reference} (up to ${formatEgp(payment.totalAmount)}).`}
      </p>

      {refundRequestsQuery.isPending ? (
        <p className="mt-3 text-xs text-slate-500">Loading refund status...</p>
      ) : refundRequestsQuery.isError ? (
        <p role="alert" className="mt-3 text-xs font-medium text-rose-700">
          Unable to load refund status.
        </p>
      ) : (
        <>
          {existingRequests.length > 0 && (
            <ul className="mt-3 space-y-2" aria-label="Refund Requests">
              {existingRequests.map((req) => {
                const rationale =
                  req.status === 'Approved'
                    ? req.approvalRationale
                    : req.status === 'Rejected'
                      ? req.rejectionRationale
                      : null;
                return (
                  <li
                    key={req.id}
                    className="rounded-md border border-slate-200 bg-white p-3 text-xs"
                  >
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <span
                        className={`inline-flex items-center rounded-full border px-2 py-0.5 text-[11px] font-semibold ${getRefundRequestStatusBadgeClasses(
                          req.status,
                        )}`}
                      >
                        {req.status}
                      </span>
                      <span className="font-semibold text-slate-900">
                        {formatEgp(req.amount)}
                      </span>
                    </div>
                    <p className="mt-1.5 text-slate-700">
                      <span className="font-medium text-slate-900">Reason:</span>{' '}
                      {req.disputeReason}
                    </p>
                    {rationale && (
                      <p className="mt-1 text-slate-700">
                        <span className="font-medium text-slate-900">
                          Support rationale:
                        </span>{' '}
                        {rationale}
                      </p>
                    )}
                  </li>
                );
              })}
            </ul>
          )}

          {refundMutation.isSuccess && (
            <p className="mt-3 rounded-md border border-emerald-200 bg-emerald-50 px-3 py-2 text-xs font-medium text-emerald-800">
              Refund request submitted ({refundMutation.data.status}) for{' '}
              {formatEgp(refundMutation.data.amount)}.
            </p>
          )}

          {!hasBlockingRefundRequest && (
            <form onSubmit={handleRefundSubmit} noValidate className="mt-3 space-y-3">
              <div className="grid gap-3 sm:grid-cols-2">
                <div>
                  <label
                    htmlFor="refund-amount"
                    className="block text-xs font-medium text-slate-700"
                  >
                    Refund Amount (EGP)
                  </label>
                  <input
                    id="refund-amount"
                    type="number"
                    min="0.01"
                    step="0.01"
                    value={refundAmount}
                    onChange={(e) => setRefundAmount(e.target.value)}
                    className="mt-1 w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
                  />
                </div>
                <div>
                  <label
                    htmlFor="refund-dispute-reason"
                    className="block text-xs font-medium text-slate-700"
                  >
                    Dispute Reason
                  </label>
                  <input
                    id="refund-dispute-reason"
                    type="text"
                    value={disputeReason}
                    onChange={(e) => setDisputeReason(e.target.value)}
                    placeholder="Describe the issue (e.g., duplicate charge)"
                    className="mt-1 w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
                  />
                </div>
              </div>

              {refundErrorMessage && (
                <p role="alert" className="text-xs font-medium text-rose-700">
                  {refundErrorMessage}
                </p>
              )}

              <div className="flex justify-end">
                <button
                  type="submit"
                  disabled={refundMutation.isPending}
                  className="rounded-lg bg-indigo-600 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-indigo-700 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-2 disabled:opacity-60"
                >
                  {refundMutation.isPending ? 'Submitting...' : 'Submit Refund Request'}
                </button>
              </div>
            </form>
          )}
        </>
      )}
    </section>
  );
}

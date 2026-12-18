import { useState, type FormEvent } from 'react';
import { useMutation } from '@tanstack/react-query';
import { ApiError } from '../api/client';
import { submitRefundRequest, type PaymentResponse } from '../api/payments';
import { formatEgp } from '../utils/format';

interface RefundRequestFormProps {
  payment: PaymentResponse;
}

/** Form allowing a Customer to submit a refund request on a Completed payment. */
export function RefundRequestForm({ payment }: RefundRequestFormProps) {
  const [refundAmount, setRefundAmount] = useState(payment.totalAmount.toFixed(2));
  const [disputeReason, setDisputeReason] = useState('');
  const [validationError, setValidationError] = useState<string | null>(null);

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
  });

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
        Submit a dispute for {payment.reference} (up to {formatEgp(payment.totalAmount)}).
      </p>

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

        {refundMutation.isSuccess && (
          <p className="rounded-md border border-emerald-200 bg-emerald-50 px-3 py-2 text-xs font-medium text-emerald-800">
            Refund request submitted ({refundMutation.data.status}) for{' '}
            {formatEgp(refundMutation.data.amount)}.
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
    </section>
  );
}

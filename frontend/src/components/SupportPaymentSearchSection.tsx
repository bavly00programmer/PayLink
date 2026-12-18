import { useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { ApiError } from '../api/client';
import { fetchPaymentByReference, paymentKeys } from '../api/payments';
import { formatError } from '../utils/format';
import { PaymentReceiptCard } from './PaymentReceiptCard';

/**
 * SupportEmployee Role Workspace section for looking up any payment by its
 * reference to inspect its receipt, status transition history, and Notification Status.
 */
export function SupportPaymentSearchSection() {
  const [referenceInput, setReferenceInput] = useState('');
  const [searchedReference, setSearchedReference] = useState('');
  const [validationError, setValidationError] = useState<string | null>(null);

  const paymentQuery = useQuery({
    queryKey: paymentKeys.byReference(searchedReference),
    queryFn: ({ signal }) => fetchPaymentByReference(searchedReference, signal),
    enabled: searchedReference.length > 0,
    retry: false,
  });

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const trimmed = referenceInput.trim();
    if (!trimmed) {
      setValidationError('Payment reference is required.');
      return;
    }

    setValidationError(null);
    setSearchedReference(trimmed);
  }

  function handleClear() {
    setReferenceInput('');
    setSearchedReference('');
    setValidationError(null);
  }

  const queryErrorMessage = paymentQuery.isError
    ? paymentQuery.error instanceof ApiError && paymentQuery.error.status === 404
      ? `No payment found with reference "${searchedReference}".`
      : formatError(paymentQuery.error)
    : null;

  const alertMessage = validationError ?? queryErrorMessage;

  return (
    <section
      aria-labelledby="support-search-payment-heading"
      className="space-y-4 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2
          id="support-search-payment-heading"
          className="text-lg font-semibold text-slate-900"
        >
          Search Payment
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Look up a payment by reference to inspect its receipt, status history, and notification delivery status.
        </p>
      </div>

      <form onSubmit={handleSubmit} className="flex flex-wrap items-end gap-3">
        <div className="min-w-[16rem] flex-1">
          <label
            htmlFor="support-payment-reference"
            className="block text-sm font-medium text-slate-700"
          >
            Payment Reference
          </label>
          <input
            id="support-payment-reference"
            type="text"
            value={referenceInput}
            onChange={(e) => setReferenceInput(e.target.value)}
            placeholder="e.g. PAY-20261218-0001"
            className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
          />
        </div>

        <button
          type="submit"
          disabled={paymentQuery.isFetching}
          className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-2 disabled:opacity-50"
        >
          {paymentQuery.isFetching ? 'Searching...' : 'Search Payment'}
        </button>
      </form>

      {alertMessage && (
        <div
          role="alert"
          className="rounded-lg border border-rose-200 bg-rose-50 px-4 py-3 text-sm font-medium text-rose-800"
        >
          {alertMessage}
        </div>
      )}

      {paymentQuery.isLoading && (
        <p className="text-sm text-slate-500">Searching payment...</p>
      )}

      {paymentQuery.data && !validationError && (
        <PaymentReceiptCard
          payment={paymentQuery.data}
          isPolling={false}
          onStartNewPayment={handleClear}
          actionLabel="Clear Search"
        />
      )}
    </section>
  );
}

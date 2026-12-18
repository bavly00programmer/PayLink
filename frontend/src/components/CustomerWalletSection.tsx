import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchWalletBalance,
  fetchWalletLedger,
  topUpWalletSimulatedCard,
  walletKeys,
  type WalletTopUpResult,
} from '../api/wallet';

import { useAuth } from '../auth/useAuth';
import { formatMoney, formatUtcTimestamp } from '../utils/format';

function ErrorAlert({ message, className = '' }: { message: string; className?: string }) {
  return (
    <div
      role="alert"
      className={`rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-sm font-medium text-rose-800 ${className}`.trim()}
    >
      {message}
    </div>
  );
}

/** Customer Wallet overview displaying current balance, currency, simulated-card top-up, and ledger. */
export function CustomerWalletSection() {
  const { account } = useAuth();
  const queryClient = useQueryClient();
  const [amountInput, setAmountInput] = useState('');
  const [formError, setFormError] = useState<string | null>(null);
  const [lastTopUp, setLastTopUp] = useState<WalletTopUpResult | null>(null);

  const balanceQuery = useQuery({
    queryKey: walletKeys.balance,
    queryFn: ({ signal }) => fetchWalletBalance(signal),
  });

  const ledgerQuery = useQuery({
    queryKey: walletKeys.ledger,
    queryFn: ({ signal }) => fetchWalletLedger(signal),
  });

  const topUpMutation = useMutation({
    mutationFn: (amount: number) => topUpWalletSimulatedCard(amount),
    onSuccess: async (result) => {
      setAmountInput('');
      setLastTopUp(result);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: walletKeys.balance }),
        queryClient.invalidateQueries({ queryKey: walletKeys.ledger }),
      ]);
    },
    onError: (error) => {
      setFormError(error instanceof Error ? error.message : 'Unable to complete wallet top-up.');
    },
  });

  const currency = balanceQuery.data?.currency ?? 'EGP';
  const verificationTier = account?.verificationLevel ?? 'Basic';
  const dailyLimitLabel = verificationTier === 'Verified' ? '30,000 EGP/day' : '5,000 EGP/day';

  function handleTopUpSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);
    setLastTopUp(null);

    const parsedAmount = Number(amountInput);
    if (!amountInput.trim() || !Number.isFinite(parsedAmount) || Math.round(parsedAmount * 100) <= 0) {
      setFormError('Top-up amount must be a positive number (at least 0.01).');
      return;
    }

    topUpMutation.mutate(parsedAmount);
  }

  return (
    <div className="mt-6 space-y-6">
      <section
        aria-labelledby="wallet-overview-heading"
        className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
      >
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <h2 id="wallet-overview-heading" className="text-lg font-semibold text-slate-900">
              Wallet
            </h2>
            <p className="mt-1 text-sm text-slate-600">
              View your available balance and manage simulated-card top-ups.
            </p>
          </div>

          {balanceQuery.isLoading && (
            <p className="text-sm text-slate-500">Loading wallet balance...</p>
          )}

          {balanceQuery.isError && (
            <ErrorAlert
              message={
                balanceQuery.error instanceof Error
                  ? balanceQuery.error.message
                  : 'Unable to load wallet balance.'
              }
            />
          )}

          {balanceQuery.data && (
            <div className="flex flex-wrap gap-6 text-right">
              <div>
                <p className="text-xs font-medium uppercase tracking-wide text-slate-500">
                  Available Balance
                </p>
                <p className="mt-1 text-2xl font-bold text-slate-900">
                  {formatMoney(balanceQuery.data.availableBalance, balanceQuery.data.currency)}
                </p>
              </div>
              <div>
                <p className="text-xs font-medium uppercase tracking-wide text-slate-500">
                  Held Balance
                </p>
                <p className="mt-1 text-lg font-semibold text-slate-700">
                  {formatMoney(balanceQuery.data.heldBalance, balanceQuery.data.currency)}
                </p>
              </div>
            </div>
          )}
        </div>

        <dl className="mt-5 grid gap-3 rounded-lg border border-slate-200 bg-slate-50 p-4 sm:grid-cols-3">
          <div>
            <dt className="text-xs font-medium uppercase tracking-wide text-slate-500">
              Verification Tier
            </dt>
            <dd className="mt-1 text-sm font-semibold text-slate-900">{verificationTier}</dd>
          </div>
          <div>
            <dt className="text-xs font-medium uppercase tracking-wide text-slate-500">
              Daily Payment Limit
            </dt>
            <dd className="mt-1 text-sm font-semibold text-slate-900">{dailyLimitLabel}</dd>
          </div>
          <div>
            <dt className="text-xs font-medium uppercase tracking-wide text-slate-500">
              Single-Payment Bounds
            </dt>
            <dd className="mt-1 text-sm font-semibold text-slate-900">5–10,000 EGP</dd>
          </div>
        </dl>

        <form onSubmit={handleTopUpSubmit} noValidate className="mt-6 border-t border-slate-100 pt-5">
          <h3 className="text-sm font-semibold text-slate-900">Simulated-Card Top-Up</h3>
          <div className="mt-3 flex flex-wrap items-end gap-3">
            <div className="min-w-[200px] flex-1">
              <label htmlFor="wallet-topup-amount" className="block text-sm font-medium text-slate-700">
                Top-up amount ({currency})
              </label>
              <input
                id="wallet-topup-amount"
                type="number"
                step="0.01"
                min="0.01"
                placeholder="100.00"
                value={amountInput}
                onChange={(e) => setAmountInput(e.target.value)}
                className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
              />
            </div>
            <button
              type="submit"
              disabled={topUpMutation.isPending}
              className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-2 disabled:opacity-60"
            >
              {topUpMutation.isPending ? 'Topping up...' : 'Top up wallet'}
            </button>
          </div>

          {formError && <ErrorAlert message={formError} className="mt-3" />}

          {lastTopUp && (
            <div
              role="status"
              className="mt-3 rounded-lg border border-emerald-200 bg-emerald-50 px-3 py-2 text-sm font-medium text-emerald-800"
            >
              Top-up completed ({formatMoney(lastTopUp.amount, currency)} · Ref:{' '}
              <span className="font-mono">{lastTopUp.reference}</span>).
            </div>
          )}
        </form>
      </section>

      <section
        aria-labelledby="wallet-ledger-heading"
        className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
      >
        <h2 id="wallet-ledger-heading" className="text-lg font-semibold text-slate-900">
          Wallet Ledger
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Recent wallet top-ups, holds, captures, and refunds.
        </p>

        {ledgerQuery.isLoading && (
          <p className="mt-4 text-sm text-slate-500">Loading wallet ledger...</p>
        )}

        {ledgerQuery.isError && (
          <ErrorAlert
            className="mt-4"
            message={
              ledgerQuery.error instanceof Error
                ? ledgerQuery.error.message
                : 'Unable to load wallet ledger.'
            }
          />
        )}

        {ledgerQuery.data && ledgerQuery.data.length === 0 && (
          <p className="mt-4 text-sm text-slate-500">No ledger entries yet.</p>
        )}

        {ledgerQuery.data && ledgerQuery.data.length > 0 && (
          <div className="mt-4 overflow-x-auto">
            <table className="min-w-full divide-y divide-slate-200 text-left text-sm">
              <thead>
                <tr className="text-xs font-semibold uppercase tracking-wide text-slate-500">
                  <th scope="col" className="py-2 pr-4">
                    Type
                  </th>
                  <th scope="col" className="py-2 pr-4">
                    Amount
                  </th>
                  <th scope="col" className="py-2 pr-4">
                    Bucket
                  </th>
                  <th scope="col" className="py-2 pr-4">
                    Reference
                  </th>
                  <th scope="col" className="py-2">
                    Timestamp
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {ledgerQuery.data.map((entry) => (
                  <tr key={entry.id} className="text-slate-700">
                    <td className="py-2.5 pr-4 font-medium text-slate-900">{entry.entryType}</td>
                    <td
                      className={`py-2.5 pr-4 font-medium ${
                        entry.amount >= 0 ? 'text-emerald-700' : 'text-rose-700'
                      }`}
                    >
                      {formatMoney(entry.amount, currency, true)}
                    </td>
                    <td className="py-2.5 pr-4">{entry.balanceBucket}</td>
                    <td className="py-2.5 pr-4 font-mono text-xs text-slate-600">
                      {entry.referenceId}
                    </td>
                    <td className="py-2.5 text-slate-600">{formatUtcTimestamp(entry.createdAtUtc)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}

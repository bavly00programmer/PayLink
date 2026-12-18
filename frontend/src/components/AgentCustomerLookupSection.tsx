import { useState, type FormEvent } from 'react';
import { useMutation } from '@tanstack/react-query';
import {
  lookupCustomerForAgent,
  submitAgentCashTopUp,
  type AgentCustomerLookupResult,
} from '../api/agents';
import { ApiError } from '../api/client';
import type { WalletTopUpResult } from '../api/wallet';
import { formatMoney, formatUtcTimestamp } from '../utils/format';

interface AgentCustomerLookupSectionProps {
  selectedCustomer: AgentCustomerLookupResult | null;
  onSelectCustomer: (customer: AgentCustomerLookupResult | null) => void;
}

/** Customer lookup by email/ID and Agent cash wallet top-up section. */
export function AgentCustomerLookupSection({
  selectedCustomer,
  onSelectCustomer,
}: AgentCustomerLookupSectionProps) {
  const [query, setQuery] = useState('');
  const [lookupError, setLookupError] = useState<string | null>(null);
  const [amountInput, setAmountInput] = useState('');
  const [topUpError, setTopUpError] = useState<string | null>(null);
  const [topUpConfirmation, setTopUpConfirmation] = useState<WalletTopUpResult | null>(null);

  const lookupMutation = useMutation({
    mutationFn: (searchQuery: string) => lookupCustomerForAgent(searchQuery),
    onSuccess: (customer) => {
      setLookupError(null);
      setTopUpConfirmation(null);
      setTopUpError(null);
      onSelectCustomer(customer);
    },
    onError: (err) => {
      onSelectCustomer(null);
      if (err instanceof ApiError && err.status === 404) {
        setLookupError('No customer account matched that email or ID.');
        return;
      }
      setLookupError(err instanceof Error ? err.message : 'Unable to look up customer.');
    },
  });

  const topUpMutation = useMutation({
    mutationFn: ({ customerId, amount }: { customerId: string; amount: number }) =>
      submitAgentCashTopUp(customerId, amount),
    onSuccess: async (result, variables) => {
      setTopUpError(null);
      setTopUpConfirmation(result);
      setAmountInput('');
      try {
        const refreshed = await lookupCustomerForAgent(variables.customerId);
        onSelectCustomer(refreshed);
      } catch {
        // Keep existing selection if background refresh fails
      }
    },
    onError: (err) => {
      setTopUpConfirmation(null);
      setTopUpError(err instanceof Error ? err.message : 'Cash top-up failed.');
    },
  });

  function handleLookupSubmit(e: FormEvent) {
    e.preventDefault();
    const trimmed = query.trim();
    if (!trimmed) {
      setLookupError('Enter a customer email or ID.');
      return;
    }
    lookupMutation.mutate(trimmed);
  }

  function handleTopUpSubmit(e: FormEvent) {
    e.preventDefault();
    if (!selectedCustomer) {
      setTopUpError('Select a customer first.');
      return;
    }
    if (selectedCustomer.isBlocked) {
      setTopUpError('Customer account is blocked. Cash top-up is disabled.');
      return;
    }
    const amount = Number(amountInput);
    if (!Number.isFinite(amount) || amount <= 0) {
      setTopUpError('Enter a positive top-up amount.');
      return;
    }
    topUpMutation.mutate({ customerId: selectedCustomer.userId, amount });
  }

  return (
    <section
      aria-labelledby="agent-customer-lookup-heading"
      className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="agent-customer-lookup-heading" className="text-lg font-semibold text-slate-900">
          Customer Lookup & Cash Top-Up
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Find a walk-in customer by email or ID to top up their wallet with cash or pay a bill on their behalf.
        </p>
      </div>

      <form onSubmit={handleLookupSubmit} className="mt-4 flex flex-wrap items-end gap-3">
        <div className="min-w-[240px] flex-1">
          <label
            htmlFor="agent-customer-query"
            className="block text-xs font-semibold uppercase tracking-wide text-slate-600"
          >
            Customer Email or ID
          </label>
          <input
            id="agent-customer-query"
            type="text"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="nadia@paylink.eg or customer user ID"
            className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1 focus:ring-1 focus:ring-indigo-500"
          />
        </div>
        <button
          type="submit"
          disabled={lookupMutation.isPending}
          className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 disabled:opacity-50"
        >
          {lookupMutation.isPending ? 'Searching...' : 'Find Customer'}
        </button>
      </form>

      {lookupError && (
        <p role="alert" className="mt-3 text-sm text-rose-700">
          {lookupError}
        </p>
      )}

      {selectedCustomer && (
        <div className="mt-5 space-y-4 rounded-lg border border-slate-200 bg-slate-50 p-4">
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-slate-500">
                Selected Customer
              </p>
              <div className="mt-0.5 flex flex-wrap items-center gap-2">
                <p className="text-base font-semibold text-slate-900">
                  {selectedCustomer.fullName}
                </p>
                <span
                  className={`inline-flex items-center rounded-full border px-2 py-0.5 text-xs font-semibold ${
                    selectedCustomer.isBlocked
                      ? 'border-rose-200 bg-rose-50 text-rose-700'
                      : 'border-emerald-200 bg-emerald-50 text-emerald-700'
                  }`}
                >
                  {selectedCustomer.isBlocked ? 'Blocked' : 'Active'}
                </span>
              </div>
              <p className="text-xs text-slate-600">
                {selectedCustomer.email}
                {selectedCustomer.verificationLevel ? ` · ${selectedCustomer.verificationLevel}` : ''}
              </p>
              <p className="mt-1.5 text-sm font-medium text-slate-800">
                Available Balance:{' '}
                <span className="font-semibold text-slate-900">
                  {formatMoney(selectedCustomer.availableBalance, selectedCustomer.currency)}
                </span>
                {selectedCustomer.heldBalance > 0
                  ? ` · Held: ${formatMoney(selectedCustomer.heldBalance, selectedCustomer.currency)}`
                  : ''}
              </p>
              {selectedCustomer.isBlocked && (
                <p role="alert" className="mt-1.5 text-xs font-medium text-rose-700">
                  Customer account is blocked
                  {selectedCustomer.blockedUntilUtc
                    ? ` until ${formatUtcTimestamp(selectedCustomer.blockedUntilUtc)}`
                    : ''}
                  . Top-up and pay-on-behalf actions are disabled.
                </p>
              )}
            </div>
            <button
              type="button"
              onClick={() => {
                onSelectCustomer(null);
                setTopUpConfirmation(null);
                setTopUpError(null);
              }}
              className="rounded-lg border border-slate-300 bg-white px-3 py-1 text-xs font-medium text-slate-700 hover:bg-slate-100"
            >
              Clear
            </button>
          </div>

          <form onSubmit={handleTopUpSubmit} className="flex flex-wrap items-end gap-3 border-t border-slate-200 pt-4">
            <div className="min-w-[200px] flex-1">
              <label
                htmlFor="agent-cash-topup-amount"
                className="block text-xs font-semibold uppercase tracking-wide text-slate-600"
              >
                Cash Top-Up Amount (EGP)
              </label>
              <input
                id="agent-cash-topup-amount"
                type="number"
                step="0.01"
                min="0.01"
                disabled={selectedCustomer.isBlocked}
                value={amountInput}
                onChange={(e) => setAmountInput(e.target.value)}
                placeholder="100.00"
                className="mt-1 w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1 focus:ring-1 focus:ring-indigo-500 disabled:bg-slate-100 disabled:text-slate-400"
              />
            </div>
            <button
              type="submit"
              disabled={selectedCustomer.isBlocked || topUpMutation.isPending}
              className="rounded-lg bg-emerald-600 px-4 py-2 text-sm font-semibold text-white hover:bg-emerald-700 disabled:opacity-50"
            >
              {topUpMutation.isPending ? 'Submitting...' : 'Submit Cash Top-Up'}
            </button>
          </form>

          {topUpError && (
            <p role="alert" className="text-sm text-rose-700">
              {topUpError}
            </p>
          )}

          {topUpConfirmation && (
            <div
              role="status"
              className="rounded-lg border border-emerald-200 bg-emerald-50 p-3 text-sm text-emerald-900"
            >
              <p className="font-semibold">Cash top-up completed</p>
              <p className="mt-1 text-xs">
                Reference: <span className="font-mono font-semibold">{topUpConfirmation.reference}</span> ·
                Amount: <span className="font-semibold">EGP {topUpConfirmation.amount.toFixed(2)}</span> ·
                Status: {topUpConfirmation.status}
              </p>
            </div>
          )}
        </div>
      )}
    </section>
  );
}

import { useQuery } from '@tanstack/react-query';
import { fetchWalletBalance, fetchWalletLedger, walletKeys } from '../api/wallet';
import { formatMoney, formatUtcTimestamp } from '../utils/format';

/** Agent Wallet overview displaying commission balance and chronological ledger entries. */
export function AgentWalletSection() {
  const balanceQuery = useQuery({
    queryKey: walletKeys.balance,
    queryFn: ({ signal }) => fetchWalletBalance(signal),
  });

  const ledgerQuery = useQuery({
    queryKey: walletKeys.ledger,
    queryFn: ({ signal }) => fetchWalletLedger(signal),
  });

  const currency = balanceQuery.data?.currency ?? 'EGP';

  return (
    <div className="space-y-6">
      <section
        aria-labelledby="agent-wallet-overview-heading"
        className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
      >
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <h2 id="agent-wallet-overview-heading" className="text-lg font-semibold text-slate-900">
              Agent Wallet &amp; Ledger
            </h2>
            <p className="mt-1 text-sm text-slate-600">
              Track your available commission balance (40% of Service Fees on completed payments) and ledger activity.
            </p>
          </div>

          {balanceQuery.isLoading && (
            <p className="text-sm text-slate-500">Loading wallet balance...</p>
          )}

          {balanceQuery.isError && (
            <div
              role="alert"
              className="rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-sm font-medium text-rose-800"
            >
              {balanceQuery.error instanceof Error
                ? balanceQuery.error.message
                : 'Unable to load wallet balance.'}
            </div>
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
      </section>

      <section
        aria-labelledby="agent-wallet-ledger-heading"
        className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
      >
        <h3 id="agent-wallet-ledger-heading" className="text-lg font-semibold text-slate-900">
          Commission &amp; Wallet Ledger
        </h3>
        <p className="mt-1 text-sm text-slate-600">
          Chronological wallet entries including credited 40% agent commissions.
        </p>

        {ledgerQuery.isLoading && (
          <p className="mt-4 text-sm text-slate-500">Loading wallet ledger...</p>
        )}

        {ledgerQuery.isError && (
          <div
            role="alert"
            className="mt-4 rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-sm font-medium text-rose-800"
          >
            {ledgerQuery.error instanceof Error
              ? ledgerQuery.error.message
              : 'Unable to load wallet ledger.'}
          </div>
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

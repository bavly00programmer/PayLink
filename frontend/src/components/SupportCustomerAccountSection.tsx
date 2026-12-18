import { CustomerSearchAndBlockTable } from './CustomerSearchAndBlockTable';

/**
 * SupportEmployee Role Workspace section for searching customer accounts and
 * blocking or unblocking them (shared Admin/Support account endpoints).
 */
export function SupportCustomerAccountSection() {
  return (
    <section
      aria-labelledby="support-customer-accounts-heading"
      className="space-y-4 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2
          id="support-customer-accounts-heading"
          className="text-lg font-semibold text-slate-900"
        >
          Customer Accounts
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Search customer accounts and block or unblock them from the Support workspace.
        </p>
      </div>

      <CustomerSearchAndBlockTable searchInputId="support-customer-search" />
    </section>
  );
}

/** Customer Role Workspace landing view (expanded in subsequent issues). */
export function CustomerWorkspacePage() {
  return (
    <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
      <h1 className="text-xl font-semibold text-slate-900">Customer Workspace</h1>
      <p className="mt-1 text-sm text-slate-600">
        Manage your digital wallet, inquire about bills, pay utilities, and track receipts.
      </p>
    </section>
  );
}

/** Agent Role Workspace landing view (expanded in subsequent issues). */
export function AgentWorkspacePage() {
  return (
    <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
      <h1 className="text-xl font-semibold text-slate-900">Agent Workspace</h1>
      <p className="mt-1 text-sm text-slate-600">
        Perform customer cash top-ups and pay bills on behalf of walk-in customers.
      </p>
    </section>
  );
}

/** Admin Role Workspace landing view (expanded in subsequent issues). */
export function AdminWorkspacePage() {
  return (
    <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
      <h1 className="text-xl font-semibold text-slate-900">Admin Workspace</h1>
      <p className="mt-1 text-sm text-slate-600">
        Configure Billers, Biller Services, Service Fee rules, accounts, reconciliation, and analytics.
      </p>
    </section>
  );
}

/** SupportEmployee Role Workspace landing view (expanded in subsequent issues). */
export function SupportWorkspacePage() {
  return (
    <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
      <h1 className="text-xl font-semibold text-slate-900">Support Workspace</h1>
      <p className="mt-1 text-sm text-slate-600">
        Review refund requests and manage customer account blocks.
      </p>
    </section>
  );
}

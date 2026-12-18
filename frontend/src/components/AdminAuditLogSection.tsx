import { useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { auditKeys, fetchAdminAuditLog, type AuditLogQuery } from '../api/audit';
import { formatError, formatUtcTimestamp } from '../utils/format';

const DEFAULT_PAGE_SIZE = 20;

interface FilterDraft {
  actor: string;
  action: string;
  entity: string;
  from: string;
  to: string;
}

const EMPTY_FILTERS: FilterDraft = {
  actor: '',
  action: '',
  entity: '',
  from: '',
  to: '',
};

/**
 * Admin Role Workspace section for inspecting read-only FR-25 audit records
 * with actor, action, entity, date range filters, and pagination.
 */
export function AdminAuditLogSection() {
  const [draft, setDraft] = useState<FilterDraft>(EMPTY_FILTERS);
  const [appliedQuery, setAppliedQuery] = useState<AuditLogQuery>({
    page: 1,
    pageSize: DEFAULT_PAGE_SIZE,
  });
  const [formError, setFormError] = useState<string | null>(null);

  const auditQuery = useQuery({
    queryKey: auditKeys.list(appliedQuery),
    queryFn: ({ signal }) => fetchAdminAuditLog(appliedQuery, signal),
  });

  function handleSubmit(e: FormEvent) {
    e.preventDefault();
    if (draft.from && draft.to && draft.to < draft.from) {
      setFormError("The 'to' date must be on or after 'from'.");
      return;
    }
    setFormError(null);
    setAppliedQuery({
      actor: draft.actor.trim() || undefined,
      action: draft.action.trim() || undefined,
      entity: draft.entity.trim() || undefined,
      from: draft.from || undefined,
      to: draft.to || undefined,
      page: 1,
      pageSize: DEFAULT_PAGE_SIZE,
    });
  }

  function handleClear() {
    setDraft(EMPTY_FILTERS);
    setFormError(null);
    setAppliedQuery({ page: 1, pageSize: DEFAULT_PAGE_SIZE });
  }

  const data = auditQuery.data;
  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;
  const currentPage = data?.page ?? appliedQuery.page;

  return (
    <section
      aria-labelledby="admin-audit-heading"
      className="space-y-6 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="admin-audit-heading" className="text-lg font-semibold text-slate-900">
          Audit Log
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Inspect read-only administrative actions across accounts, billers, promotions, and
          reconciliation.
        </p>
      </div>

      <form
        onSubmit={handleSubmit}
        className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4"
      >
        <h3 className="text-sm font-semibold text-slate-900">Filter Audit Entries</h3>
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
          <div>
            <label htmlFor="audit-actor" className="block text-xs font-medium text-slate-700">
              Actor
            </label>
            <input
              id="audit-actor"
              type="text"
              value={draft.actor}
              onChange={(e) => setDraft((prev) => ({ ...prev, actor: e.target.value }))}
              placeholder="e.g. admin-1"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
          <div>
            <label htmlFor="audit-action" className="block text-xs font-medium text-slate-700">
              Action
            </label>
            <input
              id="audit-action"
              type="text"
              value={draft.action}
              onChange={(e) => setDraft((prev) => ({ ...prev, action: e.target.value }))}
              placeholder="e.g. PromotionCreated"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
          <div>
            <label htmlFor="audit-entity" className="block text-xs font-medium text-slate-700">
              Entity
            </label>
            <input
              id="audit-entity"
              type="text"
              value={draft.entity}
              onChange={(e) => setDraft((prev) => ({ ...prev, entity: e.target.value }))}
              placeholder="e.g. Promotion"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
          <div>
            <label htmlFor="audit-from-date" className="block text-xs font-medium text-slate-700">
              From Date
            </label>
            <input
              id="audit-from-date"
              type="date"
              value={draft.from}
              onChange={(e) => setDraft((prev) => ({ ...prev, from: e.target.value }))}
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
          <div>
            <label htmlFor="audit-to-date" className="block text-xs font-medium text-slate-700">
              To Date
            </label>
            <input
              id="audit-to-date"
              type="date"
              value={draft.to}
              onChange={(e) => setDraft((prev) => ({ ...prev, to: e.target.value }))}
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
        </div>

        {formError ? (
          <p role="alert" className="text-sm text-rose-600">
            {formError}
          </p>
        ) : null}

        <div className="flex flex-wrap gap-2">
          <button
            type="submit"
            disabled={auditQuery.isFetching}
            className="rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
          >
            Apply Filters
          </button>
          <button
            type="button"
            onClick={handleClear}
            className="rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-100"
          >
            Clear
          </button>
        </div>
      </form>

      {auditQuery.isLoading ? (
        <p className="text-sm text-slate-500">Loading audit log...</p>
      ) : auditQuery.isError ? (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {formatError(auditQuery.error)}
        </p>
      ) : !data || data.items.length === 0 ? (
        <p className="text-sm text-slate-500">No audit entries match the selected filters.</p>
      ) : (
        <div className="space-y-4">
          <div className="overflow-x-auto">
            <table
              aria-label="Audit log entries"
              className="min-w-full divide-y divide-slate-200 text-sm"
            >
              <thead>
                <tr className="text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                  <th className="py-2 pr-4">Timestamp</th>
                  <th className="py-2 pr-4">Actor</th>
                  <th className="py-2 pr-4">Action</th>
                  <th className="py-2 pr-4">Entity</th>
                  <th className="py-2">Details</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {data.items.map((entry) => (
                  <tr key={entry.id}>
                    <td className="py-2.5 pr-4 whitespace-nowrap text-slate-600">
                      {formatUtcTimestamp(entry.occurredAt)}
                    </td>
                    <td className="py-2.5 pr-4 font-mono text-xs text-slate-900">
                      {entry.actorId}
                    </td>
                    <td className="py-2.5 pr-4 font-medium text-slate-900">{entry.action}</td>
                    <td className="py-2.5 pr-4 text-slate-600">
                      {entry.entityType} #{entry.entityId}
                    </td>
                    <td className="py-2.5 text-slate-600">{entry.details ?? '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-slate-200 pt-3 text-sm">
            <span className="text-slate-600">
              Page {currentPage} of {totalPages} ({data.totalCount} total)
            </span>
            <div className="flex gap-2">
              <button
                type="button"
                disabled={currentPage <= 1 || auditQuery.isFetching}
                onClick={() =>
                  setAppliedQuery((prev) => ({ ...prev, page: Math.max(1, currentPage - 1) }))
                }
                className="rounded-md border border-slate-300 bg-white px-3 py-1 text-xs font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-50"
              >
                Previous
              </button>
              <button
                type="button"
                disabled={currentPage >= totalPages || auditQuery.isFetching}
                onClick={() =>
                  setAppliedQuery((prev) => ({
                    ...prev,
                    page: Math.min(totalPages, currentPage + 1),
                  }))
                }
                className="rounded-md border border-slate-300 bg-white px-3 py-1 text-xs font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-50"
              >
                Next
              </button>
            </div>
          </div>
        </div>
      )}
    </section>
  );
}

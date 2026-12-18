import { useEffect, useMemo, useState, type ChangeEvent, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { billerCatalogKeys, fetchAdminBillers, type BillerServiceDetails } from '../api/billers';
import {
  fetchSettlementJob,
  fetchSettlementJobs,
  fetchSettlementReport,
  isPendingSettlementJobStatus,
  reconciliationKeys,
  submitSettlementJob,
  type SettlementJob,
} from '../api/reconciliation';
import { formatEgp, formatError, formatUtcTimestamp } from '../utils/format';

const JOB_STATUS_BADGE_CLASSES: Record<string, string> = {
  Pending: 'bg-amber-50 text-amber-700',
  Completed: 'bg-emerald-50 text-emerald-700',
  Failed: 'bg-rose-50 text-rose-700',
};

/** Reads a settlement CSV `File` as text client-side. */
function readCsvFile(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    if (typeof file.text === 'function') {
      file.text().then(resolve, reject);
      return;
    }
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result ?? ''));
    reader.onerror = () => reject(reader.error ?? new Error('Unable to read the selected file.'));
    reader.readAsText(file);
  });
}

/**
 * Admin Role Workspace section for submitting daily settlement CSV files,
 * polling reconciliation job status, and inspecting the discrepancy report.
 */
export function AdminSettlementReconciliationSection() {
  const queryClient = useQueryClient();
  const billersQuery = useQuery({
    queryKey: billerCatalogKeys.adminBillers,
    queryFn: ({ signal }) => fetchAdminBillers(signal),
  });

  const jobsQuery = useQuery({
    queryKey: reconciliationKeys.jobs,
    queryFn: ({ signal }) => fetchSettlementJobs(signal),
  });

  const services: BillerServiceDetails[] = useMemo(() => {
    const billers = Array.isArray(billersQuery.data) ? billersQuery.data : [];
    return billers.flatMap((biller) => biller.services ?? []);
  }, [billersQuery.data]);

  const serviceNamesById = useMemo(() => {
    const map = new Map<number, string>();
    for (const service of services) {
      map.set(service.serviceId, `${service.billerName} — ${service.name}`);
    }
    return map;
  }, [services]);

  const [selectedServiceId, setSelectedServiceId] = useState<number | null>(null);
  const activeServiceId =
    selectedServiceId !== null && services.some((s) => s.serviceId === selectedServiceId)
      ? selectedServiceId
      : (services[0]?.serviceId ?? null);

  const [settlementDate, setSettlementDate] = useState('');
  const [fileName, setFileName] = useState('');
  const [csvContent, setCsvContent] = useState('');
  const [fileError, setFileError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [submittedJob, setSubmittedJob] = useState<SettlementJob | null>(null);
  const [selectedReportId, setSelectedReportId] = useState<string | null>(null);

  const submitMutation = useMutation({
    mutationFn: submitSettlementJob,
    onMutate: () => {
      setFormError(null);
      setSelectedReportId(null);
    },
    onSuccess: (job) => {
      setSubmittedJob(job);
      void queryClient.invalidateQueries({ queryKey: reconciliationKeys.jobs });
    },
    onError: (err) => {
      setSubmittedJob(null);
      setFormError(formatError(err));
    },
  });

  const activeJobId = submittedJob?.id ?? null;
  const jobQuery = useQuery({
    queryKey: reconciliationKeys.job(activeJobId ?? ''),
    queryFn: ({ signal }) => fetchSettlementJob(activeJobId!, signal),
    enabled: activeJobId !== null,
    refetchInterval: (query) => {
      if (query.state.status === 'error') {
        return false;
      }
      const status = query.state.data?.status ?? submittedJob?.status;
      return status && isPendingSettlementJobStatus(status) ? 1000 : false;
    },
  });

  const displayedJob = jobQuery.data ?? submittedJob;

  useEffect(() => {
    if (jobQuery.data && !isPendingSettlementJobStatus(jobQuery.data.status)) {
      void queryClient.invalidateQueries({ queryKey: reconciliationKeys.jobs });
    }
  }, [jobQuery.data, queryClient]);

  const reportId =
    (displayedJob?.status === 'Completed' ? displayedJob.reportId : null) ?? selectedReportId;

  const reportQuery = useQuery({
    queryKey: reconciliationKeys.report(reportId ?? ''),
    queryFn: ({ signal }) => fetchSettlementReport(reportId!, signal),
    enabled: reportId !== null,
  });

  async function handleFileChange(e: ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    if (!file) return;

    if (!file.name.toLowerCase().endsWith('.csv')) {
      setFileError('Please select a .csv settlement file.');
      setCsvContent('');
      return;
    }

    setFileError(null);
    setFileName(file.name);
    try {
      const content = await readCsvFile(file);
      setCsvContent(content);
    } catch {
      setFileError('Unable to read the selected CSV file.');
    }
  }

  function handleSubmit(e: FormEvent) {
    e.preventDefault();
    if (activeServiceId === null) {
      setFormError('Select a Biller Service.');
      return;
    }
    if (!settlementDate) {
      setFormError('Settlement date is required.');
      return;
    }
    if (!csvContent.trim()) {
      setFormError('Settlement CSV content is required.');
      return;
    }

    setSubmittedJob(null);
    submitMutation.mutate({
      billerServiceId: activeServiceId,
      settlementDate,
      fileName: fileName.trim() || 'settlement.csv',
      csvContent,
    });
  }

  const isJobPending = Boolean(displayedJob && isPendingSettlementJobStatus(displayedJob.status));
  const report = reportQuery.data;

  return (
    <section
      aria-labelledby="admin-reconciliation-heading"
      className="space-y-6 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="admin-reconciliation-heading" className="text-lg font-semibold text-slate-900">
          Settlement Reconciliation
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Submit a daily settlement CSV for a Biller Service, then inspect the resulting discrepancy
          report.
        </p>
      </div>

      {billersQuery.isLoading ? (
        <p className="text-sm text-slate-500">Loading Biller Services...</p>
      ) : billersQuery.isError ? (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {formatError(billersQuery.error)}
        </p>
      ) : services.length === 0 ? (
        <p className="text-sm text-slate-500">
          No Biller Services available yet. Add a Biller Service above to run reconciliation.
        </p>
      ) : (
        <form
          onSubmit={handleSubmit}
          className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4"
        >
          <h3 className="text-sm font-semibold text-slate-900">Submit Settlement Job</h3>
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            <div>
              <label
                htmlFor="recon-biller-service-select"
                className="block text-xs font-medium text-slate-700"
              >
                Biller Service
              </label>
              <select
                id="recon-biller-service-select"
                value={activeServiceId ?? ''}
                onChange={(e) => setSelectedServiceId(Number(e.target.value))}
                className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
              >
                {services.map((service) => (
                  <option key={service.serviceId} value={service.serviceId}>
                    {service.billerName} — {service.name} ({service.feeCategory})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label
                htmlFor="recon-settlement-date"
                className="block text-xs font-medium text-slate-700"
              >
                Settlement Date
              </label>
              <input
                id="recon-settlement-date"
                type="date"
                value={settlementDate}
                onChange={(e) => setSettlementDate(e.target.value)}
                className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
              />
            </div>
            <div>
              <label
                htmlFor="recon-file-name"
                className="block text-xs font-medium text-slate-700"
              >
                File Name
              </label>
              <input
                id="recon-file-name"
                type="text"
                value={fileName}
                onChange={(e) => setFileName(e.target.value)}
                placeholder="settlement-2026-12-17.csv"
                className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
              />
            </div>
          </div>

          <div className="grid gap-3 sm:grid-cols-2">
            <div>
              <label
                htmlFor="recon-csv-file"
                className="block text-xs font-medium text-slate-700"
              >
                Settlement CSV File
              </label>
              <input
                id="recon-csv-file"
                type="file"
                accept=".csv,text/csv"
                onChange={(e) => void handleFileChange(e)}
                className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
              />
            </div>
            <div>
              <label
                htmlFor="recon-csv-content"
                className="block text-xs font-medium text-slate-700"
              >
                Or Paste CSV Content
              </label>
              <textarea
                id="recon-csv-content"
                value={csvContent}
                onChange={(e) => setCsvContent(e.target.value)}
                placeholder={'ExternalPaymentReference,Amount\nPAY-abc123,152.50'}
                rows={4}
                className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 font-mono text-xs text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
              />
            </div>
          </div>

          {fileError ? (
            <p role="alert" className="text-sm text-rose-600">
              {fileError}
            </p>
          ) : null}
          {formError ? (
            <p role="alert" className="text-sm text-rose-600">
              {formError}
            </p>
          ) : null}

          <button
            type="submit"
            disabled={submitMutation.isPending}
            className="rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
          >
            {submitMutation.isPending ? 'Submitting...' : 'Submit Reconciliation Job'}
          </button>
        </form>
      )}

      {displayedJob || selectedReportId ? (
        <div className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
          {displayedJob ? (
            <>
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h3 className="text-sm font-semibold text-slate-900">Reconciliation Job</h3>
                <span
                  className={`rounded-full px-2.5 py-0.5 text-xs font-medium ${
                    JOB_STATUS_BADGE_CLASSES[displayedJob.status] ?? 'bg-slate-100 text-slate-700'
                  }`}
                >
                  {displayedJob.status}
                </span>
              </div>

              {isJobPending ? (
                <p role="status" className="text-sm text-slate-600">
                  Awaiting reconciliation... polling job status.
                </p>
              ) : null}

              {jobQuery.isError ? (
                <p role="alert" className="text-sm text-rose-600">
                  {formatError(jobQuery.error)}
                </p>
              ) : null}

              {displayedJob.status === 'Failed' ? (
                <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
                  {displayedJob.error ??
                    'Settlement processing failed. Check the file and submit it again.'}
                </p>
              ) : null}

              {displayedJob.status !== 'Pending' &&
              displayedJob.status !== 'Completed' &&
              displayedJob.status !== 'Failed' ? (
                <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
                  Unexpected reconciliation job status: {displayedJob.status}
                </p>
              ) : null}
            </>
          ) : (
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 className="text-sm font-semibold text-slate-900">Reconciliation Report</h3>
            </div>
          )}

          {reportId !== null && reportQuery.isLoading ? (
            <p className="text-sm text-slate-500">Loading reconciliation report...</p>
          ) : null}
          {reportQuery.isError ? (
            <p role="alert" className="text-sm text-rose-600">
              {formatError(reportQuery.error)}
            </p>
          ) : null}

          {report ? (
            <div data-testid="reconciliation-report" className="space-y-4">
              <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
                <div>
                  <dt className="text-xs font-medium text-slate-500">File Name</dt>
                  <dd className="mt-0.5 text-sm font-semibold text-slate-900">{report.fileName}</dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-slate-500">Settlement Date</dt>
                  <dd className="mt-0.5 text-sm font-semibold text-slate-900">
                    {report.settlementDate}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-slate-500">Settlement Records</dt>
                  <dd className="mt-0.5 text-sm font-semibold text-slate-900">
                    {report.settlementRecordCount}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-slate-500">Matched</dt>
                  <dd className="mt-0.5 text-sm font-semibold text-slate-900">
                    {report.matchedCount}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-slate-500">Settled Volume</dt>
                  <dd className="mt-0.5 text-sm font-semibold text-slate-900">
                    {formatEgp(report.settledVolume)}
                  </dd>
                </div>
              </dl>

              <div className="overflow-x-auto">
                <h4 className="text-xs font-semibold uppercase tracking-wide text-slate-600">
                  Discrepancies ({report.discrepancies.length})
                </h4>
                {report.discrepancies.length === 0 ? (
                  <p className="mt-2 text-sm text-slate-500">No discrepancies found.</p>
                ) : (
                  <table className="mt-2 min-w-full divide-y divide-slate-200 text-sm">
                    <thead>
                      <tr className="text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                        <th className="py-2 pr-4">Reference</th>
                        <th className="py-2 pr-4">Category</th>
                        <th className="py-2 pr-4">Settlement Amount</th>
                        <th className="py-2 pr-4">Internal Amount</th>
                        <th className="py-2 pr-4">Internal Status</th>
                        <th className="py-2">Status</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {report.discrepancies.map((discrepancy, index) => (
                        <tr key={`${discrepancy.reference}-${index}`}>
                          <td className="py-3 pr-4 font-mono text-xs text-slate-900">
                            {discrepancy.reference}
                          </td>
                          <td className="py-3 pr-4 text-slate-600">{discrepancy.category}</td>
                          <td className="py-3 pr-4 text-slate-600">
                            {discrepancy.settlementAmount !== null
                              ? formatEgp(discrepancy.settlementAmount)
                              : '—'}
                          </td>
                          <td className="py-3 pr-4 text-slate-600">
                            {discrepancy.internalAmount !== null
                              ? formatEgp(discrepancy.internalAmount)
                              : '—'}
                          </td>
                          <td className="py-3 pr-4 text-slate-600">
                            {discrepancy.internalStatus ?? '—'}
                          </td>
                          <td className="py-3">
                            <span className="rounded-full bg-rose-50 px-2.5 py-0.5 text-xs font-medium text-rose-700">
                              {discrepancy.status}
                            </span>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </div>
            </div>
          ) : null}
        </div>
      ) : null}

      <div className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
        <h3 className="text-sm font-semibold text-slate-900">Recent Reconciliation Jobs</h3>
        {jobsQuery.isLoading ? (
          <p className="text-sm text-slate-500">Loading recent reconciliation jobs...</p>
        ) : jobsQuery.isError ? (
          <p role="alert" className="text-sm text-rose-600">
            {formatError(jobsQuery.error)}
          </p>
        ) : !jobsQuery.data || jobsQuery.data.length === 0 ? (
          <p className="text-sm text-slate-500">No reconciliation jobs submitted yet.</p>
        ) : (
          <div className="overflow-x-auto">
            <table
              aria-label="Recent reconciliation jobs"
              className="min-w-full divide-y divide-slate-200 text-sm"
            >
              <thead>
                <tr className="text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                  <th className="py-2 pr-4">File Name</th>
                  <th className="py-2 pr-4">Biller Service</th>
                  <th className="py-2 pr-4">Settlement Date</th>
                  <th className="py-2 pr-4">Submitted</th>
                  <th className="py-2 pr-4">Status</th>
                  <th className="py-2">Report</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {jobsQuery.data.map((job) => (
                  <tr key={job.id}>
                    <td className="py-2.5 pr-4 font-medium text-slate-900">{job.fileName}</td>
                    <td className="py-2.5 pr-4 text-slate-600">
                      {serviceNamesById.get(job.billerServiceId) ??
                        `Biller Service #${job.billerServiceId}`}
                    </td>
                    <td className="py-2.5 pr-4 text-slate-600">{job.settlementDate}</td>
                    <td className="py-2.5 pr-4 text-slate-600">
                      {formatUtcTimestamp(job.submittedAtUtc)}
                    </td>
                    <td className="py-2.5 pr-4">
                      <span
                        className={`rounded-full px-2.5 py-0.5 text-xs font-medium ${
                          JOB_STATUS_BADGE_CLASSES[job.status] ?? 'bg-slate-100 text-slate-700'
                        }`}
                      >
                        {job.status}
                      </span>
                    </td>
                    <td className="py-2.5">
                      {job.status === 'Completed' && job.reportId ? (
                        <button
                          type="button"
                          onClick={() => {
                            setSubmittedJob(null);
                            setSelectedReportId(job.reportId);
                          }}
                          className="rounded-md border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-100"
                        >
                          View Report
                        </button>
                      ) : (
                        <span className="text-xs text-slate-400">—</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </section>
  );
}

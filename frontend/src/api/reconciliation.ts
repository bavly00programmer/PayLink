import { apiFetch } from './client';

export type SettlementJobStatus = 'Pending' | 'Completed' | 'Failed' | (string & {});

/** Async settlement reconciliation job submitted to `POST /admin/reconciliation/jobs`. */
export interface SettlementJob {
  id: string;
  status: SettlementJobStatus;
  reportId: string | null;
  error: string | null;
}

/** Recent reconciliation job summary returned by `GET /admin/reconciliation/jobs`. */
export interface SettlementJobSummary extends SettlementJob {
  billerServiceId: number;
  settlementDate: string;
  fileName: string;
  submittedAtUtc: string;
}

/** A single settlement discrepancy row on a reconciliation report. */
export interface SettlementDiscrepancy {
  reference: string;
  settlementAmount: number | null;
  internalAmount: number | null;
  category: string;
  internalStatus: string | null;
  status: string;
}

/** Completed reconciliation report returned by `GET /admin/reconciliation/reports/{id}`. */
export interface SettlementReport {
  id: string;
  billerServiceId: number;
  settlementDate: string;
  fileName: string;
  settlementRecordCount: number;
  matchedCount: number;
  settledVolume: number;
  discrepancies: SettlementDiscrepancy[];
}

export interface SubmitSettlementJobRequest {
  billerServiceId: number;
  settlementDate: string;
  fileName: string;
  csvContent: string;
}

/** TanStack Query keys for settlement reconciliation jobs and reports. */
export const reconciliationKeys = {
  jobs: ['reconciliation', 'jobs'] as const,
  job: (id: string) => ['reconciliation', 'jobs', id] as const,
  report: (id: string) => ['reconciliation', 'reports', id] as const,
};

/** Returns true while a settlement job is still awaiting background processing. */
export function isPendingSettlementJobStatus(status: SettlementJobStatus): boolean {
  return status === 'Pending';
}

/** Submits a daily settlement CSV as JSON via `POST /admin/reconciliation/jobs`. */
export function submitSettlementJob(request: SubmitSettlementJobRequest): Promise<SettlementJob> {
  return apiFetch<SettlementJob>('/admin/reconciliation/jobs', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

/** Lists recent reconciliation jobs newest-first via `GET /admin/reconciliation/jobs`. */
export function fetchSettlementJobs(signal?: AbortSignal): Promise<SettlementJobSummary[]> {
  return apiFetch<SettlementJobSummary[]>('/admin/reconciliation/jobs', { signal });
}

/** Fetches a reconciliation job by id via `GET /admin/reconciliation/jobs/{id}`. */
export function fetchSettlementJob(id: string, signal?: AbortSignal): Promise<SettlementJob> {
  return apiFetch<SettlementJob>(`/admin/reconciliation/jobs/${encodeURIComponent(id)}`, {
    signal,
  });
}

/** Fetches a completed reconciliation report via `GET /admin/reconciliation/reports/{id}`. */
export function fetchSettlementReport(
  id: string,
  signal?: AbortSignal,
): Promise<SettlementReport> {
  return apiFetch<SettlementReport>(`/admin/reconciliation/reports/${encodeURIComponent(id)}`, {
    signal,
  });
}

import { apiFetch } from './client';

export interface AuditLogEntry {
  id: number;
  actorId: string;
  action: string;
  entityType: string;
  entityId: string;
  occurredAt: string;
  details: string | null;
}

export interface AuditLogPage {
  items: AuditLogEntry[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface AuditLogQuery {
  actor?: string;
  action?: string;
  entity?: string;
  from?: string;
  to?: string;
  page: number;
  pageSize: number;
}

export const auditKeys = {
  list: (query: AuditLogQuery) =>
    [
      'audit',
      'list',
      query.actor ?? '',
      query.action ?? '',
      query.entity ?? '',
      query.from ?? '',
      query.to ?? '',
      query.page,
      query.pageSize,
    ] as const,
};

/** Fetches paginated, filterable admin audit log entries via `GET /admin/audit`. */
export function fetchAdminAuditLog(
  query: AuditLogQuery,
  signal?: AbortSignal,
): Promise<AuditLogPage> {
  const params = new URLSearchParams();
  if (query.actor?.trim()) params.set('actor', query.actor.trim());
  if (query.action?.trim()) params.set('action', query.action.trim());
  if (query.entity?.trim()) params.set('entity', query.entity.trim());
  if (query.from) params.set('from', query.from);
  if (query.to) params.set('to', query.to);
  params.set('page', String(query.page));
  params.set('pageSize', String(query.pageSize));
  return apiFetch<AuditLogPage>(`/admin/audit?${params.toString()}`, { signal });
}

import type { AccountCreatedResult, VerificationLevel } from './auth';
import { apiFetch } from './client';

export interface AdminCustomerSummary {
  userId: string;
  email: string;
  fullName: string;
  phoneNumber: string | null;
  verificationLevel: VerificationLevel;
  isBlocked: boolean;
  blockedUntilUtc: string | null;
  createdAtUtc: string;
}

export interface AdminAgentSummary {
  userId: string;
  email: string;
  fullName: string;
  phoneNumber: string | null;
  terminalCode: string;
  isBlocked: boolean;
  blockedUntilUtc: string | null;
  createdAtUtc: string;
}

export interface CreateAgentRequest {
  email: string;
  phoneNumber: string;
  fullName: string;
  password: string;
  terminalCode: string;
}

export interface CreateSupportEmployeeRequest {
  email: string;
  phoneNumber: string;
  fullName: string;
  password: string;
}

export const adminAccountKeys = {
  customers: (query: string) => ['admin', 'customers', query] as const,
  allCustomers: ['admin', 'customers'] as const,
  agents: ['admin', 'agents'] as const,
};

/** Lists provisioned Agent accounts with their terminal codes (Admin only). */
export function fetchAdminAgents(signal?: AbortSignal): Promise<AdminAgentSummary[]> {
  return apiFetch<AdminAgentSummary[]>('/admin/accounts/agents', { signal });
}

/** Lists or searches customers for Admin and Support operations. */
export function fetchAdminCustomers(
  query?: string,
  signal?: AbortSignal,
): Promise<AdminCustomerSummary[]> {
  const trimmed = query?.trim() ?? '';
  const path = trimmed
    ? `/admin/customers?query=${encodeURIComponent(trimmed)}`
    : '/admin/customers';
  return apiFetch<AdminCustomerSummary[]>(path, { signal });
}

/** Upgrades a customer's verification level (Admin only). */
export function upgradeCustomerVerification(
  customerId: string,
  verificationLevel: VerificationLevel,
): Promise<void> {
  return apiFetch<void>(`/admin/accounts/customers/${encodeURIComponent(customerId)}/verification`, {
    method: 'PATCH',
    body: JSON.stringify({ verificationLevel }),
  });
}

/** Blocks a customer account (Admin or SupportEmployee). */
export function blockCustomer(customerId: string): Promise<void> {
  return apiFetch<void>(`/admin/accounts/customers/${encodeURIComponent(customerId)}/block`, {
    method: 'POST',
  });
}

/** Unblocks a customer account (Admin or SupportEmployee). */
export function unblockCustomer(customerId: string): Promise<void> {
  return apiFetch<void>(`/admin/accounts/customers/${encodeURIComponent(customerId)}/unblock`, {
    method: 'POST',
  });
}

/** Creates a new Agent account with terminal code (Admin only). */
export function createAgentAccount(request: CreateAgentRequest): Promise<AccountCreatedResult> {
  return apiFetch<AccountCreatedResult>('/admin/accounts/agents', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

/** Creates a new SupportEmployee account (Admin only). */
export function createSupportEmployeeAccount(
  request: CreateSupportEmployeeRequest,
): Promise<AccountCreatedResult> {
  return apiFetch<AccountCreatedResult>('/admin/accounts/support-employees', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

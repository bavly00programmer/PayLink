import type { AccountSummary } from './auth';
import { apiFetch } from './client';
import type { WalletTopUpResult } from './wallet';

export interface AgentCashTopUpRequest {
  customerId: string;
  amount: number;
}

export type CommissionDecisionStatus =
  | 'AwaitingOutcome'
  | 'PendingCredit'
  | 'Credited'
  | 'NotEligible'
  | (string & {});

export interface AgentCommissionResult {
  paymentReference: string;
  agentId: string;
  serviceFee: number;
  amount: number;
  status: CommissionDecisionStatus;
  decisionReason: string | null;
  updatedAt: string;
}

export interface AgentCustomerLookupResult extends AccountSummary {
  availableBalance: number;
  heldBalance: number;
  currency: string;
  isBlocked: boolean;
  blockedUntilUtc: string | null;
}

/** TanStack Query keys for Agent workspace queries. */
export const agentKeys = {
  commissions: ['agents', 'commissions'] as const,
};

/** Looks up a target customer account by email or user ID for an authenticated Agent. */
export function lookupCustomerForAgent(query: string): Promise<AgentCustomerLookupResult> {
  const params = new URLSearchParams({ query: query.trim() });
  return apiFetch<AgentCustomerLookupResult>(`/agents/customers/lookup?${params.toString()}`);
}

/** Submits an agent cash wallet top-up on behalf of a selected customer. */
export function submitAgentCashTopUp(
  customerId: string,
  amount: number,
): Promise<WalletTopUpResult> {
  const body: AgentCashTopUpRequest = { customerId, amount };
  return apiFetch<WalletTopUpResult>('/agents/wallet-top-ups', {
    method: 'POST',
    body: JSON.stringify(body),
  });
}

/** Fetches the authenticated agent's earned commission records from `/agents/commissions`. */
export function fetchAgentCommissions(signal?: AbortSignal): Promise<AgentCommissionResult[]> {
  return apiFetch<AgentCommissionResult[]>('/agents/commissions', { signal });
}

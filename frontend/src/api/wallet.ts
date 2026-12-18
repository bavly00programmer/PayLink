import { apiFetch } from './client';

export type LedgerEntryType =
  | 'TopUp'
  | 'Hold'
  | 'Capture'
  | 'Release'
  | 'Refund'
  | 'Commission'
  | (string & {});

export type BalanceBucket = 'Available' | 'Held' | (string & {});
export type TopUpMethod = 'SimulatedCard';

export interface WalletBalanceDto {
  ownerUserId: string;
  currency: string;
  availableBalance: number;
  heldBalance: number;
}

export interface LedgerEntryDto {
  id: number;
  amount: number;
  entryType: LedgerEntryType;
  balanceBucket: BalanceBucket;
  referenceType: string;
  referenceId: string;
  createdAtUtc: string;
}

export interface WalletTopUpRequest {
  amount: number;
  method: TopUpMethod;
}

export interface WalletTopUpResult {
  reference: string;
  amount: number;
  status: string;
  completedAtUtc: string;
}

/** TanStack Query keys for customer wallet balance and ledger queries. */
export const walletKeys = {
  balance: ['wallet', 'balance'] as const,
  ledger: ['wallet', 'ledger'] as const,
};

/** Fetches the authenticated customer's wallet balance from `/wallet`. */
export function fetchWalletBalance(signal?: AbortSignal): Promise<WalletBalanceDto> {
  return apiFetch<WalletBalanceDto>('/wallet', { signal });
}

/** Fetches the authenticated customer's chronological wallet ledger from `/wallet/ledger`. */
export function fetchWalletLedger(signal?: AbortSignal): Promise<LedgerEntryDto[]> {
  return apiFetch<LedgerEntryDto[]>('/wallet/ledger', { signal });
}

/** Submits a simulated-card top-up to `/wallet/top-ups`. */
export function topUpWalletSimulatedCard(amount: number): Promise<WalletTopUpResult> {
  const request: WalletTopUpRequest = {
    amount,
    method: 'SimulatedCard',
  };
  return apiFetch<WalletTopUpResult>('/wallet/top-ups', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

import { apiFetch } from './client';

export type AccountType = 'Customer' | 'Agent' | 'Admin' | 'SupportEmployee' | (string & {});
export type VerificationLevel = 'Basic' | 'Verified';

export interface AccountSummary {
  userId: string;
  email: string;
  fullName: string;
  accountType: AccountType;
  verificationLevel: VerificationLevel | null;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface LoginResponse {
  accessToken: string;
  expiresIn?: number;
  tokenType?: string;
}

export interface RegisterCustomerRequest {
  email: string;
  phoneNumber: string;
  fullName: string;
  password: string;
}

export interface AccountCreatedResult {
  userId: string;
  email: string;
  fullName: string;
  accountType: string;
}

/** Authenticates an existing account and returns a Bearer token payload. */
export function loginAccount(request: LoginRequest): Promise<LoginResponse> {
  return apiFetch<LoginResponse>('/accounts/login', {
    method: 'POST',
    body: JSON.stringify(request),
    skipAuthRedirect: true,
  });
}

/** Registers a new Customer account. */
export function registerCustomer(request: RegisterCustomerRequest): Promise<AccountCreatedResult> {
  return apiFetch<AccountCreatedResult>('/accounts/customers', {
    method: 'POST',
    body: JSON.stringify(request),
    skipAuthRedirect: true,
  });
}

/** Fetches the authenticated user's profile and role from /accounts/me. */
export function fetchMyAccount(signal?: AbortSignal): Promise<AccountSummary> {
  return apiFetch<AccountSummary>('/accounts/me', { signal });
}

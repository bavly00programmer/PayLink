import { createContext, useContext } from 'react';
import type { AccountSummary, LoginRequest, RegisterCustomerRequest } from '../api/auth';

export interface AuthContextValue {
  token: string | null;
  account: AccountSummary | null;
  isLoadingAccount: boolean;
  accountError: Error | null;
  login: (request: LoginRequest) => Promise<AccountSummary>;
  register: (request: RegisterCustomerRequest) => Promise<AccountSummary>;
  signOut: () => void;
}

export const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) {
    throw new Error('useAuth must be used within an AuthProvider');
  }
  return ctx;
}

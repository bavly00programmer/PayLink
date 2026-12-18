import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchMyAccount,
  loginAccount,
  registerCustomer,
  type AccountSummary,
  type LoginRequest,
  type RegisterCustomerRequest,
} from '../api/auth';
import { setUnauthorizedHandler } from '../api/client';
import { clearStoredToken, getStoredToken, setStoredToken } from '../api/session';
import { AuthContext, type AuthContextValue } from './useAuth';

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [token, setToken] = useState<string | null>(() => getStoredToken());

  const signOut = useCallback(() => {
    clearStoredToken();
    setToken(null);
    queryClient.removeQueries({ queryKey: ['accounts', 'me'] });
  }, [queryClient]);

  useEffect(() => {
    setUnauthorizedHandler(signOut);
    return () => {
      setUnauthorizedHandler(null);
    };
  }, [signOut]);

  const {
    data: account,
    isLoading: isLoadingAccount,
    error: accountError,
  } = useQuery({
    queryKey: ['accounts', 'me', token],
    queryFn: ({ signal }) => fetchMyAccount(signal),
    enabled: Boolean(token),
    retry: false,
  });

  const completeLoginWithToken = useCallback(
    async (accessToken: string): Promise<AccountSummary> => {
      setStoredToken(accessToken);
      setToken(accessToken);
      try {
        return await queryClient.fetchQuery({
          queryKey: ['accounts', 'me', accessToken],
          queryFn: ({ signal }) => fetchMyAccount(signal),
        });
      } catch (error) {
        clearStoredToken();
        setToken(null);
        throw error;
      }
    },
    [queryClient],
  );

  const login = useCallback(
    async (request: LoginRequest): Promise<AccountSummary> => {
      const response = await loginAccount(request);
      return completeLoginWithToken(response.accessToken);
    },
    [completeLoginWithToken],
  );

  const register = useCallback(
    async (request: RegisterCustomerRequest): Promise<AccountSummary> => {
      await registerCustomer(request);
      return login({ email: request.email, password: request.password });
    },
    [login],
  );

  const value = useMemo<AuthContextValue>(
    () => ({
      token,
      account: account ?? null,
      isLoadingAccount: Boolean(token) && isLoadingAccount,
      accountError: accountError instanceof Error ? accountError : null,
      login,
      register,
      signOut,
    }),
    [token, account, isLoadingAccount, accountError, login, register, signOut],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

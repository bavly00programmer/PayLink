import type { ReactNode } from 'react';
import { useAuth } from '../auth/useAuth';
import { getWorkspaceLabel } from '../auth/roles';

interface RoleWorkspaceShellProps {
  children?: ReactNode;
}

/** Shared authenticated shell displaying account role, verification level, and Sign out control. */
export function RoleWorkspaceShell({ children }: RoleWorkspaceShellProps) {
  const { account, signOut } = useAuth();

  if (!account) {
    return null;
  }

  const workspaceLabel = getWorkspaceLabel(account.accountType);

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-4 px-6 py-4">
          <div className="flex items-center gap-3">
            <span className="text-lg font-bold tracking-tight text-slate-900">PayLink</span>
            <span className="rounded-full bg-slate-100 px-3 py-1 text-xs font-semibold text-slate-700">
              {workspaceLabel}
            </span>
          </div>

          <div className="flex flex-wrap items-center gap-4 text-sm">
            <div className="text-right">
              <p className="font-medium text-slate-900">{account.fullName || account.email}</p>
              <p className="text-xs text-slate-500">{account.email}</p>
            </div>

            {account.verificationLevel ? (
              <span
                aria-label="Verification level"
                className="rounded-full bg-emerald-50 px-3 py-1 text-xs font-semibold text-emerald-700 ring-1 ring-emerald-200"
              >
                Verification: {account.verificationLevel}
              </span>
            ) : (
              <span
                aria-label="Account role"
                className="rounded-full bg-indigo-50 px-3 py-1 text-xs font-semibold text-indigo-700 ring-1 ring-indigo-200"
              >
                Role: {account.accountType}
              </span>
            )}

            <button
              type="button"
              onClick={signOut}
              className="rounded-lg border border-slate-300 bg-white px-3.5 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              Sign out
            </button>
          </div>
        </div>
      </header>

      <main className="mx-auto max-w-6xl px-6 py-8">{children}</main>
    </div>
  );
}

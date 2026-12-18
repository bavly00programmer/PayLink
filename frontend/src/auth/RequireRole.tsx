import type { ReactNode } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { WorkspaceLoadingScreen } from '../components/WorkspaceLoadingScreen';
import { useAuth } from './useAuth';
import { getWorkspaceHomePath, type WorkspaceRole } from './roles';

interface RequireRoleProps {
  allowedRoles: WorkspaceRole[];
  children: ReactNode;
}

/** Guards a Role Workspace route against unauthenticated or unauthorized users. */
export function RequireRole({ allowedRoles, children }: RequireRoleProps) {
  const { token, account, isLoadingAccount, accountError, signOut } = useAuth();

  if (!token) {
    return <Navigate to="/login" replace />;
  }

  if (isLoadingAccount) {
    return <WorkspaceLoadingScreen />;
  }

  if (accountError || !account) {
    return (
      <div className="mx-auto flex min-h-screen max-w-md flex-col items-center justify-center px-6">
        <div role="alert" className="w-full rounded-xl border border-rose-200 bg-white p-6 shadow-sm">
          <h1 className="text-lg font-semibold text-slate-900">Unable to load account</h1>
          <p className="mt-1 text-sm text-rose-700">
            {accountError?.message ?? 'Your session could not be verified.'}
          </p>
          <button
            type="button"
            onClick={signOut}
            className="mt-4 rounded-lg bg-slate-900 px-4 py-2 text-sm font-medium text-white hover:bg-slate-800"
          >
            Back to Sign in
          </button>
        </div>
      </div>
    );
  }

  if (!allowedRoles.includes(account.accountType as WorkspaceRole)) {
    const homePath = getWorkspaceHomePath(account.accountType);
    return (
      <main className="mx-auto flex min-h-screen max-w-lg flex-col items-center justify-center px-6">
        <section
          role="alert"
          className="w-full rounded-xl border border-amber-200 bg-white p-8 shadow-sm"
        >
          <h1 className="text-xl font-semibold text-slate-900">Access denied</h1>
          <p className="mt-2 text-sm text-slate-600">
            Your account ({account.accountType}) does not have permission to access this Role Workspace.
          </p>
          <div className="mt-6 flex items-center gap-3">
            <Link
              to={homePath}
              className="rounded-lg bg-slate-900 px-4 py-2 text-sm font-medium text-white hover:bg-slate-800"
            >
              Go to your workspace
            </Link>
            <button
              type="button"
              onClick={signOut}
              className="rounded-lg border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              Sign out
            </button>
          </div>
        </section>
      </main>
    );
  }

  return <>{children}</>;
}

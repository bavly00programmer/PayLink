import type { ReactNode } from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import { AuthProvider } from './auth/AuthContext';
import { useAuth } from './auth/useAuth';
import { RequireRole } from './auth/RequireRole';
import { getWorkspaceHomePath, type WorkspaceRole } from './auth/roles';
import { RoleWorkspaceShell } from './components/RoleWorkspaceShell';
import { WorkspaceLoadingScreen } from './components/WorkspaceLoadingScreen';
import { HealthPage } from './pages/HealthPage';
import { LoginPage } from './pages/LoginPage';
import { RegisterPage } from './pages/RegisterPage';
import {
  AdminWorkspacePage,
  AgentWorkspacePage,
  CustomerWorkspacePage,
  SupportWorkspacePage,
} from './pages/workspaces';

function RootRedirect() {
  const { token, account, isLoadingAccount } = useAuth();

  if (!token) {
    return <Navigate to="/login" replace />;
  }

  if (isLoadingAccount) {
    return <WorkspaceLoadingScreen />;
  }

  if (!account) {
    return <Navigate to="/login" replace />;
  }

  return <Navigate to={getWorkspaceHomePath(account.accountType)} replace />;
}

const WORKSPACE_ROUTES: Array<{
  path: string;
  role: WorkspaceRole;
  element: ReactNode;
}> = [
  { path: '/customer', role: 'Customer', element: <CustomerWorkspacePage /> },
  { path: '/agent', role: 'Agent', element: <AgentWorkspacePage /> },
  { path: '/admin', role: 'Admin', element: <AdminWorkspacePage /> },
  { path: '/support', role: 'SupportEmployee', element: <SupportWorkspacePage /> },
];

/** Root PayLink SPA router with authentication and role-guarded Role Workspaces. */
export function App() {
  return (
    <AuthProvider>
      <Routes>
        <Route path="/" element={<RootRedirect />} />
        <Route path="/login" element={<LoginPage />} />
        <Route path="/register" element={<RegisterPage />} />
        <Route path="/health" element={<HealthPage />} />
        {WORKSPACE_ROUTES.map(({ path, role, element }) => (
          <Route
            key={path}
            path={path}
            element={
              <RequireRole allowedRoles={[role]}>
                <RoleWorkspaceShell>{element}</RoleWorkspaceShell>
              </RequireRole>
            }
          />
        ))}
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </AuthProvider>
  );
}

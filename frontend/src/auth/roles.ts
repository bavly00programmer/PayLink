import type { AccountType } from '../api/auth';

export type WorkspaceRole = 'Customer' | 'Agent' | 'Admin' | 'SupportEmployee';

const ROLE_HOME_PATHS: Record<WorkspaceRole, string> = {
  Customer: '/customer',
  Agent: '/agent',
  Admin: '/admin',
  SupportEmployee: '/support',
};

const ROLE_LABELS: Record<WorkspaceRole, string> = {
  Customer: 'Customer Workspace',
  Agent: 'Agent Workspace',
  Admin: 'Admin Workspace',
  SupportEmployee: 'Support Workspace',
};

/** Returns the default Role Workspace route for the given accountType. */
export function getWorkspaceHomePath(accountType: AccountType): string {
  if (accountType in ROLE_HOME_PATHS) {
    return ROLE_HOME_PATHS[accountType as WorkspaceRole];
  }
  return '/login';
}

/** Returns the human-readable Role Workspace title for the given accountType. */
export function getWorkspaceLabel(accountType: AccountType): string {
  if (accountType in ROLE_LABELS) {
    return ROLE_LABELS[accountType as WorkspaceRole];
  }
  return 'PayLink Workspace';
}

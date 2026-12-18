/** Centered loading state shown while resolving the authenticated Role Workspace. */
export function WorkspaceLoadingScreen() {
  return (
    <div className="flex min-h-screen items-center justify-center px-6">
      <p role="status" className="text-sm font-medium text-slate-600">
        Loading your Role Workspace...
      </p>
    </div>
  );
}

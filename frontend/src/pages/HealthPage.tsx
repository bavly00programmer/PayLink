import { useQuery } from '@tanstack/react-query';
import { fetchApiHealth } from '../api/health';

/** System health view displaying live PayLink API status. */
export function HealthPage() {
  const { data, isPending, isError, error } = useQuery({
    queryKey: ['api-health'],
    queryFn: ({ signal }) => fetchApiHealth(signal),
  });

  return (
    <main className="mx-auto flex min-h-screen max-w-2xl flex-col items-center justify-center px-6 py-12">
      <section className="w-full rounded-xl border border-slate-200 bg-white p-8 shadow-sm">
        <h1 className="text-2xl font-semibold tracking-tight text-slate-900">
          PayLink System Health
        </h1>
        <p className="mt-1 text-sm text-slate-600">
          Verifying connectivity to the PayLink API through{' '}
          <code className="rounded bg-slate-100 px-1.5 py-0.5">/api/health</code>.
        </p>

        <div className="mt-6 rounded-lg border border-slate-200 bg-slate-50 p-4">
          {isPending && (
            <p role="status" className="text-sm font-medium text-slate-700">
              Checking API health...
            </p>
          )}
          {isError && (
            <p role="alert" className="text-sm font-medium text-rose-700">
              API health check failed: {error instanceof Error ? error.message : 'Unknown error'}
            </p>
          )}
          {!isPending && !isError && (
            <p role="status" className="text-sm font-medium text-emerald-700">
              API status: <span className="font-semibold">{data}</span>
            </p>
          )}
        </div>
      </section>
    </main>
  );
}

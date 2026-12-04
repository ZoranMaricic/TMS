import { isApiError, isRealApi, login } from '@tms/api-client';
import { LoginForm } from '@tms/ui';
import { useQueryClient, type UseQueryResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';

/** Real-API mode only: shows the sign-in form when the session is missing (401). */
export function AuthGate({ me, children }: { me: UseQueryResult<unknown>; children: ReactNode }) {
  const qc = useQueryClient();
  if (isRealApi && me.isError && isApiError(me.error) && me.error.status === 401) {
    return (
      <main id="main" className="flex-1 px-4">
        <LoginForm
          onSubmit={async (email, password) => {
            await login(email, password);
            await qc.invalidateQueries();
          }}
        />
      </main>
    );
  }
  return <>{children}</>;
}

import { isApiError, login } from '@tms/api-client';
import { CompanyDeactivated, LoginForm } from '@tms/ui';
import { useQueryClient, type UseQueryResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';

/** Shows the sign-in form when the session is missing (401), e.g. after signing out. */
export function AuthGate({ me, children }: { me: UseQueryResult<unknown>; children: ReactNode }) {
  const qc = useQueryClient();
  if (me.isError && isApiError(me.error) && me.error.problem.code === 'tenant_deactivated') {
    return <CompanyDeactivated company={me.error.problem.params?.tenant as string | undefined} />;
  }
  if (me.isError && isApiError(me.error) && me.error.status === 401) {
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

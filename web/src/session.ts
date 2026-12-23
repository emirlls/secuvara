import { createContext, useContext } from 'react';
import type { Permission, SessionUser } from './api';

export interface SessionValue {
  user: SessionUser;
  reload: () => Promise<void>;
}

export const SessionContext = createContext<SessionValue | null>(null);

export function useSession() {
  const session = useContext(SessionContext);

  if (!session) {
    throw new Error('There is no session.');
  }

  return { ...session, can: (permission: Permission) => session.user.permissions.includes(permission) };
}

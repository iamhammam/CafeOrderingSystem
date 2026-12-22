import type { ReactNode } from 'react';
import { Navigate } from 'react-router-dom';
import type { UserRole } from '../lib/types';
import { useStaff } from './StaffContext';

/** Sends a user who opens a page that is not theirs to the page that is (the API enforces the roles anyway). */
export function RequireRole({ roles, children }: { roles: UserRole[]; children: ReactNode }) {
  const { user } = useStaff();
  if (!roles.includes(user.role)) return <Navigate to="/staff" replace />;
  return <>{children}</>;
}

export function StaffHome() {
  const { user } = useStaff();
  const target = user.role === 'Manager' ? '/manager' : user.role === 'Staff' ? '/floor' : '/kitchen';
  return <Navigate to={target} replace />;
}

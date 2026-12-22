import { Route, Routes } from 'react-router-dom';
import { Suspense, lazy } from 'react';
import { GuestPage } from './pages/GuestPage';
import { Home } from './pages/Home';
import { StaffLogin } from './pages/StaffLogin';
import { RequireRole, StaffHome } from './staff/RequireRole';
import { StaffShell } from './staff/StaffShell';

// Lazy-load heavy staff/admin/QR modules to keep initial guest bundle lean
const KitchenPage = lazy(() => import('./staff/KitchenPage').then((m) => ({ default: m.KitchenPage })));
const FloorPage = lazy(() => import('./staff/FloorPage').then((m) => ({ default: m.FloorPage })));
const DashboardPage = lazy(() => import('./staff/manager/DashboardPage').then((m) => ({ default: m.DashboardPage })));
const MenuAdminPage = lazy(() => import('./staff/manager/MenuAdminPage').then((m) => ({ default: m.MenuAdminPage })));
const TablesAdminPage = lazy(() => import('./staff/manager/TablesAdminPage').then((m) => ({ default: m.TablesAdminPage })));
const UsersAdminPage = lazy(() => import('./staff/manager/UsersAdminPage').then((m) => ({ default: m.UsersAdminPage })));
const AuditPage = lazy(() => import('./staff/manager/AuditPage').then((m) => ({ default: m.AuditPage })));
const ManagerQr = lazy(() => import('./pages/ManagerQr').then((m) => ({ default: m.ManagerQr })));

function Loader() {
  return <div className="page-wide"><p className="muted" style={{ textAlign: 'center', padding: '3rem' }}>Loading…</p></div>;
}

export function App() {
  return (
    <Routes>
      <Route path="/t/:code" element={<GuestPage />} />
      <Route path="/s/:token" element={<GuestPage />} />
      <Route path="/staff/login" element={<StaffLogin />} />

      <Route element={<StaffShell />}>
        <Route path="/staff" element={<StaffHome />} />
        <Route path="/kitchen" element={
          <RequireRole roles={['Barista', 'Staff', 'Manager']}>
            <Suspense fallback={<Loader />}>
              <KitchenPage />
            </Suspense>
          </RequireRole>
        } />
        <Route path="/floor" element={
          <RequireRole roles={['Staff', 'Manager']}>
            <Suspense fallback={<Loader />}>
              <FloorPage />
            </Suspense>
          </RequireRole>
        } />
        <Route path="/manager" element={
          <RequireRole roles={['Manager']}>
            <Suspense fallback={<Loader />}>
              <DashboardPage />
            </Suspense>
          </RequireRole>
        } />
        <Route path="/manager/menu" element={
          <RequireRole roles={['Manager']}>
            <Suspense fallback={<Loader />}>
              <MenuAdminPage />
            </Suspense>
          </RequireRole>
        } />
        <Route path="/manager/tables" element={
          <RequireRole roles={['Manager']}>
            <Suspense fallback={<Loader />}>
              <TablesAdminPage />
            </Suspense>
          </RequireRole>
        } />
        <Route path="/manager/users" element={
          <RequireRole roles={['Manager']}>
            <Suspense fallback={<Loader />}>
              <UsersAdminPage />
            </Suspense>
          </RequireRole>
        } />
        <Route path="/manager/audit" element={
          <RequireRole roles={['Manager']}>
            <Suspense fallback={<Loader />}>
              <AuditPage />
            </Suspense>
          </RequireRole>
        } />
        <Route path="/manager/qr" element={
          <RequireRole roles={['Manager']}>
            <Suspense fallback={<Loader />}>
              <ManagerQr />
            </Suspense>
          </RequireRole>
        } />
      </Route>

      <Route path="*" element={<Home />} />
    </Routes>
  );
}

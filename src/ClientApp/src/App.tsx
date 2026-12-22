import { Route, Routes } from 'react-router-dom';
import { GuestPage } from './pages/GuestPage';
import { Home } from './pages/Home';
import { ManagerQr } from './pages/ManagerQr';
import { StaffLogin } from './pages/StaffLogin';

export function App() {
  return (
    <Routes>
      <Route path="/t/:code" element={<GuestPage />} />
      <Route path="/staff/login" element={<StaffLogin />} />
      <Route path="/manager/qr" element={<ManagerQr />} />
      <Route path="*" element={<Home />} />
    </Routes>
  );
}

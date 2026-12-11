import { useSyncExternalStore } from "react";
import { Navigate, Outlet, Route, Routes, useLocation } from "react-router-dom";
import { businessId, getSession, subscribe } from "./auth";
import { BusinessPage } from "./pages/BusinessPage";
import { CalendarPage } from "./pages/CalendarPage";
import { CustomersPage } from "./pages/CustomersPage";
import { LoginPage, RegisterPage, VerifyPage } from "./pages/AuthPages";
import { ServicesPage } from "./pages/ServicesPage";
import { SetupPage } from "./pages/SetupPage";
import { TeamPage } from "./pages/TeamPage";
import { Shell } from "./shell/Shell";

function useSession() {
  return useSyncExternalStore(subscribe, getSession, getSession);
}

function RequireAuth() {
  const session = useSession();
  const location = useLocation();
  if (session.status === "loading") return <p className="auth">Checking your session…</p>;
  if (session.status !== "ready") return <Navigate to="/login" replace state={{ from: location.pathname }} />;
  return <Outlet />;
}

function RequireBusiness() {
  if (!businessId()) return <Navigate to="/setup" replace />;
  return <Outlet />;
}

export function App() {
  return (
    <Routes>
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/verify" element={<VerifyPage />} />
      <Route path="/login" element={<LoginPage />} />
      <Route element={<RequireAuth />}>
        <Route path="/setup" element={<SetupPage />} />
        <Route element={<RequireBusiness />}>
          <Route element={<Shell />}>
            <Route index element={<CalendarPage />} />
            <Route path="customers" element={<CustomersPage />} />
            <Route path="services" element={<ServicesPage />} />
            <Route path="team" element={<TeamPage />} />
            <Route path="business" element={<BusinessPage />} />
          </Route>
        </Route>
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}

import { NavLink, Outlet, useNavigate } from "react-router-dom";
import { logout } from "../auth";

export function Shell() {
  const navigate = useNavigate();
  return (
    <div className="shell">
      <nav className="nav">
        <div className="brand">Scheduly</div>
        <NavLink to="/" end>Calendar</NavLink>
        <NavLink to="/customers">Customers</NavLink>
        <NavLink to="/services">Services</NavLink>
        <NavLink to="/team">Team</NavLink>
        <NavLink to="/business">Business</NavLink>
        <button
          type="button"
          onClick={() => {
            void logout().then(() => navigate("/login"));
          }}
        >
          Sign out
        </button>
      </nav>
      <main className="main">
        <Outlet />
      </main>
    </div>
  );
}

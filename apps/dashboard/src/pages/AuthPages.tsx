import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { businessId, login, register, verifyEmail } from "../auth";

export function RegisterPage() {
  const navigate = useNavigate();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState(false);

  return (
    <form
      className="auth stack"
      onSubmit={(event) => {
        event.preventDefault();
        setPending(true);
        setError(null);
        void register(email, password)
          .then(() => navigate(`/verify?email=${encodeURIComponent(email)}`))
          .catch((reason: unknown) => setError(reason instanceof Error ? reason.message : "Registration failed."))
          .finally(() => setPending(false));
      }}
    >
      <h1>Create an owner account</h1>
      <p className="muted">Password needs 8 characters, with an uppercase letter, a lowercase letter, and a digit.</p>
      {error ? <p className="error">{error}</p> : null}
      <label>Email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required /></label>
      <label>Password<input type="password" value={password} onChange={(event) => setPassword(event.target.value)} required /></label>
      <button className="primary" type="submit" disabled={pending}>{pending ? "Creating…" : "Create account"}</button>
      <Link to="/login">I already have an account</Link>
    </form>
  );
}

export function VerifyPage() {
  const navigate = useNavigate();
  const params = new URLSearchParams(window.location.search);
  const [email, setEmail] = useState(params.get("email") ?? "");
  const [token, setToken] = useState("");
  const [error, setError] = useState<string | null>(null);

  return (
    <form
      className="auth stack"
      onSubmit={(event) => {
        event.preventDefault();
        setError(null);
        void verifyEmail(email, token)
          .then(() => navigate("/login"))
          .catch((reason: unknown) => setError(reason instanceof Error ? reason.message : "That token could not be used."));
      }}
    >
      <h1>Verify your email</h1>
      <p className="muted">Open Mailpit at http://localhost:8025, copy the single-use token from the message, and paste it here.</p>
      {error ? <p className="error">{error}</p> : null}
      <label>Email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required /></label>
      <label>Token<input value={token} onChange={(event) => setToken(event.target.value)} required /></label>
      <button className="primary" type="submit">Verify</button>
    </form>
  );
}

export function LoginPage() {
  const navigate = useNavigate();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);

  return (
    <form
      className="auth stack"
      onSubmit={(event) => {
        event.preventDefault();
        setError(null);
        void login(email, password)
          .then(() => navigate(businessId() ? "/" : "/setup"))
          .catch((reason: unknown) => setError(reason instanceof Error ? reason.message : "Sign-in failed."));
      }}
    >
      <h1>Sign in</h1>
      {error ? <p className="error">{error}</p> : null}
      <label>Email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required /></label>
      <label>Password<input type="password" value={password} onChange={(event) => setPassword(event.target.value)} required /></label>
      <button className="primary" type="submit">Sign in</button>
      <Link to="/register">Create an account</Link>
    </form>
  );
}

type SessionBody = { accessToken: string; expiresIn: number };

type SessionState = {
  status: "loading" | "anonymous" | "ready";
  accessToken: string | null;
};

let state: SessionState = { status: "loading", accessToken: null };
const listeners = new Set<() => void>();
let refreshing: Promise<boolean> | null = null;

function emit(next: SessionState) {
  state = next;
  listeners.forEach((listener) => listener());
}

export function getSession() {
  return state;
}

export function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function claims(token: string) {
  try {
    const part = token.split(".")[1] ?? "";
    const padded = part.replaceAll("-", "+").replaceAll("_", "/").padEnd(Math.ceil(part.length / 4) * 4, "=");
    return JSON.parse(atob(padded)) as { business_id?: string; role?: string; email?: string; sub?: string };
  } catch {
    return {};
  }
}

export function businessId() {
  return state.accessToken ? claims(state.accessToken).business_id ?? null : null;
}

function remember(body: SessionBody) {
  emit({ status: "ready", accessToken: body.accessToken });
}

async function problem(response: Response) {
  const raw = await response.text();
  try {
    const body = JSON.parse(raw) as { detail?: string };
    if (body.detail) return body.detail;
  } catch {
    if (raw) return raw;
  }
  return response.status === 409 ? "That time was just taken." : "Something went wrong. Try again.";
}

async function postSession(path: string, body: unknown, authorized = false) {
  const headers = new Headers({ "Content-Type": "application/json" });
  if (authorized && state.accessToken) headers.set("Authorization", `Bearer ${state.accessToken}`);
  const response = await fetch(path, { method: "POST", credentials: "include", headers, body: JSON.stringify(body) });
  if (!response.ok) throw new Error(await problem(response));
  remember((await response.json()) as SessionBody);
}

export function register(email: string, password: string) {
  return fetch("/api/identity/register", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ email, password }),
  }).then(async (response) => {
    if (!response.ok) throw new Error(await problem(response));
  });
}

export function verifyEmail(email: string, token: string) {
  return fetch("/api/identity/verify-email", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ email, token }),
  }).then(async (response) => {
    if (!response.ok) throw new Error(await problem(response));
  });
}

export function login(email: string, password: string) {
  return postSession("/api/identity/login", { email, password });
}

export function switchMembership() {
  return postSession("/api/identity/switch-membership", {}, true);
}

export async function logout() {
  await fetch("/api/identity/logout", {
    method: "POST",
    credentials: "include",
    headers: { "Content-Type": "application/json" },
    body: "{}",
  });
  emit({ status: "anonymous", accessToken: null });
}

export function refreshSession() {
  if (!refreshing) {
    refreshing = fetch("/api/identity/refresh", {
      method: "POST",
      credentials: "include",
      headers: { "Content-Type": "application/json" },
      body: "{}",
      signal: AbortSignal.timeout(8000),
    })
      .then(async (response) => {
        if (!response.ok) {
          emit({ status: "anonymous", accessToken: null });
          return false;
        }
        remember((await response.json()) as SessionBody);
        return true;
      })
      .catch(() => {
        emit({ status: "anonymous", accessToken: null });
        return false;
      })
      .finally(() => {
        refreshing = null;
      });
  }
  return refreshing;
}

export async function api(path: string, init: RequestInit = {}) {
  const response = await send(path, init);
  if (response.status !== 401) return response;
  const refreshed = await refreshSession();
  if (!refreshed) return response;
  return send(path, init);
}

async function send(path: string, init: RequestInit) {
  const headers = new Headers(init.headers);
  if (init.body && !headers.has("Content-Type")) headers.set("Content-Type", "application/json");
  if (state.accessToken) headers.set("Authorization", `Bearer ${state.accessToken}`);
  return fetch(path, { ...init, headers, credentials: "include" });
}

export async function readError(response: Response) {
  return problem(response);
}

export async function bootstrap() {
  await refreshSession();
}

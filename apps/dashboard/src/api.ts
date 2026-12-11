import { api, readError } from "./auth";

export class ApiError extends Error {
  constructor(message: string, readonly status: number) {
    super(message);
  }
}

async function send<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await api(path, init);
  if (!response.ok) throw new ApiError(await readError(response), response.status);
  if (response.status === 204) return undefined as T;
  return (await response.json()) as T;
}

export type Hours = { day: string; open: string; close: string };
export type Policy = {
  minimumNoticeMinutes: number;
  maximumAdvanceDays: number;
  slotGridMinutes: number;
  cancelCutoffHours: number;
  rescheduleCutoffHours: number;
  reminderLeadMinutes: number;
};
export type Business = {
  id: string;
  name: string;
  slug: string;
  description: string | null;
  contactEmail: string | null;
  contactPhone: string | null;
  logoUrl: string | null;
  coverUrl: string | null;
  status: string;
  timeZoneId: string;
  address: { line1: string; line2: string | null; city: string; region: string | null; postalCode: string | null; country: string };
  policy: Policy;
  hours: Hours[];
};
export type Service = {
  id: string;
  name: string;
  description: string | null;
  durationMode: string;
  durationMinutes: number | null;
  minMinutes: number | null;
  maxMinutes: number | null;
  stepMinutes: number | null;
  bufferBeforeMinutes: number;
  bufferAfterMinutes: number;
  priceMode: string;
  amountMinor: number;
  currency: string;
  active: boolean;
  employeeIds: string[];
};
export type Interval = { day: string; startsAt: string; endsAt: string };
export type Employee = {
  id: string;
  name: string;
  email: string;
  status: string;
  active: boolean;
  bookOnBehalf: boolean;
  manageOwnSchedule: boolean;
  hours: Interval[];
  breaks: Interval[];
};
export type Appointment = {
  id: string;
  employeeId: string;
  employeeName: string;
  serviceId: string;
  serviceName: string;
  status: string;
  customerName: string;
  customerEmail: string;
  customerPhone: string | null;
  visitStart: string;
  visitEnd: string;
  durationMinutes: number;
  amountMinor: number;
  currency: string;
  timeZoneId: string;
};
export type Slot = { start: string; localStart: string; employeeId: string; durationMinutes: number };

export const getBusiness = () => send<Business>("/api/businesses/current");
export const saveBusiness = (body: unknown) => send<Business>("/api/businesses/current", { method: "PUT", body: JSON.stringify(body) });
export const createBusiness = (body: unknown) => send<Business>("/api/businesses", { method: "POST", body: JSON.stringify(body) });
export const saveHours = (hours: Hours[]) => send<Business>("/api/businesses/current/hours", { method: "PUT", body: JSON.stringify({ hours }) });
export const savePolicy = (policy: Policy) => send<Business>("/api/businesses/current/policies", { method: "PUT", body: JSON.stringify(policy) });
export const listServices = () => send<Service[]>("/api/services");
export const createService = (body: unknown) => send<Service>("/api/services", { method: "POST", body: JSON.stringify(body) });
export const assignEmployee = (serviceId: string, employeeId: string) =>
  send<Service>(`/api/services/${serviceId}/assignments`, { method: "POST", body: JSON.stringify({ employeeId }) });
export const unassignEmployee = (serviceId: string, employeeId: string) =>
  send<void>(`/api/services/${serviceId}/assignments/${employeeId}`, { method: "DELETE" });
export const listEmployees = () => send<Employee[]>("/api/employees");
export const inviteEmployee = (body: unknown) => send<Employee>("/api/employees", { method: "POST", body: JSON.stringify(body) });
export const saveSchedule = (id: string, body: unknown) => send<Employee>(`/api/employees/${id}/schedule`, { method: "PUT", body: JSON.stringify(body) });

export function listAppointments(params: URLSearchParams) {
  return send<Appointment[]>(`/api/appointments?${params}`);
}

export function createAppointment(idempotencyKey: string, body: unknown) {
  return send<Appointment>("/api/appointments", {
    method: "POST",
    headers: { "Idempotency-Key": idempotencyKey },
    body: JSON.stringify(body),
  });
}

export const cancelAppointment = (id: string) => send<Appointment>(`/api/appointments/${id}/cancel`, { method: "POST" });
export const setStatus = (id: string, status: string) =>
  send<Appointment>(`/api/appointments/${id}/status`, { method: "POST", body: JSON.stringify({ status }) });
export const rescheduleAppointment = (id: string, body: unknown) =>
  send<Appointment>(`/api/appointments/${id}/reschedule`, { method: "POST", body: JSON.stringify(body) });

export function getAvailability(serviceId: string, date: string, employeeId: string, durationMinutes?: number) {
  const params = new URLSearchParams({ serviceId, date, employeeId });
  if (durationMinutes) params.set("durationMinutes", String(durationMinutes));
  return send<{ slots: Slot[] }>(`/api/availability?${params}`);
}

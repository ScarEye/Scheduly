export type Policy = {
  minimumNoticeMinutes: number;
  maximumAdvanceDays: number;
  slotGridMinutes: number;
  cancelCutoffHours: number;
  rescheduleCutoffHours: number;
  reminderLeadMinutes: number;
};

export type PublicBusiness = {
  businessId: string;
  slug: string;
  acceptsBookings: boolean;
  name: string;
  status: string;
  timeZoneId: string;
  description: string | null;
  policy: Policy;
  logoUrl?: string | null;
  coverUrl?: string | null;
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
  priceMode: string;
  amountMinor: number;
  currency: string;
  employeeIds: string[];
};

export type StaffMember = { id: string; name: string };

export type Slot = {
  start: string;
  end: string;
  employeeId: string;
  employeeIds: string[];
  localStart: string;
  durationMinutes: number;
};

export type Availability = {
  date: string;
  timeZoneId: string;
  durationMinutes: number;
  slots: Slot[];
};

export type Appointment = {
  id: string;
  businessId: string;
  employeeId: string;
  employeeName: string;
  serviceId: string;
  serviceName: string;
  status: string;
  customerName: string;
  visitStart: string;
  visitEnd: string;
  durationMinutes: number;
  amountMinor: number;
  currency: string;
  cancelCutoffHours: number;
  rescheduleCutoffHours: number;
  timeZoneId: string;
  managementToken?: string | null;
};

export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
  }
}

export async function problemText(response: Response): Promise<string> {
  const raw = await response.text();
  if (!raw) {
    return response.status === 409 ? "That time was just taken." : "Something went wrong. Try again.";
  }

  try {
    const body = JSON.parse(raw) as { detail?: string; title?: string };
    if (body.detail) return body.detail;
    if (response.status === 409) return "That time was just taken.";
    if (body.title) return body.title.replaceAll("_", " ");
  } catch {
    return raw;
  }

  return "Something went wrong. Try again.";
}

async function send<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, init);
  if (!response.ok) {
    throw new ApiError(await problemText(response), response.status);
  }

  if (response.status === 204) return undefined as T;
  return (await response.json()) as T;
}

export function getBusiness(slug: string) {
  return send<PublicBusiness>(`/api/public/businesses/${encodeURIComponent(slug)}`);
}

export function getServices(slug: string) {
  return send<Service[]>(`/api/public/businesses/${encodeURIComponent(slug)}/services`);
}

export function getEmployees(slug: string) {
  return send<StaffMember[]>(`/api/public/businesses/${encodeURIComponent(slug)}/employees`);
}

export function getAvailability(slug: string, serviceId: string, date: string, employeeId: string | null, durationMinutes: number) {
  const params = new URLSearchParams({ serviceId, date, durationMinutes: String(durationMinutes) });
  if (employeeId) params.set("employeeId", employeeId);
  return send<Availability>(`/api/public/businesses/${encodeURIComponent(slug)}/availability?${params}`);
}

export function createAppointment(slug: string, idempotencyKey: string, body: Record<string, unknown>) {
  return send<Appointment>(`/api/public/businesses/${encodeURIComponent(slug)}/appointments`, {
    method: "POST",
    headers: { "Content-Type": "application/json", "Idempotency-Key": idempotencyKey },
    body: JSON.stringify(body),
  });
}

export function getAppointment(token: string) {
  return send<Appointment>(`/api/public/appointments/${encodeURIComponent(token)}`);
}

export function cancelAppointment(token: string) {
  return send<Appointment>(`/api/public/appointments/${encodeURIComponent(token)}/cancel`, { method: "POST" });
}

export function rescheduleAppointment(token: string, start: string) {
  return send<Appointment>(`/api/public/appointments/${encodeURIComponent(token)}/reschedule`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ start }),
  });
}

export function manageAvailability(token: string, date: string) {
  return send<Availability>(`/api/public/appointments/${encodeURIComponent(token)}/availability?date=${date}`);
}

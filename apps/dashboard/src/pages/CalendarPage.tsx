import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import {
  ApiError,
  cancelAppointment,
  createAppointment,
  getAvailability,
  getBusiness,
  listAppointments,
  listEmployees,
  listServices,
  rescheduleAppointment,
  setStatus,
  type Appointment,
} from "../api";
import { addDays, dayKey, todayIso, when } from "../format";

export function CalendarPage() {
  const queryClient = useQueryClient();
  const business = useQuery({ queryKey: ["business"], queryFn: getBusiness });
  const services = useQuery({ queryKey: ["services"], queryFn: listServices });
  const employees = useQuery({ queryKey: ["employees"], queryFn: listEmployees });
  const [view, setView] = useState<"day" | "week">("day");
  const [date, setDate] = useState(todayIso);
  const [employeeFilter, setEmployeeFilter] = useState("");
  const [serviceFilter, setServiceFilter] = useState("");
  const [selected, setSelected] = useState<Appointment | null>(null);
  const [error, setError] = useState<string | null>(null);

  const params = new URLSearchParams({ view, date });
  if (employeeFilter) params.set("employeeId", employeeFilter);
  if (serviceFilter) params.set("serviceId", serviceFilter);
  const appointments = useQuery({
    queryKey: ["appointments", view, date, employeeFilter, serviceFilter],
    queryFn: () => listAppointments(params),
  });

  const days = useMemo(() => {
    const count = view === "week" ? 7 : 1;
    return Array.from({ length: count }, (_, index) => addDays(date, index));
  }, [date, view]);

  const zone = business.data?.timeZoneId ?? "UTC";

  function refresh() {
    return queryClient.invalidateQueries({ queryKey: ["appointments"] });
  }

  function fail(reason: unknown) {
    setError(reason instanceof ApiError ? reason.message : "That change could not be saved.");
  }

  const status = useMutation({
    mutationFn: ({ id, next }: { id: string; next: string }) => (next === "cancelled" ? cancelAppointment(id) : setStatus(id, next)),
    onSuccess: async () => {
      setError(null);
      setSelected(null);
      await refresh();
    },
    onError: fail,
  });

  return (
    <div className="stack">
      <header>
        <h1>Calendar</h1>
        <p className="muted">Times use {zone}. A shown slot is not held until you save the appointment.</p>
      </header>
      <div className="actions">
        <button className="quiet" type="button" onClick={() => setView("day")}>Day</button>
        <button className="quiet" type="button" onClick={() => setView("week")}>Week</button>
        <input type="date" value={date} onChange={(event) => setDate(event.target.value)} />
        <select value={employeeFilter} onChange={(event) => setEmployeeFilter(event.target.value)}>
          <option value="">All employees</option>
          {(employees.data ?? []).map((person) => <option key={person.id} value={person.id}>{person.name}</option>)}
        </select>
        <select value={serviceFilter} onChange={(event) => setServiceFilter(event.target.value)}>
          <option value="">All services</option>
          {(services.data ?? []).map((service) => <option key={service.id} value={service.id}>{service.name}</option>)}
        </select>
      </div>
      {error ? <p className="error">{error}</p> : null}
      {appointments.isLoading ? <p>Loading the calendar…</p> : null}
      {appointments.isError ? <p className="error">{appointments.error instanceof ApiError ? appointments.error.message : "The calendar could not be loaded."}</p> : null}
      <div className={view === "week" ? "week" : "stack"}>
        {days.map((day) => (
          <section key={day} className="day">
            <strong>{day}</strong>
            {(appointments.data ?? [])
              .filter((item) => dayKey(item.visitStart, item.timeZoneId || zone) === day)
              .map((item) => (
                <button key={item.id} className="visit" type="button" onClick={() => setSelected(item)}>
                  {when(item.visitStart, item.timeZoneId || zone)} · {item.customerName}
                  <br />
                  <span className="muted">{item.serviceName} · {item.employeeName} · {item.status.replaceAll("_", " ")}</span>
                </button>
              ))}
          </section>
        ))}
      </div>
      {selected ? (
        <article className="card stack">
          <h2>{selected.customerName}</h2>
          <p>{selected.serviceName} with {selected.employeeName}</p>
          <p>{when(selected.visitStart, selected.timeZoneId || zone)}</p>
          <p className="muted">{selected.customerEmail}{selected.customerPhone ? ` · ${selected.customerPhone}` : ""}</p>
          {selected.status === "confirmed" ? (
            <div className="actions">
              <button className="primary" type="button" onClick={() => status.mutate({ id: selected.id, next: "completed" })}>Complete</button>
              <button className="quiet" type="button" onClick={() => status.mutate({ id: selected.id, next: "no_show" })}>No-show</button>
              <button className="danger" type="button" onClick={() => status.mutate({ id: selected.id, next: "cancelled" })}>Cancel</button>
            </div>
          ) : null}
          <MoveForm appointment={selected} onDone={() => { setSelected(null); void refresh(); }} onError={fail} />
          <button className="quiet" type="button" onClick={() => setSelected(null)}>Close</button>
        </article>
      ) : null}
      <CreateForm
        services={services.data ?? []}
        employees={employees.data ?? []}
        onDone={() => { setError(null); void refresh(); }}
        onError={fail}
      />
    </div>
  );
}

function CreateForm({
  services,
  employees,
  onDone,
  onError,
}: {
  services: { id: string; name: string; durationMode: string; minMinutes: number | null; maxMinutes: number | null; stepMinutes: number | null }[];
  employees: { id: string; name: string }[];
  onDone: () => void;
  onError: (reason: unknown) => void;
}) {
  const [serviceId, setServiceId] = useState("");
  const [employeeId, setEmployeeId] = useState("");
  const [date, setDate] = useState(todayIso);
  const [duration, setDuration] = useState("");
  const [override, setOverride] = useState(false);
  const [reason, setReason] = useState("");
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const service = services.find((item) => item.id === serviceId);
  const slots = useQuery({
    queryKey: ["staff-slots", serviceId, employeeId, date, duration],
    queryFn: () => getAvailability(serviceId, date, employeeId, duration ? Number(duration) : undefined),
    enabled: Boolean(serviceId && employeeId && date),
  });

  const create = useMutation({
    mutationFn: (start: string) => {
      const body: Record<string, unknown> = {
        serviceId,
        employeeId,
        start,
        customerName: name.trim(),
        customerEmail: email.trim(),
        customerPhone: phone.trim() || null,
      };
      if (duration) body.durationMinutes = Number(duration);
      if (override) body.overrideReason = reason.trim();
      return createAppointment(crypto.randomUUID(), body);
    },
    onSuccess: onDone,
    onError,
  });

  return (
    <form className="card stack" onSubmit={(event) => event.preventDefault()}>
      <h2>Book for a customer</h2>
      <label>Service
        <select value={serviceId} onChange={(event) => setServiceId(event.target.value)}>
          <option value="">Choose</option>
          {services.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
        </select>
      </label>
      <label>Employee
        <select value={employeeId} onChange={(event) => setEmployeeId(event.target.value)}>
          <option value="">Choose</option>
          {employees.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
        </select>
      </label>
      <label>Date<input type="date" value={date} onChange={(event) => setDate(event.target.value)} /></label>
      <label>Duration minutes
        <input value={duration} onChange={(event) => setDuration(event.target.value)} placeholder={service?.durationMode === "Flexible" ? `${service.minMinutes}–${service.maxMinutes}` : "Service default"} />
      </label>
      <label><span><input type="checkbox" checked={override} onChange={(event) => setOverride(event.target.checked)} /> Override duration</span></label>
      {override ? <label>Reason<input value={reason} onChange={(event) => setReason(event.target.value)} /></label> : null}
      <label>Customer name<input value={name} onChange={(event) => setName(event.target.value)} /></label>
      <label>Customer email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} /></label>
      <label>Phone<input value={phone} onChange={(event) => setPhone(event.target.value)} /></label>
      {slots.isLoading ? <p>Loading open times…</p> : null}
      {slots.isSuccess && slots.data.slots.length === 0 ? <p>No open times on this date.</p> : null}
      <div className="actions">
        {(slots.data?.slots ?? []).map((slot) => (
          <button
            key={slot.start}
            className="quiet"
            type="button"
            disabled={!name.trim() || !email.trim() || (override && !reason.trim()) || create.isPending}
            onClick={() => create.mutate(slot.start)}
          >
            {slot.localStart.slice(0, 5)}
          </button>
        ))}
      </div>
    </form>
  );
}

function MoveForm({ appointment, onDone, onError }: { appointment: Appointment; onDone: () => void; onError: (reason: unknown) => void }) {
  const [date, setDate] = useState(appointment.visitStart.slice(0, 10));
  const [duration, setDuration] = useState("");
  const [reason, setReason] = useState("");
  const slots = useQuery({
    queryKey: ["move-slots", appointment.id, date, duration],
    queryFn: () => getAvailability(appointment.serviceId, date, appointment.employeeId, duration ? Number(duration) : appointment.durationMinutes),
  });
  const move = useMutation({
    mutationFn: (start: string) => rescheduleAppointment(appointment.id, {
      start,
      durationMinutes: duration ? Number(duration) : null,
      overrideReason: reason.trim() || null,
    }),
    onSuccess: onDone,
    onError,
  });

  return (
    <div className="stack">
      <h3>Move or override the length</h3>
      <label>Date<input type="date" value={date} onChange={(event) => setDate(event.target.value)} /></label>
      <label>New duration<input value={duration} onChange={(event) => setDuration(event.target.value)} placeholder={String(appointment.durationMinutes)} /></label>
      <label>Reason, required when the length or price changes<input value={reason} onChange={(event) => setReason(event.target.value)} /></label>
      <div className="actions">
        {(slots.data?.slots ?? []).slice(0, 12).map((slot) => (
          <button key={slot.start} className="quiet" type="button" onClick={() => move.mutate(slot.start)}>{slot.localStart.slice(0, 5)}</button>
        ))}
      </div>
    </div>
  );
}

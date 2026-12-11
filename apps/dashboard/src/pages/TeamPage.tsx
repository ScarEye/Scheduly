import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, inviteEmployee, listEmployees, saveSchedule, type Employee } from "../api";
import { clock, weekDays } from "../format";

export function TeamPage() {
  const queryClient = useQueryClient();
  const employees = useQuery({ queryKey: ["employees"], queryFn: listEmployees });
  const [error, setError] = useState<string | null>(null);
  const [email, setEmail] = useState("");
  const [name, setName] = useState("");
  const [selected, setSelected] = useState<string | null>(null);

  const invite = useMutation({
    mutationFn: () => inviteEmployee({ email, name, bookOnBehalf: false, manageOwnSchedule: true }),
    onSuccess: async () => {
      setError(null);
      setEmail("");
      setName("");
      await queryClient.invalidateQueries({ queryKey: ["employees"] });
    },
    onError: (reason) => setError(reason instanceof ApiError ? reason.message : "The invitation could not be sent."),
  });

  const person = (employees.data ?? []).find((item) => item.id === selected) ?? null;

  return (
    <div className="stack">
      <h1>Team</h1>
      <p className="muted">Invitations arrive in Mailpit at http://localhost:8025. The employee accepts from that message before they can sign in.</p>
      {error ? <p className="error">{error}</p> : null}
      {(employees.data ?? []).map((item) => (
        <button key={item.id} className="card" type="button" onClick={() => setSelected(item.id)}>
          <strong>{item.name}</strong>
          <span className="muted"> · {item.email} · {item.status}</span>
        </button>
      ))}
      {person ? <ScheduleEditor employee={person} onSaved={() => queryClient.invalidateQueries({ queryKey: ["employees"] })} onError={setError} /> : null}
      <form className="card stack" onSubmit={(event) => { event.preventDefault(); invite.mutate(); }}>
        <h2>Invite</h2>
        <label>Name<input value={name} onChange={(event) => setName(event.target.value)} required /></label>
        <label>Email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required /></label>
        <button className="primary" type="submit" disabled={invite.isPending}>Send invite</button>
      </form>
    </div>
  );
}

function ScheduleEditor({ employee, onSaved, onError }: { employee: Employee; onSaved: () => Promise<void>; onError: (message: string) => void }) {
  const [hours, setHours] = useState(() => weekDays.map((day) => {
    const existing = employee.hours.find((item) => item.day === day);
    return { day, on: Boolean(existing), startsAt: clock(existing?.startsAt ?? "09:00:00"), endsAt: clock(existing?.endsAt ?? "17:00:00") };
  }));
  const [lunch, setLunch] = useState(employee.breaks.length > 0);

  const save = useMutation({
    mutationFn: () => saveSchedule(employee.id, {
      hours: hours.filter((item) => item.on).map((item) => ({ day: item.day, startsAt: `${item.startsAt}:00`, endsAt: `${item.endsAt}:00` })),
      breaks: lunch ? hours.filter((item) => item.on).map((item) => ({ day: item.day, startsAt: "12:00:00", endsAt: "12:30:00" })) : [],
      holidays: [],
    }),
    onSuccess: () => onSaved(),
    onError: (reason) => onError(reason instanceof ApiError ? reason.message : "The schedule could not be saved."),
  });

  return (
    <form className="card stack" onSubmit={(event) => { event.preventDefault(); save.mutate(); }}>
      <h2>{employee.name}&apos;s week</h2>
      {hours.map((item, index) => (
        <label key={item.day}>
          <span>
            <input
              type="checkbox"
              checked={item.on}
              onChange={(event) => setHours((current) => current.map((row, rowIndex) => rowIndex === index ? { ...row, on: event.target.checked } : row))}
            /> {item.day}
          </span>
          <input value={item.startsAt} onChange={(event) => setHours((current) => current.map((row, rowIndex) => rowIndex === index ? { ...row, startsAt: event.target.value } : row))} />
          <input value={item.endsAt} onChange={(event) => setHours((current) => current.map((row, rowIndex) => rowIndex === index ? { ...row, endsAt: event.target.value } : row))} />
        </label>
      ))}
      <label><span><input type="checkbox" checked={lunch} onChange={(event) => setLunch(event.target.checked)} /> 12:00–12:30 break</span></label>
      <button className="primary" type="submit" disabled={save.isPending}>Save schedule</button>
    </form>
  );
}

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, assignEmployee, createService, listEmployees, listServices, unassignEmployee } from "../api";
import { money } from "../format";

export function ServicesPage() {
  const queryClient = useQueryClient();
  const services = useQuery({ queryKey: ["services"], queryFn: listServices });
  const employees = useQuery({ queryKey: ["employees"], queryFn: listEmployees });
  const [error, setError] = useState<string | null>(null);
  const [form, setForm] = useState({
    name: "",
    description: "",
    durationMode: "Fixed",
    durationMinutes: "30",
    minMinutes: "45",
    maxMinutes: "120",
    stepMinutes: "15",
    priceMode: "Fixed",
    price: "25",
    currency: "SEK",
    bufferBefore: "0",
    bufferAfter: "0",
  });

  const create = useMutation({
    mutationFn: () => createService({
      name: form.name,
      description: form.description || null,
      durationMode: form.durationMode,
      durationMinutes: form.durationMode === "Fixed" ? Number(form.durationMinutes) : null,
      minMinutes: form.durationMode === "Flexible" ? Number(form.minMinutes) : null,
      maxMinutes: form.durationMode === "Flexible" ? Number(form.maxMinutes) : null,
      stepMinutes: form.durationMode === "Flexible" ? Number(form.stepMinutes) : null,
      bufferBeforeMinutes: Number(form.bufferBefore),
      bufferAfterMinutes: Number(form.bufferAfter),
      priceMode: form.priceMode,
      amountMinor: Math.round(Number(form.price) * 100),
      currency: form.currency,
      active: true,
    }),
    onSuccess: async () => {
      setError(null);
      await queryClient.invalidateQueries({ queryKey: ["services"] });
    },
    onError: (reason) => setError(reason instanceof ApiError ? reason.message : "The service could not be saved."),
  });

  const assign = useMutation({
    mutationFn: async ({ serviceId, employeeId, on }: { serviceId: string; employeeId: string; on: boolean }) => {
      if (on) await assignEmployee(serviceId, employeeId);
      else await unassignEmployee(serviceId, employeeId);
    },
    onSuccess: async () => queryClient.invalidateQueries({ queryKey: ["services"] }),
    onError: (reason) => setError(reason instanceof ApiError ? reason.message : "The assignment could not be saved."),
  });

  function set<K extends keyof typeof form>(key: K, value: string) {
    setForm((current) => ({ ...current, [key]: value }));
  }

  return (
    <div className="stack">
      <h1>Services</h1>
      {error ? <p className="error">{error}</p> : null}
      {(services.data ?? []).map((service) => (
        <article key={service.id} className="card">
          <strong>{service.name}</strong>
          <p className="muted">
            {service.durationMode === "Flexible" ? `${service.minMinutes}–${service.maxMinutes} min` : `${service.durationMinutes} min`}
            {" · "}
            {service.priceMode === "PerStep" ? `${money(service.amountMinor, service.currency)} per step` : money(service.amountMinor, service.currency)}
          </p>
          <div className="actions">
            {(employees.data ?? []).map((person) => {
              const on = service.employeeIds.includes(person.id);
              return (
                <button key={person.id} className="quiet" type="button" onClick={() => assign.mutate({ serviceId: service.id, employeeId: person.id, on: !on })}>
                  {on ? "Remove" : "Assign"} {person.name}
                </button>
              );
            })}
          </div>
        </article>
      ))}
      <form className="card stack" onSubmit={(event) => { event.preventDefault(); create.mutate(); }}>
        <h2>New service</h2>
        <label>Name<input value={form.name} onChange={(event) => set("name", event.target.value)} required /></label>
        <label>Description<textarea value={form.description} onChange={(event) => set("description", event.target.value)} /></label>
        <label>Length
          <select value={form.durationMode} onChange={(event) => set("durationMode", event.target.value)}>
            <option value="Fixed">Fixed</option>
            <option value="Flexible">Flexible</option>
          </select>
        </label>
        {form.durationMode === "Fixed" ? <label>Minutes<input value={form.durationMinutes} onChange={(event) => set("durationMinutes", event.target.value)} /></label> : (
          <>
            <label>Minimum<input value={form.minMinutes} onChange={(event) => set("minMinutes", event.target.value)} /></label>
            <label>Maximum<input value={form.maxMinutes} onChange={(event) => set("maxMinutes", event.target.value)} /></label>
            <label>Step<input value={form.stepMinutes} onChange={(event) => set("stepMinutes", event.target.value)} /></label>
          </>
        )}
        <label>Price
          <select value={form.priceMode} onChange={(event) => set("priceMode", event.target.value)}>
            <option value="Fixed">Fixed</option>
            <option value="PerStep">Per step</option>
          </select>
        </label>
        <label>Amount<input value={form.price} onChange={(event) => set("price", event.target.value)} /></label>
        <label>Currency<input value={form.currency} onChange={(event) => set("currency", event.target.value)} /></label>
        <label>Buffer before<input value={form.bufferBefore} onChange={(event) => set("bufferBefore", event.target.value)} /></label>
        <label>Buffer after<input value={form.bufferAfter} onChange={(event) => set("bufferAfter", event.target.value)} /></label>
        <button className="primary" type="submit" disabled={create.isPending}>Save service</button>
      </form>
    </div>
  );
}

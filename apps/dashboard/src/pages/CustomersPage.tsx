import { useQuery } from "@tanstack/react-query";
import { ApiError, listAppointments } from "../api";
import { when } from "../format";

export function CustomersPage() {
  const from = "2020-01-01T00:00:00Z";
  const to = "2035-01-01T00:00:00Z";
  const appointments = useQuery({
    queryKey: ["customers"],
    queryFn: () => listAppointments(new URLSearchParams({ from, to })),
  });

  if (appointments.isLoading) return <p>Loading customers…</p>;
  if (appointments.isError) {
    return <p className="error">{appointments.error instanceof ApiError ? appointments.error.message : "Customers could not be loaded."}</p>;
  }

  const byEmail = new Map<string, { name: string; email: string; phone: string | null; lastVisit: string; timeZoneId: string }>();
  for (const visit of appointments.data ?? []) {
    const key = visit.customerEmail.toLowerCase();
    const current = byEmail.get(key);
    if (!current || visit.visitStart > current.lastVisit) {
      byEmail.set(key, {
        name: visit.customerName,
        email: visit.customerEmail,
        phone: visit.customerPhone,
        lastVisit: visit.visitStart,
        timeZoneId: visit.timeZoneId,
      });
    }
  }

  const customers = [...byEmail.values()].sort((left, right) => right.lastVisit.localeCompare(left.lastVisit));

  return (
    <div className="stack">
      <h1>Customers</h1>
      <p className="muted">This list is built from appointments. It is not a separate customer record.</p>
      {customers.length === 0 ? <p>No customers yet.</p> : null}
      {customers.map((customer) => (
        <article key={customer.email} className="card">
          <strong>{customer.name}</strong>
          <p>{customer.email}{customer.phone ? ` · ${customer.phone}` : ""}</p>
          <p className="muted">Last visit {when(customer.lastVisit, customer.timeZoneId)}</p>
        </article>
      ))}
    </div>
  );
}

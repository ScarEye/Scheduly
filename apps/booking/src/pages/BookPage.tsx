import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { ApiError, createAppointment, getAvailability, getBusiness, getEmployees, getServices, type Service, type Slot } from "../api";
import { durationLabel, lengths, money, quote, todayIso } from "../format";
import styles from "./BookPage.module.css";

type Step = "service" | "length" | "employee" | "time" | "details" | "done";

export function BookPage() {
  const { slug = "" } = useParams();
  const queryClient = useQueryClient();
  const business = useQuery({ queryKey: ["business", slug], queryFn: () => getBusiness(slug) });
  const services = useQuery({ queryKey: ["services", slug], queryFn: () => getServices(slug), enabled: business.isSuccess });
  const employees = useQuery({ queryKey: ["employees", slug], queryFn: () => getEmployees(slug), enabled: business.isSuccess });

  const [step, setStep] = useState<Step>("service");
  const [service, setService] = useState<Service | null>(null);
  const [duration, setDuration] = useState<number | null>(null);
  const [employeeId, setEmployeeId] = useState<string | "any" | null>(null);
  const [date, setDate] = useState(todayIso);
  const [slot, setSlot] = useState<Slot | null>(null);
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());
  const [error, setError] = useState<string | null>(null);
  const [token, setToken] = useState<string | null>(null);

  const options = service ? lengths(service) : [];
  const chosenDuration = duration ?? options[0] ?? 0;
  const staff = useMemo(() => {
    const people = employees.data ?? [];
    if (!service) return people;
    const allowed = new Set(service.employeeIds);
    return people.filter((person) => allowed.has(person.id));
  }, [employees.data, service]);

  const slots = useQuery({
    queryKey: ["slots", slug, service?.id, date, employeeId, chosenDuration],
    queryFn: () => getAvailability(slug, service!.id, date, employeeId === "any" ? null : employeeId, chosenDuration),
    enabled: step === "time" && !!service && employeeId !== null && chosenDuration > 0,
  });

  const book = useMutation({
    mutationFn: () => {
      if (!service || !slot) throw new Error("Choose a time first.");
      const body: Record<string, unknown> = {
        serviceId: service.id,
        start: slot.start,
        customerName: name.trim(),
        customerEmail: email.trim(),
        customerPhone: phone.trim() || null,
      };
      if (service.durationMode === "Flexible") body.durationMinutes = chosenDuration;
      if (employeeId && employeeId !== "any") body.employeeId = employeeId;
      return createAppointment(slug, idempotencyKey, body);
    },
    onSuccess: (appointment) => {
      setToken(appointment.managementToken ?? null);
      setError(null);
      setStep("done");
    },
    onError: (reason) => {
      const message = reason instanceof ApiError ? reason.message : "Something went wrong. Try again.";
      setError(message);
      if (reason instanceof ApiError && reason.status === 409) {
        setIdempotencyKey(crypto.randomUUID());
        setSlot(null);
        setStep("time");
        void queryClient.invalidateQueries({ queryKey: ["slots", slug] });
      }
    },
  });

  if (business.isLoading || services.isLoading || employees.isLoading) {
    return <main className={styles.page}><p>Loading the page…</p></main>;
  }

  if (business.isError || services.isError) {
    const message = business.error instanceof ApiError ? business.error.message : "This booking page could not be loaded.";
    return <main className={styles.page}><p className={styles.error}>{message}</p></main>;
  }

  const profile = business.data!;
  const price = service ? quote(service, chosenDuration) : 0;

  function pickService(next: Service) {
    setService(next);
    setDuration(lengths(next)[0] ?? null);
    setEmployeeId(null);
    setSlot(null);
    setError(null);
    setStep(next.durationMode === "Flexible" ? "length" : "employee");
  }

  return (
    <main className={styles.page}>
      <header className={styles.hero}>
        <p className={styles.kicker}>Book</p>
        <h1>{profile.name}</h1>
        {profile.description ? <p className={styles.lede}>{profile.description}</p> : null}
        <p className={styles.note}>Times are shown in {profile.timeZoneId}.</p>
      </header>

      {error ? <p className={styles.error}>{error}</p> : null}

      {step === "service" ? (
        <section>
          {(services.data ?? []).length === 0 ? <p>This business has no bookable services yet.</p> : null}
          {(services.data ?? []).map((item) => (
            <button key={item.id} className={styles.choice} type="button" onClick={() => pickService(item)}>
              <strong>{item.name}</strong>
              <span className={styles.meta}>{durationLabel(item)} · {item.priceMode === "PerStep" ? `${money(item.amountMinor, item.currency)} per step` : money(item.amountMinor, item.currency)}</span>
            </button>
          ))}
        </section>
      ) : null}

      {step === "length" && service ? (
        <section>
          <h2>How long?</h2>
          <div className={styles.grid}>
            {options.map((minutes) => (
              <button key={minutes} className={styles.slot} type="button" onClick={() => { setDuration(minutes); setStep("employee"); }}>
                <strong>{minutes} min</strong>
                <span className={styles.meta}>{money(quote(service, minutes), service.currency)}</span>
              </button>
            ))}
          </div>
          <button className={styles.quiet} type="button" onClick={() => setStep("service")}>Back</button>
        </section>
      ) : null}

      {step === "employee" && service ? (
        <section>
          <h2>Who should you see?</h2>
          {staff.length === 0 ? <p>No one is available for this service yet.</p> : (
            <>
              <button className={styles.choice} type="button" onClick={() => { setEmployeeId("any"); setStep("time"); }}>
                <strong>Any available</strong>
                <span className={styles.meta}>The first open person for that time</span>
              </button>
              {staff.map((person) => (
                <button key={person.id} className={styles.choice} type="button" onClick={() => { setEmployeeId(person.id); setStep("time"); }}>
                  <strong>{person.name}</strong>
                </button>
              ))}
            </>
          )}
          <button className={styles.quiet} type="button" onClick={() => setStep(service.durationMode === "Flexible" ? "length" : "service")}>Back</button>
        </section>
      ) : null}

      {step === "time" && service ? (
        <section>
          <h2>Pick a time</h2>
          <p className={styles.note}>{money(price, service.currency)} · {chosenDuration} min · {profile.timeZoneId}</p>
          <label>
            <span>Date</span>
            <input type="date" value={date} onChange={(event) => { setDate(event.target.value); setSlot(null); }} />
          </label>
          {slots.isLoading ? <p>Loading open times…</p> : null}
          {slots.isError ? <p className={styles.error}>{slots.error instanceof ApiError ? slots.error.message : "Times could not be loaded."}</p> : null}
          {slots.isSuccess && slots.data.slots.length === 0 ? <p>No open times on this date.</p> : null}
          <div className={styles.grid}>
            {(slots.data?.slots ?? []).map((item) => (
              <button key={`${item.start}-${item.employeeId}`} className={styles.slot} type="button" onClick={() => { setSlot(item); setError(null); setStep("details"); }}>
                <strong>{item.localStart.slice(0, 5)}</strong>
              </button>
            ))}
          </div>
          <button className={styles.quiet} type="button" onClick={() => setStep("employee")}>Back</button>
        </section>
      ) : null}

      {step === "details" && service && slot ? (
        <section>
          <h2>Your details</h2>
          <p className={styles.note}>{service.name} · {slot.localStart.slice(0, 5)} · {money(price, service.currency)}</p>
          <p className={styles.policy}>
            You can cancel until {profile.policy.cancelCutoffHours} hours before the visit and reschedule until {profile.policy.rescheduleCutoffHours} hours before.
            Bookings need {profile.policy.minimumNoticeMinutes} minutes of notice.
          </p>
          <label>
            <span>Name</span>
            <input value={name} onChange={(event) => setName(event.target.value)} autoComplete="name" />
          </label>
          <label>
            <span>Email</span>
            <input value={email} onChange={(event) => setEmail(event.target.value)} type="email" autoComplete="email" />
          </label>
          <label>
            <span>Phone (optional)</span>
            <input value={phone} onChange={(event) => setPhone(event.target.value)} autoComplete="tel" />
          </label>
          <button className={styles.primary} type="button" disabled={book.isPending || !name.trim() || !email.trim()} onClick={() => book.mutate()}>
            {book.isPending ? "Booking…" : "Confirm booking"}
          </button>
          <button className={styles.quiet} type="button" onClick={() => setStep("time")}>Back</button>
        </section>
      ) : null}

      {step === "done" && service && slot ? (
        <section className={styles.card}>
          <h2>You are booked</h2>
          <p>{service.name} at {slot.localStart.slice(0, 5)} ({profile.timeZoneId}).</p>
          <p>A confirmation is on its way to {email}. The message includes a link you can use to cancel or move the visit.</p>
          {token ? <p><Link to={`/manage/${token}`}>View or change this booking</Link></p> : <p>Keep the email if you need to change the visit later.</p>}
        </section>
      ) : null}
    </main>
  );
}

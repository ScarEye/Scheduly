import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { ApiError, getBusiness, saveBusiness, saveHours, savePolicy, type Business, type Hours, type Policy } from "../api";
import { clock, weekDays } from "../format";

export function BusinessPage() {
  const queryClient = useQueryClient();
  const business = useQuery({ queryKey: ["business"], queryFn: getBusiness });
  const [error, setError] = useState<string | null>(null);
  if (business.isLoading) return <p>Loading the business…</p>;
  if (business.isError || !business.data) {
    return <p className="error">{business.error instanceof ApiError ? business.error.message : "The business could not be loaded."}</p>;
  }

  return (
    <div className="stack">
      <h1>{business.data.name}</h1>
      <p className="muted">Public page: /{business.data.slug}</p>
      {error ? <p className="error">{error}</p> : null}
      <ProfileForm business={business.data} onError={setError} onSaved={() => queryClient.invalidateQueries({ queryKey: ["business"] })} />
      <HoursForm hours={business.data.hours} onError={setError} onSaved={() => queryClient.invalidateQueries({ queryKey: ["business"] })} />
      <PolicyForm policy={business.data.policy} onError={setError} onSaved={() => queryClient.invalidateQueries({ queryKey: ["business"] })} />
    </div>
  );
}

function ProfileForm({ business, onError, onSaved }: { business: Business; onError: (message: string) => void; onSaved: () => Promise<void> }) {
  const [name, setName] = useState(business.name);
  const [slug, setSlug] = useState(business.slug);
  const [description, setDescription] = useState(business.description ?? "");
  const [contactEmail, setContactEmail] = useState(business.contactEmail ?? "");
  const [contactPhone, setContactPhone] = useState(business.contactPhone ?? "");
  const [logoUrl, setLogoUrl] = useState(business.logoUrl ?? "");
  const [coverUrl, setCoverUrl] = useState(business.coverUrl ?? "");
  const [timeZoneId, setTimeZoneId] = useState(business.timeZoneId);
  const [line1, setLine1] = useState(business.address.line1);
  const [city, setCity] = useState(business.address.city);
  const [country, setCountry] = useState(business.address.country);

  useEffect(() => {
    setName(business.name);
    setSlug(business.slug);
  }, [business.name, business.slug]);

  const save = useMutation({
    mutationFn: () => saveBusiness({
      name,
      slug,
      description: description || null,
      contactEmail: contactEmail || null,
      contactPhone: contactPhone || null,
      logoUrl: logoUrl || null,
      coverUrl: coverUrl || null,
      timeZoneId,
      addressLine1: line1,
      city,
      country,
      hours: business.hours,
    }),
    onSuccess: () => onSaved(),
    onError: (reason) => onError(reason instanceof ApiError ? reason.message : "The profile could not be saved."),
  });

  return (
    <form className="card stack" onSubmit={(event) => { event.preventDefault(); save.mutate(); }}>
      <h2>Profile</h2>
      <label>Name<input value={name} onChange={(event) => setName(event.target.value)} /></label>
      <label>Slug<input value={slug} onChange={(event) => setSlug(event.target.value)} /></label>
      <label>Description<textarea value={description} onChange={(event) => setDescription(event.target.value)} /></label>
      <label>Contact email<input value={contactEmail} onChange={(event) => setContactEmail(event.target.value)} /></label>
      <label>Contact phone<input value={contactPhone} onChange={(event) => setContactPhone(event.target.value)} /></label>
      <label>Logo URL (https)<input value={logoUrl} onChange={(event) => setLogoUrl(event.target.value)} /></label>
      <label>Cover URL (https)<input value={coverUrl} onChange={(event) => setCoverUrl(event.target.value)} /></label>
      <label>Time zone<input value={timeZoneId} onChange={(event) => setTimeZoneId(event.target.value)} /></label>
      <label>Street<input value={line1} onChange={(event) => setLine1(event.target.value)} /></label>
      <label>City<input value={city} onChange={(event) => setCity(event.target.value)} /></label>
      <label>Country<input value={country} onChange={(event) => setCountry(event.target.value)} /></label>
      <button className="primary" type="submit">Save profile</button>
    </form>
  );
}

function HoursForm({ hours, onError, onSaved }: { hours: Hours[]; onError: (message: string) => void; onSaved: () => Promise<void> }) {
  const [rows, setRows] = useState(() => weekDays.map((day) => {
    const existing = hours.find((item) => item.day === day);
    return { day, on: Boolean(existing), open: clock(existing?.open ?? "09:00:00"), close: clock(existing?.close ?? "17:00:00") };
  }));
  const save = useMutation({
    mutationFn: () => saveHours(rows.filter((row) => row.on).map((row) => ({ day: row.day, open: `${row.open}:00`, close: `${row.close}:00` }))),
    onSuccess: () => onSaved(),
    onError: (reason) => onError(reason instanceof ApiError ? reason.message : "Hours could not be saved."),
  });
  return (
    <form className="card stack" onSubmit={(event) => { event.preventDefault(); save.mutate(); }}>
      <h2>Hours</h2>
      {rows.map((row, index) => (
        <label key={row.day}>
          <span><input type="checkbox" checked={row.on} onChange={(event) => setRows((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, on: event.target.checked } : item))} /> {row.day}</span>
          <input value={row.open} onChange={(event) => setRows((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, open: event.target.value } : item))} />
          <input value={row.close} onChange={(event) => setRows((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, close: event.target.value } : item))} />
        </label>
      ))}
      <button className="primary" type="submit">Save hours</button>
    </form>
  );
}

function PolicyForm({ policy, onError, onSaved }: { policy: Policy; onError: (message: string) => void; onSaved: () => Promise<void> }) {
  const [value, setValue] = useState(policy);
  const save = useMutation({
    mutationFn: () => savePolicy(value),
    onSuccess: () => onSaved(),
    onError: (reason) => onError(reason instanceof ApiError ? reason.message : "Policies could not be saved."),
  });
  function set(key: keyof Policy, next: string) {
    setValue((current) => ({ ...current, [key]: Number(next) }));
  }
  return (
    <form className="card stack" onSubmit={(event) => { event.preventDefault(); save.mutate(); }}>
      <h2>Policies</h2>
      <label>Minimum notice (minutes)<input value={value.minimumNoticeMinutes} onChange={(event) => set("minimumNoticeMinutes", event.target.value)} /></label>
      <label>Maximum advance (days)<input value={value.maximumAdvanceDays} onChange={(event) => set("maximumAdvanceDays", event.target.value)} /></label>
      <label>Slot grid (minutes)<input value={value.slotGridMinutes} onChange={(event) => set("slotGridMinutes", event.target.value)} /></label>
      <label>Cancel cutoff (hours)<input value={value.cancelCutoffHours} onChange={(event) => set("cancelCutoffHours", event.target.value)} /></label>
      <label>Reschedule cutoff (hours)<input value={value.rescheduleCutoffHours} onChange={(event) => set("rescheduleCutoffHours", event.target.value)} /></label>
      <label>Reminder lead (minutes)<input value={value.reminderLeadMinutes} onChange={(event) => set("reminderLeadMinutes", event.target.value)} /></label>
      <button className="primary" type="submit">Save policies</button>
    </form>
  );
}

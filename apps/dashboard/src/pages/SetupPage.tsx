import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { createBusiness } from "../api";
import { switchMembership } from "../auth";
import { weekDays } from "../format";

export function SetupPage() {
  const navigate = useNavigate();
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [timeZoneId, setTimeZoneId] = useState("Europe/Stockholm");
  const [addressLine1, setAddressLine1] = useState("");
  const [city, setCity] = useState("");
  const [country, setCountry] = useState("SE");
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState(false);

  return (
    <form
      className="auth stack"
      onSubmit={(event) => {
        event.preventDefault();
        setPending(true);
        setError(null);
        const hours = weekDays.slice(0, 5).map((day) => ({ day, open: "09:00:00", close: "17:00:00" }));
        void createBusiness({ name, slug, timeZoneId, addressLine1, city, country, hours })
          .then(() => switchMembership())
          .then(() => navigate("/"))
          .catch((reason: unknown) => setError(reason instanceof Error ? reason.message : "The business could not be created."))
          .finally(() => setPending(false));
      }}
    >
      <h1>Set up the business</h1>
      <p className="muted">Weekday hours start at 09:00–17:00. You can change them after this step. The public page will be /{slug || "your-slug"}.</p>
      {error ? <p className="error">{error}</p> : null}
      <label>Name<input value={name} onChange={(event) => setName(event.target.value)} required /></label>
      <label>Slug<input value={slug} onChange={(event) => setSlug(event.target.value.toLowerCase())} required /></label>
      <label>Time zone<input value={timeZoneId} onChange={(event) => setTimeZoneId(event.target.value)} required /></label>
      <label>Street<input value={addressLine1} onChange={(event) => setAddressLine1(event.target.value)} required /></label>
      <label>City<input value={city} onChange={(event) => setCity(event.target.value)} required /></label>
      <label>Country<input value={country} onChange={(event) => setCountry(event.target.value)} required maxLength={2} /></label>
      <button className="primary" disabled={pending} type="submit">{pending ? "Saving…" : "Create business"}</button>
    </form>
  );
}

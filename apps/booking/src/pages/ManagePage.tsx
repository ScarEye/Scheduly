import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useParams } from "react-router-dom";
import { ApiError, cancelAppointment, getAppointment, manageAvailability, rescheduleAppointment } from "../api";
import { todayIso, when } from "../format";
import styles from "./ManagePage.module.css";

export function ManagePage() {
  const { token = "" } = useParams();
  const queryClient = useQueryClient();
  const appointment = useQuery({ queryKey: ["appointment", token], queryFn: () => getAppointment(token) });
  const [date, setDate] = useState(todayIso);
  const [changing, setChanging] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const slots = useQuery({
    queryKey: ["manage-slots", token, date],
    queryFn: () => manageAvailability(token, date),
    enabled: changing && appointment.isSuccess,
  });

  const cancel = useMutation({
    mutationFn: () => cancelAppointment(token),
    onSuccess: async () => {
      setError(null);
      await queryClient.invalidateQueries({ queryKey: ["appointment", token] });
    },
    onError: (reason) => setError(reason instanceof ApiError ? reason.message : "The booking could not be cancelled."),
  });

  const move = useMutation({
    mutationFn: (start: string) => rescheduleAppointment(token, start),
    onSuccess: async () => {
      setError(null);
      setChanging(false);
      await queryClient.invalidateQueries({ queryKey: ["appointment", token] });
    },
    onError: (reason) => {
      const message = reason instanceof ApiError ? reason.message : "That time could not be saved.";
      setError(message);
      if (reason instanceof ApiError && reason.status === 409) {
        void queryClient.invalidateQueries({ queryKey: ["manage-slots", token] });
      }
    },
  });

  if (appointment.isLoading) return <main className={styles.page}><p>Loading the booking…</p></main>;
  if (appointment.isError) {
    const message = appointment.error instanceof ApiError ? appointment.error.message : "This booking link is not valid.";
    return <main className={styles.page}><p className={styles.error}>{message}</p></main>;
  }

  const visit = appointment.data!;
  const open = visit.status === "confirmed";

  return (
    <main className={styles.page}>
      <p className={styles.muted}>Your booking</p>
      <article className={styles.card}>
        <h1>{visit.serviceName}</h1>
        <p>{when(visit.visitStart, visit.timeZoneId)} – {when(visit.visitEnd, visit.timeZoneId)}</p>
        <p className={styles.muted}>{visit.employeeName} · {visit.timeZoneId}</p>
        <p>Status: {visit.status.replaceAll("_", " ")}</p>
        <p className={styles.muted}>
          Cancel at least {visit.cancelCutoffHours} hours ahead. Reschedule at least {visit.rescheduleCutoffHours} hours ahead.
        </p>
      </article>
      {error ? <p className={styles.error}>{error}</p> : null}
      {open ? (
        <div>
          <button className={styles.primary} type="button" onClick={() => setChanging((value) => !value)}>
            {changing ? "Close times" : "Reschedule"}
          </button>
          <button className={styles.danger} type="button" disabled={cancel.isPending} onClick={() => cancel.mutate()}>
            {cancel.isPending ? "Cancelling…" : "Cancel booking"}
          </button>
        </div>
      ) : <p>This booking can no longer be changed.</p>}
      {changing ? (
        <section>
          <label>
            <span>Date</span>
            <input type="date" value={date} onChange={(event) => setDate(event.target.value)} />
          </label>
          {slots.isLoading ? <p>Loading open times…</p> : null}
          {slots.isError ? <p className={styles.error}>{slots.error instanceof ApiError ? slots.error.message : "Times could not be loaded."}</p> : null}
          {slots.isSuccess && slots.data.slots.length === 0 ? <p>No open times on this date.</p> : null}
          <div className={styles.grid}>
            {(slots.data?.slots ?? []).map((slot) => (
              <button key={`${slot.start}-${slot.employeeId}`} className={styles.slot} type="button" disabled={move.isPending} onClick={() => move.mutate(slot.start)}>
                {slot.localStart.slice(0, 5)}
              </button>
            ))}
          </div>
        </section>
      ) : null}
    </main>
  );
}

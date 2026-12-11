// Optional local check. Not part of CI.
// Two callers book the same slot through the gateway. Exactly one request should
// be created and the other should conflict.
//
//   $env:SCHEDULY_TOKEN = "<staff access token>"
//   $env:SCHEDULY_BODY = '{"serviceId":"...","employeeId":"...","start":"2026-06-15T07:00:00Z","customerName":"Ada","customerEmail":"ada@example.com"}'
//   k6 run tests/load/conflicting-bookings.js
//
// SCHEDULY_URL defaults to http://localhost:8080/api/appointments.

import http from "k6/http";
import { check } from "k6";
import { Counter } from "k6/metrics";

const created = new Counter("bookings_created");
const conflict = new Counter("bookings_conflict");

export const options = {
  scenarios: {
    race: {
      executor: "shared-iterations",
      vus: 2,
      iterations: 2,
      maxDuration: "30s",
    },
  },
  thresholds: {
    bookings_created: ["count==1"],
    bookings_conflict: ["count==1"],
  },
};

const url = __ENV.SCHEDULY_URL || "http://localhost:8080/api/appointments";
const token = __ENV.SCHEDULY_TOKEN || "";
const body = __ENV.SCHEDULY_BODY || "";

export default function () {
  const response = http.post(url, body, {
    headers: {
      Authorization: `Bearer ${token}`,
      "Content-Type": "application/json",
      "Idempotency-Key": `k6-${__VU}`,
    },
  });
  if (response.status === 201) {
    created.add(1);
  }
  if (response.status === 409) {
    conflict.add(1);
  }
  check(response, {
    "created or conflict": (item) => item.status === 201 || item.status === 409,
  });
}

import type { Service } from "./api";

export function money(amountMinor: number, currency: string) {
  try {
    return new Intl.NumberFormat(undefined, { style: "currency", currency }).format(amountMinor / 100);
  } catch {
    return `${(amountMinor / 100).toFixed(2)} ${currency}`;
  }
}

export function quote(service: Service, durationMinutes: number) {
  if (service.priceMode !== "PerStep" || service.durationMode !== "Flexible") return service.amountMinor;
  const minimum = service.minMinutes ?? durationMinutes;
  const step = service.stepMinutes && service.stepMinutes > 0 ? service.stepMinutes : 1;
  return service.amountMinor * (Math.floor((durationMinutes - minimum) / step) + 1);
}

export function lengths(service: Service) {
  if (service.durationMode !== "Flexible") return [service.durationMinutes ?? 0].filter((minutes) => minutes > 0);
  const min = service.minMinutes ?? 0;
  const max = service.maxMinutes ?? min;
  const step = service.stepMinutes && service.stepMinutes > 0 ? service.stepMinutes : 15;
  const values: number[] = [];
  for (let minutes = min; minutes <= max; minutes += step) values.push(minutes);
  return values;
}

export function durationLabel(service: Service) {
  if (service.durationMode === "Flexible") {
    return `${service.minMinutes}–${service.maxMinutes} min`;
  }
  return `${service.durationMinutes} min`;
}

export function when(iso: string, timeZone: string) {
  return new Intl.DateTimeFormat(undefined, {
    timeZone,
    weekday: "short",
    month: "short",
    day: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  }).format(new Date(iso));
}

export function todayIso() {
  const now = new Date();
  const month = String(now.getMonth() + 1).padStart(2, "0");
  const day = String(now.getDate()).padStart(2, "0");
  return `${now.getFullYear()}-${month}-${day}`;
}

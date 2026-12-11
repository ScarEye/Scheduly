# Scheduly

Scheduly is a multi-tenant appointment platform. A business registers, sets up services and staff, and shares one booking link. A customer opens that link on a phone, picks a service and a time, and books as a guest. The business runs the day from a dashboard.

The scheduling rule that matters: two customers cannot hold the same employee for overlapping times, including buffer. The appointment database is the authority for that rule.

**Status:** the services, guest site, dashboard, and local Compose stack are in this repository. GitHub Actions builds and tests on pull requests. Images are published from `main` and from `v*` tags. How to run those images on Azure is in [the Azure guide](docs/deployment/azure.md). No license is granted yet. Keep the repository private until a `LICENSE` file is added.

## Who it is for

- **Business owner** — creates the tenant, the public page, services, and staff.
- **Employee** — works a schedule and sees their own appointments.
- **Customer** — books, cancels, and reschedules without an account.
- **Platform administrator** — can suspend a business. Billing is out of scope.

## What the first release proves

- A business can register, verify email, and publish `/{business-slug}`.
- Services support a fixed length or a guest-selected length, and staff can override either.
- Guests and staff can both create bookings.
- Overlapping bookings for the same employee are rejected in the database.
- Guests manage a booking through a secret link, not an account.
- Each service owns its database. Cross-service facts move by HTTP or by an outbox event.
- The system runs locally with Docker Compose and is documented for Azure Container Apps.

Detail lives in [product scope](docs/product/scope.md) and the [definition of done](docs/development/definition-of-done.md).

## Architecture

Seven ASP.NET Core services, a YARP gateway, and a booking BFF. PostgreSQL (one database per service), Redis, and RabbitMQ.

```mermaid
flowchart LR
  guest[Guest site]
  dash[Business dashboard]
  gw[YARP gateway]
  bff[Booking BFF]
  id[Identity]
  biz[Business]
  emp[Employee]
  cat[Catalog]
  av[Availability]
  ap[Appointment]
  nt[Notification]
  guest --> gw
  dash --> gw
  gw --> bff
  gw --> id
  gw --> biz
  gw --> emp
  gw --> cat
  gw --> av
  gw --> ap
  gw --> nt
  bff --> biz
  bff --> emp
  bff --> cat
  bff --> av
  bff --> ap
  ap --> mq[RabbitMQ]
  mq --> nt
  mq --> av
```

The guest site never talks to seven services. It talks to the BFF. Staff call the owning service through the gateway. Read the decisions before changing a boundary:

- [Overview](docs/architecture/overview.md)
- [Services](docs/architecture/services.md)
- [Booking and availability](docs/architecture/booking-and-availability.md)
- [Data and tenancy](docs/architecture/data-and-tenancy.md)
- [Security](docs/architecture/security.md)
- [ADRs](docs/decisions/README.md)

## Roadmap

Implementation is sequential. Each slice of work is a branch cut from current `main`. You push that branch and merge it into `main` before the next branch is created. Branch names describe the work and do not use phase numbers. The assistant reminds you of the name, the commit title, and the commit description, and does not run those commands. See the [roadmap](docs/roadmap/README.md) and the [git workflow](docs/development/git-workflow.md).

| Phase | Outcome | Plan |
| --- | --- | --- |
| 1 | Solution, gateway, Compose, health | [Foundation](docs/roadmap/phase-01-foundation.md) |
| 2 | Owner can register and create a business | [Identity and business](docs/roadmap/phase-02-identity-and-business.md) |
| 3 | Services, staff, and schedules exist | [Catalog and employees](docs/roadmap/phase-03-catalog-and-employees.md) |
| 4 | Slots can be calculated | [Availability](docs/roadmap/phase-04-availability.md) |
| 5 | Bookings cannot overlap | [Appointments](docs/roadmap/phase-05-appointments.md) |
| 6 | Events survive a crash | [Messaging](docs/roadmap/phase-06-messaging.md) |
| 7 | Email confirmations and reminders | [Notifications](docs/roadmap/phase-07-notifications.md) |
| 8 | Guest site and business dashboard | [Frontends](docs/roadmap/phase-08-frontends.md) |
| 9 | Isolation, concurrency, and tracing evidence | [Hardening](docs/roadmap/phase-09-hardening.md) |
| 10 | Images, GitHub Actions, Azure docs | [Deployment](docs/roadmap/phase-10-deployment.md) |

## Prerequisites

Windows, Visual Studio 2026, the .NET 10 SDK, Docker Desktop, and Git. Building the frontends outside Compose also needs Node.js 22.

## Run locally

Infrastructure, the APIs, and both sites run together:

```powershell
docker compose up --build
```

After a code change, rebuild one image at a time and recreate those containers. A parallel build restores NuGet for every service at once and times out on a slow connection.

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild.ps1
```

Pass `-Service identity` to rebuild a single container. The script also builds the guest site and the dashboard.

The local database password is `scheduly_dev_password`, user `scheduly`. It is only for Compose on this machine. Copy `.env.example` to `.env` only if you need to change it, and keep the same value in each service's `appsettings.Development.json` when you run an API with `dotnet run`.

Compose sets `ASPNETCORE_ENVIRONMENT=Docker`. In Development, Docker, and Testing, each service migrates its own database on startup. Production does not. A production migration is a deployed job that runs that service's image with `--migrate` and then exits. Do not point a laptop at the production database. The job is described in [the Azure guide](docs/deployment/azure.md).

| What | URL |
| --- | --- |
| Gateway | http://localhost:8080 |
| Booking BFF | http://localhost:8081 |
| Identity | http://localhost:8082 |
| Business | http://localhost:8083 |
| Employee | http://localhost:8084 |
| Catalog | http://localhost:8085 |
| Availability | http://localhost:8086 |
| Appointment | http://localhost:8087 |
| Notification | http://localhost:8088 |
| RabbitMQ management | http://localhost:15672 (guest / guest) |
| Mailpit | http://localhost:8025 |
| PostgreSQL | localhost:5432 |
| Redis | localhost:6379 |
| Guest site | http://localhost:5173 |
| Dashboard | http://localhost:5174 |

Each API exposes `GET /health/live`, `GET /health/ready`, an OpenAPI document at `/openapi/v1.json`, and a Scalar UI at `/scalar` in Development and Docker. Service ready checks run `SELECT 1` on that service's database. Redis backs Identity rate limits. Business, Employee, Catalog, Appointment, Availability, and Notification also require RabbitMQ on the ready check. The guest site and the dashboard answer the same health paths from nginx.

RabbitMQ is the integration bus. Open http://localhost:15672 and sign in as `guest` / `guest`. The topic exchange is `scheduly.events`. After a booking or a Business, Employee, Catalog, or Appointment change, the Queues tab shows `availability.integration` and `catalog.integration`. Each consumer also has a `.retry` queue and a `.dlq` queue. A booking still commits when the broker is down; the `outbox_message` row stays unpublished until RabbitMQ accepts it.

A new business stores these booking policy defaults: 60 minutes minimum notice, 60 days maximum advance, a 15-minute slot grid, a 24-hour cancel cutoff, and a 24-hour reschedule cutoff.

To seed a platform admin locally, set `PLATFORM_ADMIN_EMAIL` and `PLATFORM_ADMIN_PASSWORD` in `.env`. If either value is missing, Identity starts without an admin. Do not set them in a shared environment.

Register an owner, read the single-use token from Mailpit (http://localhost:8025), verify, sign in, create the business, then switch membership so the next access token carries `business_id`:

```powershell
curl -s -X POST http://localhost:8080/api/identity/register -H "Content-Type: application/json" -d "{\"email\":\"owner@example.com\",\"password\":\"ChangeMe123!\"}"

curl -s -X POST http://localhost:8080/api/identity/verify-email -H "Content-Type: application/json" -d "{\"email\":\"owner@example.com\",\"token\":\"TOKEN_FROM_MAILPIT\"}"

curl -s -X POST http://localhost:8080/api/identity/login -H "Content-Type: application/json" -d "{\"email\":\"owner@example.com\",\"password\":\"ChangeMe123!\"}"

curl -s -X POST http://localhost:8080/api/businesses -H "Authorization: Bearer ACCESS_TOKEN" -H "Content-Type: application/json" -d "{\"name\":\"North Salon\",\"slug\":\"north-salon\",\"timeZoneId\":\"Europe/Stockholm\",\"addressLine1\":\"1 Main\",\"city\":\"Stockholm\",\"country\":\"SE\",\"hours\":[{\"day\":\"Monday\",\"open\":\"09:00:00\",\"close\":\"17:00:00\"}]}"

curl -s -X POST http://localhost:8080/api/identity/switch-membership -H "Authorization: Bearer ACCESS_TOKEN" -H "Content-Type: application/json" -d "{\"refreshToken\":\"REFRESH_TOKEN\"}"
```

With that owner token, invite an employee, accept the invitation from Mailpit, then create one fixed service and one flexible service and assign the employee. `/internal` is not on the gateway; call Employee on port 8084 and Catalog on port 8085 with an internal token from Identity.

```powershell
curl -s -X POST http://localhost:8080/api/employees -H "Authorization: Bearer OWNER_TOKEN" -H "Content-Type: application/json" -d "{\"email\":\"staff@example.com\",\"name\":\"Ada\",\"bookOnBehalf\":false,\"manageOwnSchedule\":true}"

curl -s -X POST http://localhost:8080/api/identity/accept-invite -H "Content-Type: application/json" -d "{\"email\":\"staff@example.com\",\"token\":\"TOKEN_FROM_MAILPIT\",\"password\":\"ChangeMe123!\"}"

curl -s -X PUT http://localhost:8080/api/employees/EMPLOYEE_ID/schedule -H "Authorization: Bearer OWNER_TOKEN" -H "Content-Type: application/json" -d "{\"hours\":[{\"day\":\"Monday\",\"startsAt\":\"09:00:00\",\"endsAt\":\"17:00:00\"}],\"breaks\":[{\"day\":\"Monday\",\"startsAt\":\"12:00:00\",\"endsAt\":\"12:30:00\"}],\"holidays\":[{\"date\":\"2026-12-25\",\"name\":\"Christmas\"}]}"

curl -s -X POST http://localhost:8080/api/services -H "Authorization: Bearer OWNER_TOKEN" -H "Content-Type: application/json" -d "{\"name\":\"Haircut\",\"durationMode\":\"Fixed\",\"durationMinutes\":30,\"bufferBeforeMinutes\":0,\"bufferAfterMinutes\":0,\"priceMode\":\"Fixed\",\"amountMinor\":2500,\"currency\":\"SEK\",\"active\":true}"

curl -s -X POST http://localhost:8080/api/services -H "Authorization: Bearer OWNER_TOKEN" -H "Content-Type: application/json" -d "{\"name\":\"Color\",\"durationMode\":\"Flexible\",\"minMinutes\":45,\"maxMinutes\":120,\"stepMinutes\":15,\"bufferBeforeMinutes\":0,\"bufferAfterMinutes\":10,\"priceMode\":\"PerStep\",\"amountMinor\":1500,\"currency\":\"SEK\",\"active\":true}"

curl -s -X POST http://localhost:8080/api/services/SERVICE_ID/assignments -H "Authorization: Bearer OWNER_TOKEN" -H "Content-Type: application/json" -d "{\"employeeId\":\"EMPLOYEE_ID\"}"
```

An internal token is accepted on the calendar and service reads. A user access token is rejected. Identity issues the internal token; the gateway does not route `/internal`.

```powershell
curl -s -X POST http://localhost:8082/internal/tokens -H "Content-Type: application/json" -d "{\"clientId\":\"availability\",\"clientSecret\":\"local-only-availability-secret\",\"scope\":\"employee.directory.read\"}"

curl -s "http://localhost:8084/internal/businesses/BUSINESS_ID/employees/EMPLOYEE_ID/calendar?from=2026-12-10T00:00:00Z&to=2026-12-11T00:00:00Z" -H "Authorization: Bearer INTERNAL_TOKEN"

curl -s -X POST http://localhost:8082/internal/tokens -H "Content-Type: application/json" -d "{\"clientId\":\"availability\",\"clientSecret\":\"local-only-availability-secret\",\"scope\":\"catalog.services.read\"}"

curl -s http://localhost:8085/internal/businesses/BUSINESS_ID/services/SERVICE_ID -H "Authorization: Bearer INTERNAL_TOKEN"
```

Ask Availability for slots once the business, the employee, and the service exist. This is a suggestion, not a reservation: Appointment is the component that commits a booking, and this phase does not write one. The sample below is a Monday in `Europe/Warsaw` (CEST, UTC+02), with the business and the employee open 09:00–17:00, a 30-minute service, no buffers, and a 15-minute grid. The first slot is 09:00 local. A spring-forward date skips the missing hour. A fall-back date keeps each offset once. If Business, Employee, Catalog, or Appointment cannot be read, the response is 503 Problem Details. An empty `slots` array means nothing is bookable.

```powershell
curl -s "http://localhost:8080/api/availability?serviceId=SERVICE_ID&date=2026-06-15" -H "Authorization: Bearer OWNER_TOKEN"
```

```json
{
  "date": "2026-06-15",
  "timeZoneId": "Europe/Warsaw",
  "durationMinutes": 30,
  "slots": [
    {
      "start": "2026-06-15T09:00:00+02:00",
      "end": "2026-06-15T09:30:00+02:00",
      "employeeId": "EMPLOYEE_ID",
      "employeeIds": [ "EMPLOYEE_ID" ],
      "localStart": "09:00",
      "durationMinutes": 30
    }
  ]
}
```

The public page can ask for the same slots without a user token.

```powershell
curl -s "http://localhost:8080/api/public/businesses/north-salon/availability?serviceId=SERVICE_ID&date=2026-06-15"
```

A guest books through the BFF. The idempotency key is required. The response includes `managementToken` once; later calls use that token in the URL and do not receive it again. An unknown slug is 404. A suspended business is 403. Overlapping blocked ranges for the same employee, including buffer, return 409.

```powershell
curl -s -X POST http://localhost:8080/api/public/businesses/north-salon/appointments -H "Content-Type: application/json" -H "Idempotency-Key: guest-demo-1" -d "{\"serviceId\":\"SERVICE_ID\",\"employeeId\":\"EMPLOYEE_ID\",\"start\":\"2026-06-15T09:00:00+02:00\",\"customerName\":\"Ada\",\"customerEmail\":\"ada@example.com\"}"
```

```json
{
  "id": "APPOINTMENT_ID",
  "businessId": "BUSINESS_ID",
  "employeeId": "EMPLOYEE_ID",
  "status": "confirmed",
  "visitStart": "2026-06-15T09:00:00+02:00",
  "visitEnd": "2026-06-15T09:30:00+02:00",
  "managementToken": "TOKEN"
}
```

Send the same request again with the same key and the same body to receive the original appointment. Send it with a different email and the response is 409. A second guest on the same employee and overlapping blocked range is also 409, and the first row stays. After a cancel inside the snapshotted cutoff, that range can be booked again.

```powershell
curl -s -X POST http://localhost:8080/api/public/businesses/north-salon/appointments -H "Content-Type: application/json" -H "Idempotency-Key: guest-demo-2" -d "{\"serviceId\":\"SERVICE_ID\",\"employeeId\":\"EMPLOYEE_ID\",\"start\":\"2026-06-15T09:00:00+02:00\",\"customerName\":\"Bea\",\"customerEmail\":\"bea@example.com\"}"
```

```json
{
  "title": "conflict",
  "status": 409,
  "detail": "That time is no longer available."
}
```

The guest can read, cancel, and reschedule with the token: `GET /api/public/appointments/TOKEN`, `POST /api/public/appointments/TOKEN/cancel`, and `POST /api/public/appointments/TOKEN/reschedule`. Staff use `POST /api/appointments` with a bearer token and may override duration or price when they send a reason.

The booking response returns before any email is sent. Notification reads the outbox event and sends mail through Mailpit at http://localhost:8025. After the guest create above, Mailpit shows a confirmation to the guest with a management link `http://localhost:5173/manage/{managementToken}` and a separate notice to the business contact address. That notice does not include the token. Cancel, reschedule, and a reminder 24 hours before the visit (the business `reminderLeadMinutes` policy) appear in the same Mailpit inbox. A failed send is retried, then left on the `notification.appointments.dlq` queue, and the delivery row is marked failed. The appointment stays confirmed. Staff with a bearer token can read `GET /api/notifications/appointments/{appointmentId}` for template, redacted destination, and status. Guests cannot.

Compose check: `docker compose up --build`, create the Warsaw business and the Monday schedule with the curls above, then run the availability request. A printed slot at `2026-06-15T09:00:00+02:00` with `localStart` `09:00` is the successful check. After the guest create above, Appointment's blocked-range route returns that booking's blocked interval:

```powershell
curl -s -X POST http://localhost:8082/internal/tokens -H "Content-Type: application/json" -d "{\"clientId\":\"availability\",\"clientSecret\":\"local-only-availability-secret\",\"scope\":\"appointment.blocks.read\"}"

curl -s "http://localhost:8087/internal/businesses/BUSINESS_ID/employees/EMPLOYEE_ID/blocked-ranges?from=2026-06-15T00:00:00Z&to=2026-06-16T00:00:00Z" -H "Authorization: Bearer INTERNAL_TOKEN"
```

Through the gateway:

- http://localhost:8080/api/identity/status
- http://localhost:8080/api/businesses/status
- http://localhost:8080/api/admin/status
- http://localhost:8080/api/employees/status
- http://localhost:8080/api/services/status
- http://localhost:8080/api/availability/status
- http://localhost:8080/api/appointments/status
- http://localhost:8080/api/notifications/status
- http://localhost:8080/api/public/businesses/north-salon/availability returns slots for an active business
- http://localhost:8080/api/public/businesses/north-salon/appointments creates a guest booking when the idempotency key, service, and start are valid. A second overlapping booking for that employee returns 409

To run only the infrastructure and start an API from Visual Studio or `dotnet run`, use:

```powershell
docker compose up postgres redis rabbitmq mailpit
```

Reset the databases with `docker compose down -v`.

```powershell
dotnet build Scheduly.sln
dotnet test Scheduly.sln
```

## Continuous integration

Pull requests run `.github/workflows/ci.yml`: `dotnet restore`, `dotnet build`, `dotnet test`, both frontend builds, and a Docker build of every image. That workflow does not push images and does not deploy.

`.github/workflows/release.yml` runs on `main` and on tags `v*`. It pushes the images to GitHub Container Registry with the built-in `GITHUB_TOKEN`. No registry password is stored in the repo. Azure is not deployed by the workflow. The image names, secrets, and Container Apps layout are in [the Azure guide](docs/deployment/azure.md).

## Frontends

Both apps are Vite + React + TypeScript. They call `/api` on their own origin. Compose publishes the built sites and proxies `/api` to the gateway, so `docker compose up --build` serves the guest site at http://localhost:5173 and the dashboard at http://localhost:5174. Stop those containers before `npm run dev`, because the dev servers use the same ports. In development, Vite proxies `/api` to http://localhost:8080.

Guest booking (http://localhost:5173):

```powershell
cd apps/booking
npm install
npm run dev
```

Open `http://localhost:5173/{business-slug}`. A flexible service asks for a length before the time step and shows the price before confirm. The management page is `http://localhost:5173/manage/{managementToken}`.

Business dashboard (http://localhost:5174):

```powershell
cd apps/dashboard
npm install
npm run dev
```

Register, open Mailpit at http://localhost:8025 for the verification token, sign in, and create the business. The access token stays in memory. The refresh token is an http-only cookie and is not stored by the page. `npm run build` in each app checks the TypeScript build.

## Repository map

```text
docs/product/        who it is for and what v1 includes
docs/architecture/   how the system is put together
docs/decisions/      accepted architecture decisions
docs/roadmap/        one plan per phase, including the commit
docs/development/    conventions and definition of done
docs/deployment/     how the images run on Azure
.github/workflows/   pull-request checks and image publish
src/                 services, gateway, and booking BFF
apps/                guest site and business dashboard
```

## License

No license is granted. All rights reserved until a `LICENSE` file is added. Do not make this repository public before that choice is written down.

# Azure deployment

Scheduly's images are the ones GitHub Actions publishes to GitHub Container Registry. This guide describes how to run those images on Azure Container Apps with Azure Database for PostgreSQL Flexible Server, Azure Cache for Redis, and RabbitMQ. It does not add Azure Service Bus.

**Verification status.** The Dockerfiles, Compose file, and workflows in this repository were checked by building images and by `dotnet build`. This guide has not been applied to a live Azure subscription, and no production region is claimed to be running.

Local Compose remains the path that does not need an Azure account. See the root README.

## Images

The release workflow (`.github/workflows/release.yml`) pushes to `ghcr.io` when `main` is updated and when a tag matching `v*` is pushed. It does not deploy to Azure.

The workflow signs in with `secrets.GITHUB_TOKEN`. That token is provided by GitHub Actions. The workflow grants `packages: write`. It does not read any other secret, and no registry password is stored in the repository. The repository's Actions permissions need read and write access to packages, or the login step fails.

Image names are lower case:

| Image | Process |
| --- | --- |
| `ghcr.io/<owner>/scheduly-gateway` | YARP gateway |
| `ghcr.io/<owner>/scheduly-booking-bff` | Booking BFF |
| `ghcr.io/<owner>/scheduly-identity` | Identity |
| `ghcr.io/<owner>/scheduly-business` | Business |
| `ghcr.io/<owner>/scheduly-employee` | Employee |
| `ghcr.io/<owner>/scheduly-catalog` | Catalog |
| `ghcr.io/<owner>/scheduly-availability` | Availability |
| `ghcr.io/<owner>/scheduly-appointment` | Appointment |
| `ghcr.io/<owner>/scheduly-notification` | Notification |
| `ghcr.io/<owner>/scheduly-booking` | Guest site (nginx) |
| `ghcr.io/<owner>/scheduly-dashboard` | Business dashboard (nginx) |

`<owner>` is the GitHub owner in lower case. A push to `main` tags `main` and the commit SHA. A `v*` tag also tags the version and `latest`.

Pull requests run `.github/workflows/ci.yml`: restore, build, test, frontend build, and image build. That workflow does not push images and does not deploy.

Each API image listens on port 8080. The entrypoint is the service assembly. Passing `--migrate` migrates that service's database and exits. The static images listen on 8080 and proxy `/api/` to `GATEWAY_URL` (default `http://gateway:8080`).

Checked-in `appsettings.json` and `appsettings.Production.json` contain no connection strings. `appsettings.Development.json` and `appsettings.Docker.json` are for the local machine and Compose. Production configuration is environment variables, supplied by Container Apps from a secret store.

## What talks to the public internet

External ingress:

- Gateway
- Guest site
- Dashboard

Internal ingress only:

- Booking BFF
- Identity, Business, Employee, Catalog, Availability, Appointment, Notification
- RabbitMQ

PostgreSQL and Redis are Azure services on a private network, not public Container Apps. The guest site and the dashboard call the gateway on the same origin (`/api`). They do not call the other services.

## Health

API containers:

- Liveness: `GET /health/live` on port 8080
- Readiness: `GET /health/ready` on port 8080

Ready checks the service's own database with `SELECT 1`. Identity and the BFF also require Redis. Business, Employee, Catalog, Availability, Appointment, and Notification also require RabbitMQ.

The static images answer both paths with `200` so the same probe paths can be used. Those probes do not check the gateway.

Use one revision mode per Container App. Send traffic to the new revision after its migrate job has succeeded.

## Databases

One Flexible Server. Seven databases, the same split as local Compose:

| Service | Database | Suggested login |
| --- | --- | --- |
| Identity | `scheduly_identity` | `scheduly_identity` |
| Business | `scheduly_business` | `scheduly_business` |
| Employee | `scheduly_employee` | `scheduly_employee` |
| Catalog | `scheduly_catalog` | `scheduly_catalog` |
| Availability | `scheduly_availability` | `scheduly_availability` |
| Appointment | `scheduly_appointment` | `scheduly_appointment` |
| Notification | `scheduly_notification` | `scheduly_notification` |

A service is given a connection string only for its own database. The gateway and the BFF have no database.

Create the databases before the first migrate job. Example shape, with SSL required:

```text
Host=<server>.postgres.database.azure.com;Port=5432;Database=scheduly_identity;Username=scheduly_identity;Password=<password>;SSL Mode=Require
```

## Migrations

Production startup does not migrate. `appsettings.Production.json` sets `Database:ApplyMigrations` to false, and the code default for `Production` is the same. `Development`, `Docker`, and `Testing` still migrate on startup so Compose and the tests keep working.

Production migration is a deployed job, one Container Apps job per database service, using that service's image:

```text
args: ["--migrate"]
```

The process applies that service's EF migrations and then exits. It does not migrate any other database. Run the seven jobs before shifting traffic to a revision that needs the new schema. Do not point a laptop `dotnet ef database update` at the production server.

Identity's migrate job also runs the platform-admin seed. Leave `PlatformAdmin__Email` and `PlatformAdmin__Password` unset. If either is missing, the seed does nothing. Do not put a default admin password in Azure.

## Redis

Azure Cache for Redis is the rate-limit store for Identity (login, registration, forgot-password) and the Booking BFF (public booking). It is not the credential store. Refresh tokens stay in the Identity database.

```text
ConnectionStrings__Redis=<cache-name>.redis.cache.windows.net:6380,password=<key>,ssl=True
```

## RabbitMQ

Keep AMQP. Do not introduce Azure Service Bus.

Run RabbitMQ as a Container App with internal ingress, or use a managed broker that speaks AMQP. Do not publish the management UI.

```text
ConnectionStrings__RabbitMQ=amqp://<user>:<password>@<host>:5672/
```

The topic exchange the services declare is `scheduly.events`.

## Secrets

Store these in a secret store the Container App references (Container Apps secrets or Key Vault references). Do not commit them and do not bake them into the image.

The same `Jwt__SigningKey` is used by every service that issues or validates tokens. v1 accepts one key per environment. Rotation means writing the new secret and starting a new revision of Identity and of every service that validates tokens. Access tokens signed with the old key fail immediately. The code does not accept two keys at once. The key must be at least 32 bytes.

| Secret or setting | Who reads it |
| --- | --- |
| `Jwt__SigningKey` | Identity, Business, Employee, Catalog, Availability, Appointment, Notification |
| `Jwt__Issuer` | Same services. Use `scheduly-identity`. |
| `Jwt__Audience` | Same services. Use `scheduly-api`. |
| `Jwt__InternalAudience` | Same services. Use `scheduly-internal`. |
| `ConnectionStrings__Database` | Each of the seven services, its own database only |
| `ConnectionStrings__Redis` | Identity, Booking BFF |
| `ConnectionStrings__RabbitMQ` | Business, Employee, Catalog, Availability, Appointment, Notification |
| `Smtp__Host`, `Smtp__Port`, `Smtp__From` | Identity, Notification |
| `Smtp__User`, `Smtp__Password` | Identity, Notification, only when the relay requires AUTH |
| `Notifications__PublicBaseUrl` | Notification. Guest site origin plus `/manage`, for example `https://booking.example.com/manage` |
| `PlatformAdmin__Email`, `PlatformAdmin__Password` | Identity. Leave unset |
| `InternalAuth__Clients__business__Secret` | Identity. Scope `identity.memberships.bind` |
| `InternalAuth__Clients__employee__Secret` | Identity. Scopes `identity.invitations.send`, `catalog.assignments.revoke` |
| `InternalAuth__Clients__catalog__Secret` | Identity. Scope `employee.directory.read` |
| `InternalAuth__Clients__availability__Secret` | Identity. Scopes `business.profile.read`, `employee.directory.read`, `catalog.services.read`, `appointment.blocks.read` |
| `InternalAuth__Clients__appointment__Secret` | Identity. Scopes `business.profile.read`, `employee.directory.read`, `catalog.services.read`, `availability.slots.read` |
| `InternalAuth__Clients__booking-bff__Secret` | Identity. Scopes `business.profile.read`, `employee.directory.read`, `catalog.services.read`, `availability.slots.read`, `appointment.guest` |
| `Identity__ClientSecret` | Business, Employee, Catalog, Availability, Appointment, Booking BFF. The value matches that caller's secret on Identity |
| `Identity__ClientId` | Those callers: `business`, `employee`, `catalog`, `availability`, `appointment`, `booking-bff` |
| `Identity__BaseUrl` | Those callers. Internal URL of Identity |
| `Identity__Scope` | Business (`identity.memberships.bind`), Catalog (`employee.directory.read`) |
| `Identity__InviteScope` | Employee (`identity.invitations.send`) |
| `Catalog__Scope` | Employee (`catalog.assignments.revoke`) |
| `Business__BaseUrl` | Availability, Appointment, Booking BFF |
| `Employee__BaseUrl` | Identity, Catalog, Availability, Appointment, Booking BFF |
| `Catalog__BaseUrl` | Employee, Availability, Appointment, Booking BFF |
| `Availability__BaseUrl` | Appointment, Booking BFF |
| `Appointment__BaseUrl` | Availability, Booking BFF |
| `GATEWAY_URL` | Guest site and dashboard. Origin of the gateway, no path |
| `ReverseProxy__Clusters__identity__Destinations__primary__Address` | Gateway. Internal Identity URL, including scheme and port |
| `ReverseProxy__Clusters__business__Destinations__primary__Address` | Gateway |
| `ReverseProxy__Clusters__employee__Destinations__primary__Address` | Gateway |
| `ReverseProxy__Clusters__catalog__Destinations__primary__Address` | Gateway |
| `ReverseProxy__Clusters__availability__Destinations__primary__Address` | Gateway |
| `ReverseProxy__Clusters__appointment__Destinations__primary__Address` | Gateway |
| `ReverseProxy__Clusters__notification__Destinations__primary__Address` | Gateway |
| `ReverseProxy__Clusters__booking-bff__Destinations__primary__Address` | Gateway |

Non-secret settings that still have to be present: `ASPNETCORE_ENVIRONMENT=Production`, `ASPNETCORE_URLS=http://+:8080`.

SMTP without `Smtp__User` does not authenticate. Port 465 uses implicit TLS, port 587 uses STARTTLS, and any other port (including local Mailpit on 1025) connects in the clear. Point production at a relay that matches that behavior.

Internal client secrets on Identity are configuration arrays. Environment variables for the scopes use indexed names, for example `InternalAuth__Clients__business__Scopes__0=identity.memberships.bind`. Set every scope listed above or that client cannot call the route.

## Custom domain and certificate

Not required for this phase. When you have a name and a certificate, attach them on the Container Apps environment to the three apps that have public ingress: the gateway, the guest site, and the dashboard. The other services stay on internal ingress and do not get a public name. Set `Notifications__PublicBaseUrl` to the guest site's public origin plus `/manage`.

## License

No `LICENSE` file is in the repository. All rights reserved. Do not make the GitHub repository public until that file exists. Publishing the images to GHCR does not choose a license.

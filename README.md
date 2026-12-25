# Bulky_Angular (API)

ASP.NET Core 10 Web API for the Bulky book shop (Identity, JWT, EF Core SQL Server, Swagger). The Angular front end lives in `Bulky_Angular_Front`.

## Quick start (Docker)

From a clean clone:

```bash
cp .env.example .env
docker compose up --build
```

- API: <http://localhost:3041> (change the port with `API_PORT` in `.env`). It is published on `127.0.0.1` only (`API_BIND`), because the demo accounts have a public password: do not widen it. Swagger UI at `/swagger`, health at `/health/live` and `/health/ready`.
- SQL Server and the API start with health checks. On the first start the migrations run and invented sample data loads once: 6 sample categories, 24 books with cover images (`/images/covers/`), 2 companies and the demo users `admin@example.com`, `employee@example.com`, `company@example.com` and `customer@example.com`. Their shared password is `Seed__DemoPassword` in `.env.example` (**public, local use only: never expose this stack**).
- No secret is committed. The one-shot `keys` service generates the JWT signing key and the SQL Server password into a named volume on the first start. Set `JWT__Secret` in `.env` to use your own key.
- The first start can take several minutes on a slow machine (SQL Server starts, then the migrations run). Restarts are quick and change nothing.
- Stop and wipe everything (database and generated keys): `docker compose down -v`.

## Configuration

Configuration comes from `appsettings.json` (non-secret defaults only) and from environment variables. **Secrets are never committed.**

| Setting | Environment variable | Notes |
|---|---|---|
| `JWT:Secret` | `JWT__Secret` | **Required.** Signing key for access tokens, at least 32 bytes. |
| `JWT:ValidIssuer` | `JWT__ValidIssuer` | Token issuer. |
| `JWT:ValidAudience` | `JWT__ValidAudience` | Token audience. |
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | **Required.** SQL Server connection string. No connection string is committed: the API refuses to start without one. |
| `Database:MigrateOnStart` | `Database__MigrateOnStart` | `true` applies the EF Core migrations and creates the four roles (Customer, Company, Admin, Employee) on start. Default `false`. |
| `Seed:SampleData` | `Seed__SampleData` | `true` loads invented categories, 24 books with cover images and 2 companies. Only what is missing is added, so restarts change nothing. Default `false`. |
| `Seed:DemoUsers` | `Seed__DemoUsers` | `true` creates the demo accounts `admin@`, `employee@`, `company@` and `customer@example.com`. Default `false`. |
| `Seed:DemoPassword` | `Seed__DemoPassword` | Shared password of the demo accounts (at least 12 characters). **Required** when `Seed__DemoUsers` is `true`. |

### Sample data and demo users

The book covers are SVG files served by the API under `/images/covers/`. Sample data and demo users are off by default, so an image started without settings grants and contains nothing. **Demo users are for local use only: they share a publicly known password. Never expose a stack with `Seed__DemoUsers=true`.** The API logs a warning at start while it is on.

### The JWT signing key

`appsettings.json` ships with an empty `JWT:Secret` on purpose. The API **refuses to start** with a clear configuration error when the key is missing, shorter than 32 bytes, still the `change-me...` placeholder, or the old key that was once committed to this repository (that key is public and compromised: never use it anywhere).

Generate a key:

```bash
openssl rand -base64 48
```

**Local development (user-secrets):**

```bash
cd BulkyWeb
dotnet user-secrets set "JWT:Secret" "$(openssl rand -base64 48)"
```

**Environment variable (running outside Docker):** export the key and a connection string, then start the API. (With `docker compose` none of this is needed: the key is generated, see the quick start.)

```bash
export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=Bulky;User Id=sa;Password=<your-sa-password>;TrustServerCertificate=True"
export JWT__Secret="$(openssl rand -base64 48)"
dotnet run --project BulkyWeb
```

Use a different key for every environment. Rotating the key invalidates all issued tokens.

## Tests

Tests run in Docker against a real SQL Server and exit with the test result:

```bash
docker compose -f compose.test.yaml up --abort-on-container-exit --exit-code-from tests
docker compose -f compose.test.yaml down -v
```

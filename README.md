# Bulky_Angular (API)

ASP.NET Core 10 Web API for the Bulky book shop (Identity, JWT, EF Core SQL Server, Swagger). The Angular front end lives in `Bulky_Angular_Front`.

## Configuration

Configuration comes from `appsettings.json` (non-secret defaults only) and from environment variables. **Secrets are never committed.**

| Setting | Environment variable | Notes |
|---|---|---|
| `JWT:Secret` | `JWT__Secret` | **Required.** Signing key for access tokens, at least 32 bytes. |
| `JWT:ValidIssuer` | `JWT__ValidIssuer` | Token issuer. |
| `JWT:ValidAudience` | `JWT__ValidAudience` | Token audience. |
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | SQL Server connection string. |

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

**Environment variable / Docker:** copy `.env.example` to `.env`, replace the placeholder, and pass it to the process:

```bash
cp .env.example .env          # then edit .env (it is git-ignored)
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

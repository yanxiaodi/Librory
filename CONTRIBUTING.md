# Contributing

Set up the project with the [README](README.md) first. This guide covers the day-to-day workflow.

## Workflow

1. Branch from `main`, using a prefix that matches the change, such as `feat/`, `fix/` or `docs/`.
2. Make the change together with its tests and documentation.
3. Run the checks below.
4. Open a pull request against `main`.

Commit messages follow `type: summary`, for example `fix: keep partial edition metadata provisional`. Common types are
`feat`, `fix`, `docs`, `test`, `refactor` and `chore`.

## Checks

Run these before you open a pull request. GitHub Actions runs the same backend and web checks on every pull request and on
pushes to `main`; see `.github/workflows/ci.yml`.

Backend, from the repository root:

```bash
dotnet build
dotnet test
```

`Librory.Api.Tests` starts a throwaway PostgreSQL container, so Docker must be running. The domain and application tests
do not need it:

```bash
dotnet test tests/Librory.Domain.Tests
dotnet test tests/Librory.Application.Tests
```

Two environment variables adjust the test container: `LIBRORY_POSTGRES_IMAGE` (default `postgres:16-alpine`) and
`LIBRORY_DOCKER_TIMEOUT_SECONDS` (default `120`).

Web, from `src/Librory.Web`:

```bash
npm run lint
npm run test:run
npm run build
```

`npm run build` also type-checks. `npm test` starts Vitest in watch mode.

`npm run test:e2e` opens the signed-in pages in Chromium against the real API, which catches mismatches that mocked
responses hide. It starts the API and the web app itself. Install the browser once with `npx playwright install chromium`,
and point `LIBRORY_DATABASE_URL` at an empty PostgreSQL database.

## Where code goes

Dependencies point inward: `Api` → `Infrastructure` → `Application` → `Domain`.

- Put business rules on the entities in `Librory.Domain`, not in endpoints.
- Declare service interfaces in `Librory.Application` and implement them in `Librory.Infrastructure`.
- Keep request and response types in `Librory.Api/Contracts`. Do not return entities from endpoints.
- Scope every family-owned query by the current family from `ICurrentFamilyContextAccessor`. Return `404` for another
  family's data.

## Database migrations

Install the EF Core tool once with `dotnet tool install --global dotnet-ef --version "10.0.*"`.

The tool needs a connection string to start, even when it does not connect to the database:

```bash
export LIBRORY_DATABASE_URL="Host=localhost;Database=librory;Username=postgres;Password=postgres"
```

In PowerShell, use `$env:LIBRORY_DATABASE_URL = "..."`.

After you change an entity or its EF configuration, add a migration and commit the generated files:

```bash
dotnet ef migrations add <Name> --project src/Librory.Infrastructure --startup-project src/Librory.Api --output-dir Persistence/Migrations
```

Check that the model and migrations match:

```bash
dotnet ef migrations has-pending-model-changes --project src/Librory.Infrastructure --startup-project src/Librory.Api
```

## Documentation

Update the documents that your change affects:

| Change | Update |
| --- | --- |
| Endpoint added or changed | [API Reference](docs/api-reference.md) |
| Configuration key added or changed | [Deployment](docs/deployment.md), and the README table if it matters locally |
| Story finished or its scope changed | [Story Progress](docs/story-progress.md) |
| New story | A file in `docs/stories/` based on the [template](docs/stories/story-template.md), plus the [index](docs/stories/README.md) |

`docs/devlog/` and `docs/superpowers/` are dated records of past work. Leave them as they were written.

## Secrets

This repository is public. Keep keys and connection strings in user secrets or environment variables, never in
`appsettings.json`.

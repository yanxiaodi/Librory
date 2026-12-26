# Librory

Family-aware second-hand book assistant: .NET 10 API, PostgreSQL, React web app. See [README.md](README.md) for setup
and layout, and [CONTRIBUTING.md](CONTRIBUTING.md) for the workflow, migrations and which docs to update.

## Commands

```bash
dotnet build
dotnet test tests/Librory.Domain.Tests         # fast, no Docker
dotnet test tests/Librory.Application.Tests    # fast, no Docker
dotnet test tests/Librory.Api.Tests            # needs Docker running
dotnet test tests/Librory.Domain.Tests --filter "FullyQualifiedName~WishlistItemTests"

# from src/Librory.Web
npm run lint
npm run test:run
npm run test:run -- src/pages/ScansPage.test.tsx
npm run build                                  # includes type checking
npm run test:e2e                               # real API and browser; needs LIBRORY_DATABASE_URL
```

## Rules

- Scope every family-owned query by `ICurrentFamilyContextAccessor.Current`. Another family's data is a `404`.
- Admin-only actions must check the member's role and active flag in the database, not only the cookie claims.
- Business rules belong on `Librory.Domain` entities. Endpoints validate input, call the domain or a service, and map to
  a type in `Librory.Api/Contracts`.
- An entity or EF configuration change needs a migration in `Librory.Infrastructure/Persistence/Migrations`.
- Tests that exercise endpoints or queries use real PostgreSQL through `PostgresTestDatabase`. The in-memory provider is
  only for the EF model checks in `LibroryDbContextModelTests`.
- The web app calls the API with relative URLs. A new top-level API path needs a proxy entry in
  `src/Librory.Web/vite.config.ts`.
- Style web components with the theme CSS variables, such as `var(--text-primary)`, so all four themes keep working.
- Put interface text in both `src/Librory.Web/src/i18n/en.ts` and `zh.ts`, and read it with `useLanguage()`. Keep error keys,
  not error text, in component state.
- The repository is public. Never commit secrets.

## Gotchas

- Enums are serialized as numbers: `PreferredLanguage` is `0` English, `1` Chinese; `MemberRole` is `0` Member, `1` Admin.
  The web app mirrors them in `src/Librory.Web/src/lib/apiEnums.ts`. Use numbers in test mocks too.
- Migrations run on startup only in Development.
- `/dev/*` endpoints exist only in Development and are not proxied by Vite. Call them on port 5178.
- Without Azure OpenAI settings, recognition jobs succeed with zero candidates and log a warning.
- `docs/prd.md`, `docs/story-map-mvp.md` and `docs/stories/` describe intent. Check the code and `docs/story-progress.md`
  for what exists.
- `docs/devlog/` and `docs/superpowers/` are historical. Do not update them to match current code.

# Librory

Librory is a family-aware assistant for hunting second-hand books. Photograph a shelf in a charity shop, and Librory
recognizes the books, looks up their metadata, warns you about titles your family already owns, and saves what you buy
into the family library.

It is a mobile-first web app backed by an ASP.NET Core API and PostgreSQL.

## Status

The project is in active development and has no release yet.

| Area | State |
| --- | --- |
| Google and Microsoft sign-in, families, members, invitation links | Working in API and web |
| Shelf photo capture, AI book recognition, candidate correction | Working in API and web |
| Scan-to-purchase flow with duplicate warnings | Working in API and web |
| Recommendation profiles per family member | Working in API and web |
| Family wishlist, from adding a book to buying it | Working in API and web |
| Manual book intake | API only, no web screens yet |
| Family library list, search and book details | Working in API and web |
| Personalized recommendations | Working in API and web, from saved preferences and, when configured, AI |
| English and Chinese UI | Working in API and web |

See [Story Progress](docs/story-progress.md) for the detailed breakdown.

## Tech stack

- **API:** .NET 10, ASP.NET Core minimal APIs, EF Core, PostgreSQL
- **AI recognition:** Microsoft Agent Framework with an Azure OpenAI vision model
- **Book metadata:** Google Books
- **Web:** React 19, TypeScript, Vite, Tailwind CSS
- **Local orchestration:** Aspire, with Seq for logs

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js](https://nodejs.org/) 22.13+ or 24+
- [Docker](https://www.docker.com/), running. Aspire uses it for PostgreSQL and Seq, and the API tests use it for PostgreSQL.

### Run the app

```bash
git clone https://github.com/yanxiaodi/Librory.git
cd Librory
npm install --prefix src/Librory.Web
dotnet run --project src/Librory.AppHost
```

If your browser does not trust the .NET development certificate, run `dotnet dev-certs https --trust` once.

| Service | URL |
| --- | --- |
| Web app | http://localhost:5180 |
| API | http://localhost:5178 |
| API explorer (Scalar) | http://localhost:5178/scalar |
| Seq logs | http://localhost:5341 |
| Aspire dashboard | https://localhost:17100 (use the login link printed in the console) |

The API applies database migrations on startup in Development, so there is no separate database step.

### Sign in without Google or Microsoft

The login page only offers the real providers. To skip them locally, open the API explorer at
http://localhost:5178/scalar, send `POST /dev/bootstrap`, then open http://localhost:5180/app/home in the same browser.
The cookie is shared because both run on `localhost`.

This signs you in as `Demo Admin`. That identity has no linked user account, so listing, creating and switching
families, and accepting invitations, return `401`. Use a real provider to test those.

### Optional configuration

The app starts without any of these. Set them as user secrets on the API project, never in `appsettings.json`:

```bash
dotnet user-secrets --project src/Librory.Api set "GoogleBooks:ApiKey" "<key>"
```

| Keys | Enables | Without it |
| --- | --- | --- |
| `Authentication:Google:ClientId`, `Authentication:Google:ClientSecret` | Google sign-in | Google sign-in fails |
| `Authentication:Microsoft:ClientId`, `Authentication:Microsoft:ClientSecret` | Microsoft sign-in | Microsoft sign-in fails |
| `AgentFramework:AzureOpenAI:Endpoint`, `:ApiKey`, `:DeploymentName` | Book recognition from photos, and AI recommendations | Recognition returns no candidates, and recommendations use rules only |
| `GoogleBooks:ApiKey` | Reliable metadata lookup | Anonymous requests, which may be limited or rejected |

[Deployment](docs/deployment.md) describes every setting. To test the camera on a phone, see
[Mobile Debugging With Dev Tunnel](docs/mobile-debugging-with-devtunnel.md).

## Tests

```bash
dotnet test                              # Docker must be running
npm run test:run --prefix src/Librory.Web
```

## Repository layout

```text
src/
  Librory.Domain/           Entities and business rules, no dependencies
  Librory.Application/      Use cases, DTOs and service interfaces
  Librory.Infrastructure/   EF Core, AI recognition, Google Books, photo storage
  Librory.Api/              HTTP endpoints, contracts and authentication
  Librory.ServiceDefaults/  Logging and health endpoint
  Librory.AppHost/          Aspire host for local development
  Librory.Web/              React web app
tests/                      Domain, application and API tests
docs/                       Product, architecture and API documentation
static-prototypes-v2/       Static HTML prototypes of the four visual themes
```

## Documentation

- [Documentation index](docs/README.md)
- [Product requirements](docs/prd.md) and [MVP scope](docs/mvp-scope.md)
- [Architecture](docs/architecture.md) and [data model](docs/data-model.md)
- [API reference](docs/api-reference.md)
- [Contributing](CONTRIBUTING.md)

## License

[MIT](LICENSE)

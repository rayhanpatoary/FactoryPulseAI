# Web monitoring dashboard

The Angular client in `src/FactoryPulse.Web` shows simulated machine status, live telemetry, and persisted alarm and measurement history. The dashboard, machine catalogue and detail, alarms, history, and settings are routable views. The shell keeps connection status and language controls visible across those views.

## Local development

Use Node.js 24, npm, and the .NET SDK pinned in `global.json`. Follow these commands in PowerShell from the repository root. If using the workspace-local Windows SDK, substitute `./.dotnet/dotnet.exe` for `dotnet`. Provision a local account after applying the migrations and before opening the dashboard. Omit the simulation override or set it to `false` to run with the stored machine data alone. [Account provisioning](AUTHENTICATION.md)

```powershell
dotnet restore FactoryPulse.Backend.slnf
dotnet build FactoryPulse.Backend.slnf --no-restore
dotnet tool restore
dotnet ef database update --project src/FactoryPulse.Infrastructure --startup-project src/FactoryPulse.Api --context FactoryPulseDbContext
dotnet dev-certs https --trust
$env:Simulation__Enabled = 'true'
dotnet run --project src/FactoryPulse.Api --launch-profile "FactoryPulse.Api (HTTPS)" --no-build
```

In a second terminal, start Angular and open `http://localhost:4200`. Node uses the operating system certificate store for the local development proxy. If you manage trust per process, set `NODE_EXTRA_CA_CERTS` to a PEM containing the trusted public development certificate before running `npm start`.

```powershell
Set-Location src/FactoryPulse.Web
npm ci
npm start
```

The proxy forwards relative `/api` and `/hubs` requests to `https://localhost:7161` and supports WebSocket upgrades. It translates the browser Origin only for the expected loopback Angular host and origin. The API retains its same-origin validation. TLS verification remains enabled.

## Client architecture

Standalone, lazy-loaded routes use Angular Material controls and a shared responsive shell. Typed REST calls use `HttpClient`. Request streams use RxJS cancellation when a route or filter changes. The dashboard uses the catalogue, each machine's latest reading, and a paginated active alarm summary. The History view requests one persisted page at a time and converts local date input to the API's inclusive UTC lower bound and exclusive upper bound.

The SignalR client registers the monitoring handlers before starting its connection. The monitoring store merges the latest samples per machine by UTC timestamp, including fractional precision. After reconnecting, it refreshes REST snapshots and retains readings that are newer than the stored response. Alarm events trigger a refresh of authoritative REST data. Machine detail combines a REST page with a maximum of 120 unique recent samples and renders three Chart.js views. The history table remains available as a text alternative.

Runtime English and German dictionaries are provided through ngx-translate. Numbers, times, and chart labels use the selected locale. The client stores only the language preference and leaves machine codes and alarm codes intact.

## Deployment settings

The production client build is written to `src/FactoryPulse.Web/dist/browser`. A host must serve SPA routes from `index.html` and forward the API paths on the same HTTPS origin. If the production hub is disabled, authenticated REST views continue to work and the shell shows the connection state.

Provision a local account before opening the dashboard. The login page establishes the server cookie session, and the protected shell starts REST and SignalR after authentication. The API derives acknowledgement permissions from the current role. [Provisioning and session behavior](AUTHENTICATION.md)

## Verification

From `src/FactoryPulse.Web`, run the following. The default Playwright suite uses deterministic API responses and starts its own frontend server when one is not already running.

```powershell
npm ci
npm run lint
npm run format:check
npm run build
npm test
npx --no-install playwright install chromium
npm run e2e
```

For a real backend run, configure an isolated test account and use the live Playwright instructions in the authentication guide. [Testing authenticated live monitoring](AUTHENTICATION.md)

[Monitoring REST contracts](MONITORING-API.md) · [Alarm contracts](ALARMS.md) · [Real-time delivery](REALTIME.md)

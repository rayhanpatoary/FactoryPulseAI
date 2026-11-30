# FactoryPulse AI

[Deutsch](README.de.md)

**Industrial Monitoring, Diagnostics & Intelligent Quality Inspection Platform**

FactoryPulse AI is designed to bring machine readings, equipment status, and alarms together for condition monitoring and fault diagnosis. It is intended for industrial software engineers, maintenance teams, equipment operators, and manufacturing quality teams who need a shared view of operating history and faults. The product direction includes camera-based inspection and manufacturing analytics.

## Current capabilities

- **Status API.** ASP.NET Core exposes process liveness and application status, with an OpenAPI document in Development.
- **Machine data model.** Domain rules validate machines, timestamped readings, and alarms. Alarm acknowledgement preserves the first acknowledgement time.
- **Simulated acquisition.** An opt-in simulator generates repeatable telemetry for three CNC profiles and writes the latest readings to SQLite in batches.
- **Machine monitoring API.** Read the machine catalog, status counts, latest readings, and paginated history with UTC date filters. [Endpoints and examples](docs/architecture/MONITORING-API.md)
- **Alarm management.** Configurable temperature and vibration rules detect and resolve abnormal conditions. REST endpoints expose active alarms and history. [Alarm settings and endpoints](docs/architecture/ALARMS.md)
- **Real-time monitoring.** SignalR streams live readings and committed alarm updates to signed-in users. Production streaming requires explicit opt-in. [Hub and event contracts](docs/architecture/REALTIME.md)
- **Web dashboard.** The English and German Angular client shows machine status, telemetry charts, alarms, and paginated measurement history. [Web setup and requirements](docs/architecture/WEB.md)
- **SQLite persistence.** EF Core stores machine records, readings, and alarms with indexed relationships and explicit schema migrations.

## Architecture and technology

The solution is a modular monolith on .NET 10. Its four production projects keep domain rules independent of storage and HTTP delivery.

| Project | Responsibility |
| --- | --- |
| `FactoryPulse.Domain` | Machine, reading, and alarm models and validation |
| `FactoryPulse.Application` | Use cases and boundary contracts, including application status |
| `FactoryPulse.Infrastructure` | EF Core 10 and SQLite mappings, migrations, and history queries |
| `FactoryPulse.Api` | ASP.NET Core endpoints, configuration, dependency injection, and OpenAPI |

The simulator implements the application's machine data-source contract. The module boundaries support future data-source adapters, web and desktop clients, and the later extraction of analytics services. [System architecture](docs/architecture/ARCHITECTURE.md)

## Getting started

Use the .NET 10 SDK specified in [global.json](global.json), currently 10.0.404 with patch roll-forward within its feature band. Run the commands from the repository root in PowerShell. If the SDK is installed under `.dotnet/` on Windows, use `.\.dotnet\dotnet.exe` in place of `dotnet`.

```powershell
dotnet restore FactoryPulse.Backend.slnf
dotnet build FactoryPulse.Backend.slnf --no-restore
```

To initialize SQLite, restore the repository-local EF tool and apply the migration explicitly. The database directory must be writable. [Database and migration guide](docs/architecture/DATABASE.md)

```powershell
dotnet tool restore
dotnet ef database update --project src/FactoryPulse.Infrastructure --startup-project src/FactoryPulse.Api --context FactoryPulseDbContext
```

Trust the ASP.NET Core development certificate if needed, then start the HTTPS profile. For the IDE workflow, use Visual Studio 2026 with the ASP.NET and web development workload. Open [FactoryPulseAI.slnx](FactoryPulseAI.slnx), set `FactoryPulse.Api` as the startup project, select **FactoryPulse.Api (HTTPS)**, and press **F5**.

```powershell
dotnet dev-certs https --trust
dotnet run --project src/FactoryPulse.Api --launch-profile "FactoryPulse.Api (HTTPS)" --no-build
```

| Local endpoint | Purpose |
| --- | --- |
| `https://localhost:7161/health` | API process liveness |
| `https://localhost:7161/api/status` | Instance name, simulation mode, and UTC observation time |
| `https://localhost:7161/openapi/v1.json` | OpenAPI document in Development |

Provision a local account, then start the API and open a second terminal for the dashboard. Use Node.js 24 and sign in at `http://localhost:4200`. [Account provisioning](docs/architecture/AUTHENTICATION.md) · [Dashboard setup](docs/architecture/WEB.md)

```powershell
Set-Location src/FactoryPulse.Web
npm ci
npm start
```

## Run with Docker Compose

Docker Compose serves the dashboard at `https://localhost:8443` and keeps the API on a private network. Prepare a local TLS certificate, apply the migrations, and provision an account before starting the services. [Container setup and operations](docs/architecture/CONTAINERS.md)

## Windows desktop client

The WPF client provides English and German monitoring views for machine status, telemetry and alarms. Access to protected live data requires a native sign-in flow on the backend. [Desktop setup and testing](docs/architecture/DESKTOP.md)

## Configuration and security

ASP.NET Core loads defaults from `appsettings.json` and validates typed settings at startup. Override `Database__Path` to select a writable SQLite file, `ApplicationStatus__InstanceName` to name the instance, and `AllowedHosts` to configure accepted host names. Use .NET User Secrets for development credentials and protected environment variables or a secret provider for deployments. Keep credentials out of version control.

After applying the database migration, set `Simulation__Enabled=true` before starting the API to record simulated readings. [Simulator setup and settings](docs/architecture/SIMULATION.md)

The `AlarmDetection` settings control trigger and clear limits. Users with the Operator or Administrator role can acknowledge alarms. [Alarm thresholds](docs/architecture/ALARMS.md) · [Access policies](docs/architecture/AUTHENTICATION.md)

## Testing and quality assurance

xUnit tests exercise domain rules, the HTTP pipeline through WebApplicationFactory, and migrations and queries against isolated SQLite databases. Microsoft.Testing.Platform runs the suite, and Coverlet collects coverage. Central package version management, nullable reference types, .NET analyzers, and `dotnet format` support consistent builds. [Engineering requirements](docs/REQUIREMENTS.md)

```powershell
dotnet test --solution FactoryPulse.Backend.slnf --no-build --coverlet
dotnet format FactoryPulse.Backend.slnf --verify-no-changes --no-restore
```

## Implementation status

| Capability | Status |
| --- | --- |
| Application status, liveness, and Development OpenAPI | Implemented |
| Machine, reading, and alarm models and SQLite persistence | Implemented |
| Simulated machine telemetry and batch storage | Implemented |
| Read-only machine catalog, status summary, and telemetry API | Implemented |
| Temperature and vibration alarms, lifecycle, and REST queries | Implemented |
| Authenticated SignalR stream for telemetry and alarm updates | Implemented with explicit Production opt-in |
| Identity cookie sessions and role-based access | Implemented |
| Angular monitoring dashboard with English and German localization | Implemented |
| Docker Compose stack with persistent SQLite and session keys | Implemented |
| GitHub Actions validation for the API, web client, desktop client, and containers | Configured |
| WPF operator interface | Implemented. Native authenticated access pending |
| Quality inspection, predictive analytics, and deployment automation | Planned |

## Roadmap

- **Telemetry and diagnostics.** Evaluate OPC UA for read-only data acquisition and support additional sources through plugins.
- **Operator interfaces.** Add a supported native sign-in flow for Windows desktop monitoring.
- **Inspection and analytics.** Add camera-based quality inspection with OpenCV and evaluate predictive maintenance with ML.NET.
- **Deployment and operations.** Evaluate Kubernetes for orchestration.

[Initial architecture decision](docs/adr/0001-initial-architecture.md)

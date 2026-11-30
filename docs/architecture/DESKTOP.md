# Windows desktop monitoring

FactoryPulse Desktop is a native WPF client for the FactoryPulse AI monitoring API. It targets `net10.0-windows`. The dashboard, machine catalogue, machine details, alarm list, history and settings use the same monitoring concepts as the web client. The desktop app accesses monitoring data over HTTPS.

## Architecture

The WPF application is the composition root. The .NET Generic Host configures options, logging and service lifetimes. `HttpClientFactory` creates a typed REST client, and one SignalR adapter owns the hub connection. CommunityToolkit.Mvvm provides presentation properties and async commands. The project has its own transport DTOs and references no backend implementation projects. Page templates bind to ViewModels and reuse WPF styles, localized labels and virtualized grids.

The dashboard fetches the machine inventory, status summary, active-alarm page and latest readings. Latest-reading fetches use up to four concurrent requests. The alarm count displays `25+` when another active-alarm page exists. The detail view shows metadata, telemetry charts, recent readings and the first page of related alarms. The Alarms view provides active and historical records, machine and severity filters, and pagination. History pages hold a fixed upper time bound until the filter changes. Local date selections convert to UTC range boundaries.

REST supplies the authoritative snapshot. The SignalR adapter handles `MachineReadingUpdated` and invalidates alarm views on `AlarmOpened`, `AlarmResolved` and `AlarmAcknowledged`. Reconnection triggers a REST refresh. The UI marshals live callbacks through the WPF Dispatcher. Timestamp comparisons preserve a live reading that arrives while an older REST response is in flight. The selected machine retains at most 120 samples in chronological order. Three WPF charts render temperature, vibration and speed from the bounded collection.

## Authentication

The current API protects monitoring REST routes and the hub with same-origin browser cookie sessions. It provides no supported native sign-in flow. The desktop app reports the authentication requirement, clears protected state on authorization failures and leaves alarm acknowledgement unavailable. Its application transport uses normal TLS certificate validation. The web client remains the supported way to sign in and acknowledge alarms with a permitted role. [Backend authentication](AUTHENTICATION.md) · [Desktop architecture decision](../adr/0008-native-monitoring-client.md)

## Configuration and language

The app reads `appsettings.json` beside its executable. Use environment variables or command-line configuration to override deployment settings.

| Setting | Default | Purpose |
| --- | --- | --- |
| `Desktop__ApiBaseUrl` | `https://localhost:7161/` | HTTPS origin for REST and SignalR. Use `https://localhost:8443/` for a local Compose stack |
| `Desktop__HubPath` | `hubs/monitoring` | Relative hub path under the configured HTTPS origin |
| `Desktop__TimeoutSeconds` | `10` | Timeout for REST requests and the initial hub connection |
| `Desktop__ReconnectSeconds` | `5` | Base delay for bounded SignalR reconnection attempts |
| `Desktop__Language` | `en` | Initial language before a preference is saved |
| `Logging__LogLevel__Default` | `Warning` | Minimum log level |

Use a hostname and certificate trusted by Windows. English and German labels come from embedded resources. Switching language updates the interface, number formatting and local-time display at runtime. The app stores only the preferred language in `%LOCALAPPDATA%/FactoryPulseAI/Desktop/language.txt`.

## Build and run

Use Windows with the [.NET 10 SDK selected by global.json](../../global.json). In Visual Studio Community 2026, install **.NET desktop development** and the **.NET 10** component. Open [FactoryPulseAI.slnx](../../FactoryPulseAI.slnx), right-click **FactoryPulse.Desktop** in Solution Explorer, select **Set as Startup Project**, then press **F5**. Start the API separately if you want to verify desktop connectivity. [Visual Studio prerequisites](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/get-started/create-app-visual-studio)

```powershell
dotnet restore FactoryPulseAI.slnx
dotnet build FactoryPulseAI.slnx --no-restore
dotnet run --project src/FactoryPulse.Desktop --no-build
```

## Testing

Run the desktop test project on Windows. Its transport and ViewModel tests use deterministic fixtures. The Windows CI job builds with warnings as errors, runs desktop unit tests and verifies formatting. Backend CI continues using the backend-only solution filter.

```powershell
dotnet test --project tests/FactoryPulse.Desktop.UnitTests --no-build
```

To include the WPF UI Automation smoke test, run from an interactive Windows desktop. It exercises the real window, the machine grid and charts, page navigation, localization, resizing and the offline message with controlled data. Hosted CI leaves this test disabled.

```powershell
$env:FACTORYPULSE_DESKTOP_UI_TESTS = '1'
dotnet test --project tests/FactoryPulse.Desktop.UnitTests --no-build
Remove-Item Env:FACTORYPULSE_DESKTOP_UI_TESTS
```

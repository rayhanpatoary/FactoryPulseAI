# ADR 0008 — Keep the native monitoring client at the API boundary

**Status:** Accepted

WPF hosts a separate Windows client for FactoryPulse AI. The client owns native presentation, localization and connection state. Use the existing REST and SignalR contracts through desktop-specific transport records so the desktop host can evolve separately from the backend implementation and SQLite.

Start with the REST snapshot and reconcile live telemetry by sample time. Refresh the snapshot after reconnecting and let the API own alarm lifecycle state. The live buffer holds only the selected machine's recent samples.

Native authenticated access requires a backend-supported sign-in flow. Keep browser cookie sessions within the web client until the backend offers a supported native mechanism. The Windows CI job owns desktop build and unit validation, while the backend solution filter remains cross-platform. [Desktop operations](../architecture/DESKTOP.md)

# ADR 0007 — Run the web client and API with Docker Compose

**Status:** Accepted

Use a non-root Nginx container as the HTTPS entry point and a single non-root ASP.NET Core API on a private network. The same browser origin serves Angular, REST, and SignalR so the existing cookie and antiforgery boundaries apply. Only Nginx can supply trusted forwarding headers, and the API has no published port. The local entry point binds to loopback and requires a development certificate.

Mount separate named volumes for SQLite and the Data Protection key ring. This preserves monitoring data, users, and readable session tickets across container recreation. Run schema migrations as an explicit API image command before startup. The runtime therefore uses the same EF Core model and configuration as the service and can omit the SDK. See the [container deployment guide](../architecture/CONTAINERS.md).

# Docker and Docker Compose

Compose runs one ASP.NET Core API and one Nginx instance serving the Angular production build. The only published port binds to IPv4 loopback. The API listens on port 8080 on a private bridge network. Nginx preserves the original host and request body, overwrites the forwarded scheme and client address, and proxies `/api/*` and `/hubs/*` on the same HTTPS origin. The API trusts one proxy address on that network. Nginx resolves the API service through Docker DNS and allows WebSocket upgrades with a 90-second upstream inactivity timeout. Angular routes fall back to `index.html`, which revalidates on each request. Fingerprinted JavaScript and CSS can be cached for one year.

## Local setup

Use a running Linux Docker engine, a Docker Compose plugin with `up --wait` support, and the .NET SDK from [global.json](../../global.json) to create the local TLS certificate. Run from the repository root in PowerShell.

```powershell
Copy-Item .env.example .env
New-Item -ItemType Directory -Force .local/containers/tls | Out-Null
dotnet dev-certs https --trust --export-path .local/containers/tls/localhost.pem --format PEM --no-password
docker compose build
docker compose run --rm --no-deps api migrate-database
docker compose run --rm --no-deps api check-database
Read-Host 'Administrator password' -MaskInput |
    docker compose run --rm --no-deps -T api provision-user local-admin Administrator
docker compose up -d --wait
docker compose ps
docker compose logs -f
```

Open `https://localhost:8443` and sign in. The certificate export writes `localhost.pem` and `localhost.key`. If Linux file permissions prevent the container from reading the key, keep the host directory private and grant read permission to the web container's user (UID 101) or a dedicated group it belongs to. Hosts that cannot trust .NET development certificates through the command need to trust the local certificate in their browser or workstation trust store. Keep certificate verification enabled. The existing `http://localhost:4200` workflow is for the separate Angular development server. Compose serves the browser entry point over HTTPS.

Use `docker compose down` to stop and remove the containers and networks. The named volumes persist. The example environment enables simulation and leaves the Production SignalR opt-in off. Set `FACTORYPULSE_REALTIME_ALLOW_PRODUCTION=true` locally to exercise the authenticated live stream. REST supplies the dashboard when the stream is unavailable.

## Configuration and operations

| Settings | Purpose |
| --- | --- |
| `FACTORYPULSE_WEB_PORT`, `FACTORYPULSE_TLS_DIR` | Loopback port and directory holding the two TLS files |
| `FACTORYPULSE_ALLOWED_HOSTS`, `FACTORYPULSE_ENVIRONMENT` | ASP.NET Core host allowlist and environment |
| `FACTORYPULSE_PROXY_ADDRESS`, `FACTORYPULSE_BACKEND_SUBNET`, `FACTORYPULSE_BACKEND_POOL` | Trusted Nginx IP, private CIDR, and dynamic address pool. Keep the proxy in the subnet and outside the pool |
| `FACTORYPULSE_DATABASE_PATH` | SQLite file path inside `/var/lib/factorypulse/data` |
| `FACTORYPULSE_SIMULATION_ENABLED`, `FACTORYPULSE_SAMPLING_INTERVAL`, `FACTORYPULSE_PERSISTENCE_INTERVAL` | Simulation and batch write configuration |
| `FACTORYPULSE_REALTIME_ENABLED`, `FACTORYPULSE_REALTIME_ALLOW_PRODUCTION` | SignalR availability and explicit Production opt-in |
| `FACTORYPULSE_SESSION_MINUTES`, `FACTORYPULSE_LOG_LEVEL` | Cookie lifetime and minimum application log level |

For other supported ASP.NET Core options, supply double-underscore environment keys on the API service through a deployment override. Compose uses `.env` for substitution. The `database` volume stores SQLite and its journal files, and the separate `keys` volume stores the Data Protection key ring. Both are accessible to the API runtime UID 1654. Retain the key ring to keep existing sessions readable. Provision users through stdin as described above and in the [authentication guide](AUTHENTICATION.md).

`docker compose ps` reports container health. The API probes its process liveness over the private network namespace. Nginx probes a loopback-only HTTP listener inside its container. Check schema separately with `check-database`, which exits nonzero when migrations are pending. Use `docker compose logs --tail 100 api web` for startup errors and proxy status codes. Nginx access logs omit query strings to protect SignalR connection tokens. A TLS startup error usually means a missing, malformed, or unreadable certificate file. If the API is healthy but Nginx returns 400, verify the public hostname and trusted proxy address.

## Back up and migrate

Stop the API before taking a consistent copy. Store backups securely because they can contain Identity data and active session key material. Run these commands before upgrading an existing installation and keep the backup outside ephemeral containers.

```powershell
docker compose stop web api
New-Item -ItemType Directory -Force .local/containers/backup/database, .local/containers/backup/keys | Out-Null
docker compose cp api:/var/lib/factorypulse/data/. .local/containers/backup/database
docker compose cp api:/var/lib/factorypulse/keys/. .local/containers/backup/keys
docker compose build
docker compose run --rm --no-deps api migrate-database
docker compose run --rm --no-deps api check-database
docker compose up -d --wait
```

The copy includes any SQLite WAL or journal files present after shutdown. If a migration fails, leave the API stopped, inspect the migration error and backup, and recover the complete database directory while the API remains stopped. Review any persistent EF migration lock before retrying. Avoid deleting named volumes to recover from an error. Test the restore procedure with a separate project and volume before using it on a deployment.

## Deployment and verification

Use a certificate issued for the deployment hostname and protect the mounted private key. Bind externally only through a controlled edge, configure the expected hosts, and retain the private API network and restricted forwarding trust. If a separate edge terminates TLS, preserve a verified TLS connection to Nginx or adapt the proxy chain and trust model explicitly. [ASP.NET Core proxy guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

Restrict volume and backup access at the host level. The file-backed key ring has container filesystem protection. Where the threat model requires encryption at rest, protect the storage with an encrypted volume or configure a managed Data Protection key encryptor.

Run one API instance with SQLite. The Compose file provides local orchestration and no high-availability or managed certificate renewal. Review base-image and application dependency advisories before promoting images. Use `docker compose build --pull` when refreshing base images.

With Node.js 24, Bash, OpenSSL 3 and local Docker available, run `npm ci --prefix src/FactoryPulse.Web` and `bash tests/containers/smoke.sh`. The script uses a separate Compose project, loopback port 18443 and private subnet `172.30.74.0/28`. Set `FACTORYPULSE_SMOKE_PORT` if that loopback port is occupied. The script removes its own containers and volumes when it exits.

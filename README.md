# Secuvara

Secuvara is a free, self-hosted security detector for small companies. It watches a Windows or Linux server for signs of an attack and explains what it found, with the evidence.

> **Status: early development.** Secuvara detects password attacks, suspicious web requests and changes of the network gateway on the machine it runs on. There is no mail or installer yet, and it has not been tested against real attacks, so do not rely on it to protect anything.

## How it works

| Program | Job |
|---|---|
| `secuvara-sensor` | Reads the operating system's logs and network state. Runs with high privileges and opens no network port. |
| `secuvara-server` | Detects attacks and stores incidents. Serves the web panel. Will send mail. |
| `secuvara` | The command line interface. |

They talk over gRPC on a named pipe (Windows) or a Unix domain socket (Linux). Only the service account and administrators or root can connect.

## What it detects

| Rule | Meaning | Severity |
|---|---|---|
| `AUTH-001` | Many failed logins from one source | Medium |
| `AUTH-002` | One source tried many different accounts | High |
| `AUTH-003` | Successful login after many failures | Critical |
| `WEB-001` | A known scanning tool visited the website | Low |
| `WEB-002` | One source is searching for hidden pages | Medium |
| `WEB-003` | Attempted SQL injection | Medium |
| `WEB-004` | Attempted access to files outside the website | Medium |
| `WEB-005` | A sensitive file may be public | High |
| `ARP-001` | The gateway answers with unapproved hardware | High |
| `ARP-002` | Another device uses the hardware address of the gateway | High |
| `ARP-003` | An address keeps moving between devices | Medium |
| `SELF-001` | The sensor or one of its data sources stopped working | High |
| `SELF-002` | The Windows security log was cleared | Critical |

The exact thresholds are in [rules](rules). Alerts about the same source become one incident:

```bash
secuvara incidents list
secuvara incidents show 1
```

Logins are read from the Security event log on Windows and from the OpenSSH messages in the systemd journal on Linux. Both require administrator rights or root.

### Web server logs

Access logs of nginx, Apache (common and combined format) and IIS (W3C) are found in their usual folders. For other folders, add them to `secuvara.json` (see below for its location) and restart the sensor. `*` may stand for any part of a name, and rotated files are found by themselves:

```json
{
  "sensor": {
    "webLogs": {
      "nginx": ["/var/www/*/logs/access.log"]
    }
  }
}
```

Behind a reverse proxy, every request seems to come from the proxy. Name the proxies you trust, so that the visitor is taken from `X-Forwarded-For`:

```bash
secuvara config set web.trustedProxies "10.0.0.1, 10.0.1.0/24"
```

Values in the query of an address are replaced before they are stored, unless they are the attack itself.

### Gateway

Secuvara learns which hardware (MAC address) answers for the gateway, but does not trust it until somebody approves it. Approve backups as well, otherwise a failover looks like an attack:

```bash
secuvara network show
secuvara network approve 192.168.1.1 00:1a:2b:3c:4d:5e
```

**Known limits**

- Windows does not always record the address of a failed logon. Such failures are counted together for the whole machine, and a later successful login cannot be linked to them.
- Web attacks are recognized by the address of a request. Data sent in its body is not in the logs, and the logs do not show whether an attack worked.
- IIS writes its log with a delay, so its events arrive up to a minute late.
- Rotated logs may be compressed with gzip. Other formats are not read. With `copytruncate`, `logrotate` itself loses the lines written while it copies.
- Only IPv4 neighbors in the network segment of this machine are visible. An attack between two other devices usually is not.
- On Linux, only SSH logins are covered, and only on systems that use the systemd journal.
- Failed SSH public keys are ignored, because ordinary clients try several keys.

## Web panel

The panel shows incidents with their evidence, the network, what Secuvara can and cannot see, rules, settings, users and an audit log. It is available in English and Turkish, with a light and a dark theme.

There is no default password. Create the first administrator with a code that only an administrator or root of the machine can request, then open the address it prints:

```bash
secuvara user setup-code
```

| Role | May |
|---|---|
| Viewer | See incidents, without log excerpts |
| Analyst | Also see evidence, change the status of incidents, write notes and approve gateways |
| Administrator | Also manage settings, rules and users, and read the audit log. Requires an authenticator app. |

The panel listens on `http://127.0.0.1:8470`. To change that, create `/etc/secuvara/secuvara.json` or `%ProgramData%\Secuvara\config\secuvara.json` and restart the server:

```json
{
  "panel": {
    "address": "0.0.0.0",
    "port": 8470,
    "certificatePath": "/etc/secuvara/certificate.pem",
    "certificateKeyPath": "/etc/secuvara/key.pem",
    "hostNames": ["secuvara.example.com"]
  }
}
```

The server refuses to start on any other address than the machine itself without a certificate. Environment variables such as `SECUVARA_PANEL__PORT` win over the file.

Everything else can be changed while the server runs, in the panel or on the command line:

```bash
secuvara config show
secuvara config set retention.incidents 90
secuvara rules disable AUTH-002
secuvara user disable alice
```

## Architecture

The server follows Clean Architecture: `Domain` ← `Application` ← `Infrastructure` ← `Server`. The allowed project references are enforced by tests.

## Development

Requires the .NET 10 SDK and Node.js 24. Build the web panel first, because the server includes it.

```bash
cd web && npm ci && npm run build && cd ..
dotnet build
dotnet test
```

`npm run e2e` in the folder `web` tests the panel in a browser. Set `BROWSER_CHANNEL` to `chrome` or `msedge` to use an installed one. `npm run dev` serves the panel with live reload and passes requests on to a running server.

Run the programs in separate terminals. The commands below are for Linux; on Windows, use a pipe name such as `secuvara-dev` as the endpoint and `src/Secuvara.Sensor.Windows` as the sensor.

```bash
export SECUVARA_IPC_ENDPOINT=/tmp/secuvara-dev/server.sock
export SECUVARA_DATA_DIRECTORY=/tmp/secuvara-dev-data
dotnet run --project src/Secuvara.Server
dotnet run --project src/Secuvara.Sensor.Linux
dotnet run --project src/Secuvara.Cli -- status
```

Every command prints the same information for scripts with `--json`.

After changing what is stored, create a migration:

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/Secuvara.Infrastructure -o Storage/Migrations
```

| Exit code | Meaning |
|---|---|
| 0 | Success |
| 1 | The server reported an error |
| 2 | Wrong usage |
| 3 | Permission denied |
| 4 | The server cannot be reached |
| 5 | A value is not valid |
| 6 | There is no such incident, rule, setting, gateway or user |

## License

[MIT](LICENSE)

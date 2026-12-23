# Secuvara

Secuvara is a free, self-hosted security detector for small companies. It watches a Windows or Linux server for signs of an attack and explain what it found, with the evidence.

> **Status: early development.** Secuvara detects password attacks on the machine it runs on. There is no web panel, mail or installer yet, and it has not been tested against real attacks, so do not rely on it to protect anything.

## How it works

| Program | Job |
|---|---|
| `secuvara-sensor` | Reads the operating system's logs and network state. Runs with high privileges and opens no network port. |
| `secuvara-server` | Detects attacks and stores incidents. Will serve the web panel and send mail. |
| `secuvara` | The command line interface. |

They talk over gRPC on a named pipe (Windows) or a Unix domain socket (Linux). Only the service account and administrators or root can connect.

## What it detects

| Rule | Meaning | Severity |
|---|---|---|
| `AUTH-001` | Many failed logins from one source | Medium |
| `AUTH-002` | One source tried many different accounts | High |
| `AUTH-003` | Successful login after many failures | Critical |
| `SELF-001` | The sensor or one of its data sources stopped working | High |
| `SELF-002` | The Windows security log was cleared | Critical |

The exact thresholds are in [rules](rules). Alerts about the same source become one incident:

```bash
secuvara incidents list
secuvara incidents show 1
```

Logins are read from the Security event log on Windows and from the OpenSSH messages in the systemd journal on Linux. Both require administrator rights or root.

**Known limits**

- Windows does not always record the address of a failed logon. Such failures are counted together for the whole machine, and a later successful login cannot be linked to them.
- On Linux, only SSH logins are covered, and only on systems that use the systemd journal.
- Failed SSH public keys are ignored, because ordinary clients try several keys.

## Architecture

The server follows Clean Architecture: `Domain` ← `Application` ← `Infrastructure` ← `Server`. The allowed project references are enforced by tests.

## Development

Requires the .NET 10 SDK.

```bash
dotnet build
dotnet test
```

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
| 2 | Wrong usage |
| 3 | Permission denied |
| 4 | The server cannot be reached |
| 5 | There is no such incident |
| 6 | The server reported an error |

## License

[MIT](LICENSE)

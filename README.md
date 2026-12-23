# Secuvara

Secuvara is a free, self-hosted security detector for small companies. It will watch a Windows or Linux server for signs of an attack and explain what it found, with the evidence.

> **Status: early development.** The services and the secure connection between them work. There is no attack detection, web panel or installer yet, so do not rely on Secuvara to protect anything.

## How it works

| Program | Job |
|---|---|
| `secuvara-sensor` | Reads the operating system's logs and network state. Runs with high privileges and opens no network port. |
| `secuvara-server` | Will detect attacks, store incidents, serve the web panel and send mail. |
| `secuvara` | The command line interface. |

They talk over gRPC on a named pipe (Windows) or a Unix domain socket (Linux). Only the service account and administrators or root can connect.

The server follows Clean Architecture: `Domain` ← `Application` ← `Server`. The allowed project references are enforced by tests.

## Development

Requires the .NET 10 SDK.

```bash
dotnet build
dotnet test
```

Run the programs in separate terminals. The commands below are for Linux; on Windows, use a pipe name such as `secuvara-dev` as the endpoint and `src/Secuvara.Sensor.Windows` as the sensor.

```bash
export SECUVARA_IPC_ENDPOINT=/tmp/secuvara-dev/server.sock
dotnet run --project src/Secuvara.Server
dotnet run --project src/Secuvara.Sensor.Linux
dotnet run --project src/Secuvara.Cli -- status
```

`secuvara status --json` prints the same information for scripts.

| Exit code | Meaning |
|---|---|
| 0 | Success |
| 2 | Wrong usage |
| 3 | Permission denied |
| 4 | The server cannot be reached |

## License

[MIT](LICENSE)

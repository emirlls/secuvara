# Secuvara

Secuvara is a free, self-hosted security detector for small companies. It watches a Windows or Linux server for signs of an attack and explains what it found, with the evidence.

> **Status: early development.** Secuvara detects password attacks, logins from unfamiliar places, suspicious web requests, misuse of built-in tools and PowerShell, new administrators, services, autostart entries and SSH keys, antivirus alerts and tampering, and changes of the network gateway — on the machine it runs on and on others that [join](#watch-other-machines). It can also read the messages of [routers and firewalls](#routers-and-firewalls). It can notify people by mail or webhook and, if you allow it, block attacking addresses in the firewall. It has not been tested on real servers for a longer time yet, so do not rely on it to protect anything.

## What it looks like

![The overview: nine incidents need attention, five machines are connected, and one log of db-1 cannot be read](.github/images/overview.png)

| An attack, step by step | Trends |
|---|---|
| ![An incident on a Windows machine, from guessed passwords to a command that Windows runs by itself](.github/images/incident.png) | ![Incidents by day, how far they got and the most frequent findings](.github/images/trends.png) |
| **Attack map** | **What a penetration test showed** |
| ![The techniques of MITRE ATT&CK that the rules look for, and in how many incidents they were seen](.github/images/attack-map.png) | ![A score card: three of four actions of the testers were detected, one was missed](.github/images/penetration-test.png) |

The data is invented. The [demo](#look-around-without-setting-it-up) shows the same without any setup.

## Install

Download the package and `SHA256SUMS` from the [releases](https://github.com/emirlls/secuvara/releases) and compare the checksum first. The packages are not signed, so Windows warns about an unknown publisher.

**Ubuntu and Debian** (x64)

```bash
sha256sum --check --ignore-missing SHA256SUMS
sudo apt install ./secuvara_0.11.1_amd64.deb
```

**Windows Server** (x64), in a PowerShell window of an administrator

```powershell
Get-FileHash .\secuvara-0.11.1-x64.msi
msiexec /i secuvara-0.11.1-x64.msi
```

Both services start by themselves, now and after every restart. In a new terminal, as an administrator or with `sudo`:

```bash
secuvara setup               # Asks for the language, the first administrator, the mail server and more
secuvara doctor              # Checks permissions, services, logs and the configuration
secuvara network show        # Approve the gateway if its hardware address is right, see "Gateway"
secuvara selftest            # Is a refused login and a suspicious request noticed? See "Prove that it works"
```

Every answer of `secuvara setup` can be changed later, and the command can be repeated. To install without questions, put the answers into a file. The passwords are not in it; they are read from the standard input, one per line, first the one of the administrator and then the one for the mail server:

```json
{
  "settings": { "language": "en", "updates.check": "on", "smtp.host": "mail.example.com", "smtp.user": "alerts@example.com", "smtp.senderAddress": "alerts@example.com" },
  "administrator": "admin",
  "recipients": ["it@example.com"]
}
```

```bash
secuvara setup --config setup.json < passwords.txt
```

`secuvara doctor` changes nothing and also works while the server is stopped. Its exit code is 10 when it finds a problem, and `--json` is meant for scripts. It reads the environment variables of its own terminal, not those of the services.

Nothing on the machine is changed besides the files of Secuvara: no port is open to the network, no firewall rule is added unless you [allow it](#block-an-attacker), and no agent is installed elsewhere. To watch more than one machine, see [below](#watch-other-machines).

### Look around without setting it up

The package also contains a demo. It needs no special rights:

```bash
/usr/lib/secuvara/secuvara-server --demo                      # Linux
& "$env:ProgramFiles\Secuvara\secuvara-server.exe" --demo     # Windows, PowerShell
```

It shows the address of its panel and a password for the account `demo`. The attacks are invented, but they go through the real rules, and new ones arrive every 30 seconds. Every page and every report says "DEMO"; a CSV file says it in its name.

The demo has its own database, which is deleted when it stops. It listens on this machine only, at port 8480 or the one you write after `--demo`, and can run beside the installed server. It never sends mail or messages. The first machine in its list has the name of this computer, but nothing on it is watched.

### Where everything is

| | Windows | Linux |
|---|---|---|
| Programs | `%ProgramFiles%\Secuvara` | `/usr/lib/secuvara` |
| Configuration | `%ProgramData%\Secuvara\config` | `/etc/secuvara` |
| Data | `%ProgramData%\Secuvara\data` | `/var/lib/secuvara` |
| Log | Event log "Application" (warnings and errors) | `journalctl -u secuvara-server -u secuvara-sensor` |
| Server runs as | `NT SERVICE\SecuvaraServer` | `secuvara` |
| Sensor runs as | Local System | `root`, without the right to change anything, except the firewall if you [allow it](#block-an-attacker) |

`secuvara service start`, `stop` and `status` control both services.

### Back up and restore

```bash
secuvara backup create secuvara-backup.db
secuvara backup restore secuvara-backup.db
```

A backup contains everything that is stored: incidents, users, settings and the audit log. It does not contain `secuvara.json`, nor the key of the mail password and of the webhook addresses, which have to be entered again on another machine, nor the key by which [other machines](#watch-other-machines) recognize the server. It does contain password hashes and the secrets of authenticator apps, so keep it in a safe place.

Restoring asks first, restarts the server and keeps the previous data in the folder `backups` of the data directory. A file that is damaged or from a newer version is refused, and nothing changes. An old backup also brings back machines that were revoked since then, so check `secuvara sensors list` afterwards.

### Upgrade

Install the newer package over the old one. Data, configuration and the mail password stay. Before the database changes, a copy is saved in the folder `backups`; the newest five copies are kept. Going back to an older version means uninstalling, deleting the data, installing the old version and restoring a backup made with it.

### Uninstall

Uninstalling (`sudo apt remove secuvara`, or "Installed apps" on Windows) keeps the data and the configuration. To delete all data as well, run this **first**. It asks for confirmation:

```bash
secuvara data delete
```

On Debian and Ubuntu, `sudo apt purge secuvara` asks the same question. Without anybody to answer, the data stays.

## How it works

| Program | Job |
|---|---|
| `secuvara-sensor` | Reads the operating system's logs and network state. Runs with high privileges and opens no network port. |
| `secuvara-server` | Detects attacks and stores incidents. Serves the web panel, sends mail and notifies webhooks. |
| `secuvara` | The command line interface. |

They talk over gRPC on a named pipe (Windows) or a Unix domain socket (Linux). Only the service account and administrators or root can connect.

## Watch other machines

One server can watch several machines. Choose one that always runs, because nothing is detected or mailed while it is off. The sensors keep reading where they stopped, but logs that were deleted in the meantime are lost.

1. On the server, add one of its addresses to `secuvara.json` (see "Web panel" for its location) and restart it. Without this section, nobody can connect:

   ```json
   {
     "sensors": { "address": "10.0.0.5", "port": 8471 }
   }
   ```

2. Allow TCP port 8471 in the firewall of the server, only from the machines that shall join. Do not open it to the internet.
3. On the server, create a code. It works once, for 30 minutes, and is also available in the panel on the page "Coverage":

   ```bash
   secuvara sensors add web-1
   ```

4. Install the same package on the other machine and enter the code there, as an administrator or with `sudo`:

   ```bash
   secuvara join 10.0.0.5
   secuvara status
   ```

The other machine is now called `web-1` everywhere, and an attacker who shows up on several machines becomes one incident. The server that was installed there with the sensor stops working until `secuvara leave`: it has no panel and sends no mail, but its data stays.

`secuvara sensors list` shows all machines, and a lost one is reported like a lost sensor on the server itself. `secuvara sensors revoke web-1` ends the access of a machine at once. Do that first when one was stolen or replaced. Approve the gateway of another machine with `--machine web-1`.

**How it is protected**

- Both sides have a certificate and only accept the one they know, so no certificate authority is needed. The code contains the fingerprint of the server. Give it to nobody else.
- A sensor can only report. The server cannot send it commands, and the panel cannot be reached on this port.
- The name of a machine comes from its certificate, not from what it sends. A machine in the wrong hands can lie about itself, but not speak for others or silence them.
- How much a machine can send is limited: 20 requests and 100 events a second for longer times. Beyond that, its logs are read more slowly.

**Known limits**

- Failures are counted for every machine on its own. An attacker who tries only a few passwords on each of many machines is not noticed.
- Two branches with the same private addresses can end up in one incident. Move the finding to its own incident in the panel.
- If the folder `keys` of the server is lost, every machine has to `leave` and `join` again. The same is true after moving to another machine with a backup.
- `secuvara selftest` only tests the machine of the server.

## What it detects

| Rule | Meaning | Severity |
|---|---|---|
| `AUTH-001` | Many failed logins from one source | Medium |
| `AUTH-002` | One source tried many different accounts | High |
| `AUTH-003` | Successful login after many failures | Critical |
| `AUTH-004` | Successful login from a place not seen before | Medium |
| `AUTH-005` | Successful login from an address on a [threat list](#threat-lists) | High |
| `WEB-001` | A known scanning tool visited the website | Low |
| `WEB-002` | One source is searching for hidden pages | Medium |
| `WEB-003` | Attempted SQL injection | Medium |
| `WEB-004` | Attempted access to files outside the website | Medium |
| `WEB-005` | A sensitive file may be public | High |
| `WEB-006` | A script in an upload folder answered | High |
| `SCAN-001` | One source is trying many ports | Low |
| `HOST-001` | An account became an administrator | High |
| `HOST-002` | A new service was installed | Medium |
| `HOST-003` | A new scheduled task was created | Medium |
| `HOST-004` | The web server started a command line | High |
| `HOST-005` | A program appeared in an upload folder | High |
| `HOST-006` | A program was set to run at every start (autostart, `.bashrc`) | Medium |
| `HOST-007` | A trusted built-in program was used in an unusual way | High |
| `HOST-008` | A PowerShell script with suspicious contents ran | High |
| `HOST-009` | A new SSH key gives access to an account | Medium |
| `HOST-010` | Every program now loads an additional library (`ld.so.preload`) | High |
| `HOST-011` | A program could read the passwords in memory (LSASS, needs [Sysmon](#port-scans-and-traces-on-the-machine)) | High |
| `HOST-012` | Windows runs a command by itself when something happens (WMI subscription) | High |
| `NET-001` | A program connected to an address on a [threat list](#threat-lists) (needs [Sysmon](#port-scans-and-traces-on-the-machine)) | High |
| `AV-001` | The antivirus found malware on the machine | High |
| `AV-002` | The antivirus protection was turned off | High |
| `ARP-001` | The gateway answers with unapproved hardware | High |
| `ARP-002` | Another device uses the hardware address of the gateway | High |
| `ARP-003` | An address keeps moving between devices | Medium |
| `SELF-001` | The sensor or one of its data sources stopped working | High |
| `SELF-002` | The Windows security log was cleared | Critical |
| `SELF-003` | The storage of Secuvara is almost full | Medium |

The original thresholds are in [rules](rules). Alerts about the same source, account or file become one incident, which tells step by step what happened, for example a guessed password followed by a new administrator. In the panel, a finding that only looked related can be moved to its own incident. An incident can be assigned to an analyst or an administrator, and the list can show only your own.

When something harmless keeps being reported, make an exception instead of turning the rule off. It applies to one rule and names an address or network, a user, or a path, file or service; if it names several, all of them have to match. It needs a reason and can end by itself. A finding in the panel has a link that fills in the form. Exceptions and changed thresholds are written to the audit log, and the score card of a penetration test says when an exception may be why something was missed.

```bash
secuvara rules list
secuvara rules threshold AUTH-001 --count 20 --minutes 5
secuvara rules exception add WEB-002 --source 10.0.0.5 --reason "Our own scanner" --until 2027-03-01T00:00
secuvara rules exception list
```

In failed logins, the user is what somebody typed. An exception for a user alone also hides attacks on that account, so name the address too.

```bash
secuvara incidents list
secuvara incidents show 1
```

Logins are read from the Security event log on Windows and from the OpenSSH messages in the systemd journal on Linux. Both require administrator rights or root.

A Linux that keeps no journal, for example with `Storage=none`, is read from `/var/log/auth.log` or `/var/log/secure` instead. This happens by itself; `secuvara status` then says "Working" for `syslog/auth`. Prefer the journal where you can: it records who really wrote a message, while any user of the machine can write a false line into these files with `logger`.

### Port scans and traces on the machine

New administrators, services, scheduled tasks and SSH keys, and new scripts in upload folders are noticed without any setup. Two sources only work if the operating system writes what they need. Until then, `secuvara status` and the page "Coverage" say "Turned off".

**Port scans** (`firewall/linux`, `firewall/windows`) are found through connections that the firewall refused. On Linux, let ufw, firewalld or your own nftables or iptables rules log them:

```bash
sudo ufw logging low                                  # ufw, on by default
sudo firewall-cmd --set-log-denied=unicast            # firewalld
```

On Windows, in PowerShell as an administrator:

```powershell
Set-NetFirewallProfile -All -LogBlocked True
```

**Commands of the web server** (`processes/webserver`) show that an attacker may be inside. On Linux this needs `auditd` and this line in `/etc/audit/rules.d/secuvara.rules`, followed by `sudo augenrules --load`. Use the account of your web server or of PHP instead of `www-data` if it is another one:

```
-a always,exit -F arch=b64 -S execve -F euid=www-data -F auid=unset -k secuvara-web
```

On Windows, let the Security event log contain which programs are started. This makes the log grow faster:

```powershell
auditpol /set /subcategory:'{0CCE922B-69AE-11D9-BED3-505054503030}' /success:enable
```

The same Security log also powers `HOST-007`, which flags trusted built-in tools such as `certutil`, `mshta` or `regsvr32` being misused to download files or run code. On Linux, `HOST-007` rides the same `secuvara-web` audit rule as `HOST-004`, so it needs no extra setup there.

**Suspicious PowerShell** (`HOST-008`) needs PowerShell script-block logging. In PowerShell as an administrator:

```powershell
$key = "HKLM:\SOFTWARE\Policies\Microsoft\Windows\PowerShell\ScriptBlockLogging"
New-Item $key -Force | Out-Null
Set-ItemProperty $key -Name EnableScriptBlockLogging -Value 1
```

**Antivirus signals** (`AV-001`, `AV-002`) are read from Microsoft Defender's operational log and need no setup on a machine that uses Defender. Secuvara also checks every minute whether the real-time protection is on (`protection/defender`). If it is off for 15 minutes, `AV-002` reports it, even if that happened before Secuvara was installed. If you resolve the incident while the protection is still off, it opens again within 12 hours. If it is off on purpose, add an exception: `secuvara rules exception add AV-002 --target real-time-protection --reason "..."`. Where another antivirus protects the machine, or the Defender service does not run, `secuvara status` says "Nothing to read on this machine" for it and nothing is reported.

**WMI subscriptions** (`autorun/wmi`, `HOST-012`) let Windows run a command or script by itself, without a service, task or autostart entry. New and changed ones are reported without any setup. What already exists when Secuvara starts for the first time is taken as normal.

**Sysmon** (`eventlog/sysmon`) is a free tool of Microsoft that writes more into the event log than Windows does. Secuvara does not install it, but reads it when it is there:

- Which program started which command, for `HOST-004` and `HOST-007`. This also finds an Office document that starts a command line, and works without the setting for the Security log above.
- Which program opened the process that knows the passwords of everybody who is signed in (`HOST-011`). The configuration of Sysmon has to log event 10 for `lsass.exe`. Programs that do this for a good reason, such as another antivirus, need an exception.
- Which program connected to an address on a [threat list](#threat-lists) (`NET-001`). The configuration has to log event 3. Connections to all other addresses are forgotten at once and never stored.

If Sysmon is not installed, `secuvara status` says "Nothing to read on this machine". That is also what it says after somebody has removed Sysmon, and nobody is notified about that. Commands are read like those of the Security log, so with both turned on one command can be counted twice in an incident.

Websites are expected in `/var/www`, `/srv/www`, `/srv/http` and `/usr/share/nginx/html`, or in the folders that IIS uses. For others, list all of them in `secuvara.json` as `sensor.webFolders`, for example `["/home/shop/public"]`.

**Ways back in on Linux** (`files/ssh-keys`, `files/shells`) need no setup either. Every key that is added to an `authorized_keys` file is reported with its fingerprint. In files that a shell runs, such as `.bashrc` or those in `/etc/profile.d`, only commands that attackers typically use are reported, because people and packages change these files often. Every new line in `/etc/ld.so.preload`, `/etc/rc.local` and the start scripts of SSH is reported.

What is not noticed:

- SSH keys on Windows, and on Linux keys in other places that `AuthorizedKeysFile` in the configuration of SSH names.
- A harmless looking command in a file like `.bashrc`, such as one that starts a program under an ordinary name.
- Changes made directly in `/etc/passwd` or `/etc/group`, and Windows tasks in the folder `Microsoft` of the task scheduler.
- Scripts outside of upload folders, because updates of a website look the same.
- Ports that are open, very slow scans, and scans that are spread over many addresses. ufw logs only some of the refused connections.
- Who really created a file. The evidence names its owner.

Folders are checked every 30 seconds. Passwords and keys in commands are hidden before they are stored, as far as they can be recognized.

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

### Routers and firewalls

Routers and firewalls see attacks that never reach a server. Most of them can send their messages to another machine (syslog over UDP), and the server can read those. Nobody can send anything until the devices are named in `secuvara.json`:

```json
{
  "devices": {
    "address": "10.0.0.5",
    "port": 5514,
    "from": [ { "address": "10.0.0.1", "name": "router" } ]
  }
}
```

1. `address` is the one of this server, `from` lists the devices and what they are called in incidents. `secuvara config validate` finds mistakes. Restart the server.
2. Allow UDP port 5514 in the firewall of the server, only from these devices. Never open it to the internet.
3. In the device, enter the address of the server and port 5514, and let its firewall rules log what they refuse.
4. The page "Coverage" and `secuvara status` say when each device sent its last message.

Refused connections count for `SCAN-001`, logins to the device for the `AUTH` rules. All other messages are thrown away.

| Device | Refused connections | Logins |
|---|---|---|
| OpenWrt, UniFi, EdgeOS and others that use the firewall of Linux | Yes | SSH |
| pfSense, OPNsense | Yes | SSH |
| MikroTik | If the `log-prefix` of the rule contains drop, reject, deny or block | Yes |
| FortiGate | Yes | Administrators |
| Cisco IOS, ASA | Yes (access lists) | Yes (`login on-failure log`, `login on-success log` on IOS) |

Known limits:

- **The formats follow the documentation of the manufacturers and have not been tried with real devices yet.** If a device sends messages but nothing is found, please open an [issue](https://github.com/emirlls/secuvara/issues).
- Syslog over UDP is neither encrypted nor signed. Whoever is in the same network can pretend to be the device and invent attacks. With [automatic blocking](#block-attacks-on-logins-automatically), that could block an innocent address, so use a network for administrators or add your own addresses to the exceptions.
- Messages can get lost, and the ones that arrive while the server is off are. That a device has become silent is shown, but does not open an incident.
- The time of an event is when the message arrived, because the clocks of such devices are often wrong.

### Threat lists

Public lists name addresses that attacked others before. Secuvara uses none until an administrator adds one, in the panel under "Threat lists" or on the command line:

```bash
secuvara threatlist set "Spamhaus DROP" https://www.spamhaus.org/drop/drop.txt
secuvara threatlist set "blocklist.de" https://lists.blocklist.de/lists/all.txt
secuvara threatlist list
```

- A successful login from a listed address becomes an incident (`AUTH-005`). Attempts alone do not, because listed addresses knock on every server. On Windows with [Sysmon](#port-scans-and-traces-on-the-machine), a connection from the machine to a listed address becomes one, too (`NET-001`). An incident says when its source is on a list now.
- Any text with one address or network per line works. Lines that say something else are skipped; if most do, the list is refused. Internal addresses such as `10.0.0.0/8` never match, even if a list contains them.
- The whole list is downloaded once a day, so its owner does not learn who attacks you, only that this server uses the list. If that fails, the last copy stays in use and the panel says so. A list can have up to 10 MB, and there can be ten.
- The address must start with `https://`, except for a program on the same machine, and redirects are not followed. A key in its query (`?key=...`) is not shown, but it is stored without encryption.
- Every list has its own terms of use; some are not free for companies.

### Block an attacker

An analyst can block the source of an incident in the panel, for an hour up to 30 days. This is turned off until an administrator allows it **on each machine** that shall take part:

```bash
secuvara block enable                      # On the machine, as an administrator or with sudo
secuvara block add 203.0.113.7 --hours 24  # On the server, like in the panel
secuvara block list                        # Which addresses, until when, and which machines refuse them
```

- Nothing is blocked without a person who decides it, unless you turn on [automatic blocking](#block-attacks-on-logins-automatically). Every block ends by itself.
- Internal addresses cannot be blocked, nor those of watched machines, their gateways, trusted proxies, exceptions and authorized tests. The sensor refuses internal addresses and that of its server as well, whatever the server says.
- On Linux, the sensor keeps the table `inet secuvara` in nftables, beside the rules of ufw, firewalld or Docker. It needs the package `nftables`. On Windows, it keeps the inbound rule "Secuvara: blocked addresses" in the Windows firewall, which must be turned on. No other rule is touched.
- The blocks are removed when the sensor stops and come back when it starts. `secuvara block disable` ends it on a machine.
- Whoever controls the server can then block addresses on these machines, but nothing else. Without `block enable`, the sensor on Linux has no right to change the firewall.
- Behind a reverse proxy or a service such as Cloudflare, connections come from the proxy, so blocking the visitor in this firewall has no effect. Block them there.
- One address can belong to many people, for example of a mobile provider.

#### Block attacks on logins automatically

Whoever guesses passwords does not wait until somebody looks at the panel. An administrator can turn this on in the panel under "Blocked addresses", or on the server:

```bash
secuvara config set blocking.automatic on
secuvara config set blocking.hours 24      # 1-720
```

- From then on, a new alert of `AUTH-001`, `AUTH-002`, `AUTH-003` or `AUTH-005` blocks its source at once on every machine that allows it, not only on the one that was attacked. Rules that you turned off or gave another threshold count as you set them.
- Port scans and attacks on websites are left to people. The source of a scan can be forged, and the rules for websites also match search engines, and visitors whom another website sent.
- An address is spared if somebody signed in from it before it attacked, because then a program with an outdated password is more likely. This only looks at events that are still kept (`retention.events`, 3 days by default), so make an exception for the addresses of your offices.
- What cannot be blocked by hand is not blocked automatically either.
- When you remove a block, the same alert does not bring it back. A later attack does.
- Somebody who forgets a password and tries often enough is blocked too. An analyst can end the block in the panel, but not from the blocked address.
- At most 500 addresses are blocked automatically at the same time. A joined machine in the wrong hands could invent attacks and have addresses blocked on the others, so only turn this on if you trust all of them.
- The list shows the rule instead of a person, and the audit log records each block. The log of the server says why an address was spared.

### Gateway

Secuvara learns which hardware (MAC address) answers for the gateway, but does not trust it until somebody approves it. Approve backups as well, otherwise a failover looks like an attack:

```bash
secuvara network show
secuvara network approve 192.168.1.1 00:1a:2b:3c:4d:5e
```

**Known limits**

- Windows does not always record the address of a failed logon. For remote desktop, the address is then looked up in the log of that service, and the evidence says `IpFrom=RdpCoreTS`. If several addresses are possible, none is chosen. Failures without an address are counted together for the whole machine, and a later successful login cannot be linked to them.
- Web attacks are recognized by the address of a request. Data sent in its body is not in the logs, and the logs do not show whether an attack worked.
- IIS writes its log with a delay, so its events arrive up to a minute late.
- Rotated logs may be compressed with gzip. Other formats are not read. With `copytruncate`, `logrotate` itself loses the lines written while it copies.
- Only IPv4 neighbors in the network segments of the watched machines are visible. An attack between two other devices usually is not.
- On Linux, only SSH logins are covered. Port scans are only noticed on systems that use the systemd journal.
- Failed SSH public keys are ignored, because ordinary clients try several keys.

## Prove that it works

### Self-test

```bash
secuvara selftest
```

This leaves two harmless traces and waits until Secuvara has read them: one refused login of an account that does not exist, and one web request that looks like SQL injection. They go to the machine itself; there is no option for another address. The traces carry a random mark, so they never become incidents, mails or statistics. The page "Coverage" shows the last result.

The command ends with exit code 9 when a trace was not noticed. On Windows, check that the audit policy "Logon" includes failures, and that the feature "HTTP Logging" of IIS is installed. Without it, IIS writes no log. A website that only answers to its own name may log the request somewhere else.

The login test covers SSH on port 22 on Linux and a network login on Windows. One refused login is not an attack, so it only proves that the log is read. Port scans, changes on the machine and ARP are not tested, because that would change the machine or the network.

### Penetration tests

Enter an authorized test before it starts, in the panel on the page "Penetration tests" or on the command line:

```bash
secuvara pentest create "Yearly test" --from 2026-03-01T09:00 --to 2026-03-05T18:00 --source 203.0.113.0/28
```

Nothing is silenced. An incident is labelled "Authorized test" in the panel, mails and reports if it lies within that time and involves only those addresses. Everything else, such as a real attack at the same time, has no label.

Afterwards, import what the testers did. Each line has a start, an end, a kind and a description:

```text
2026-03-01T09:00,2026-03-01T09:20,portScan,nmap -p- against the web server
2026-03-01T10:05,2026-03-01T10:30,sqlInjection,sqlmap on /search
```

```bash
secuvara pentest import 1 actions.csv
secuvara pentest show 1 --output score-card.html
```

The score card says for every action whether a rule for that kind of attack fired, whether only something else was noticed, or whether it was missed, and often why. The kinds are `portScan`, `passwordGuessing`, `webScan`, `sqlInjection`, `pathTraversal`, `sensitiveFile`, `fileUpload`, `commandExecution`, `newAdministrator`, `autostart`, `gatewaySpoofing`, `logClearing` and `other`.

Keep in mind when reading it:

- Secuvara cannot know what it missed. An action that is not on the list is not counted.
- Times may differ by five minutes. Alerts of the same kind within that time count for every matching action.
- Traces on the machine, such as a new administrator, have no address. A change by a colleague at the same time counts as detected.
- The reasons describe the present, for example that a rule is off now.

## Mail and reports

Secuvara sends mail through the mail server of your company. Set it up in the panel or on the command line. The password is asked for or read from a pipe, never passed as an argument:

```bash
secuvara config set smtp.host mail.example.com
secuvara config set smtp.user alerts@example.com
secuvara config set smtp.senderAddress alerts@example.com
secuvara smtp set-password
secuvara smtp test --to you@example.com
```

Every recipient has their own language and decides what is worth an immediate mail and how often to get a report:

```bash
secuvara recipient set admin@example.com --lang tr --immediate high --digest weekly
secuvara recipient set boss@example.com --lang en --immediate never --digest weekly --detail summary
```

- An incident is mailed once, and again only if it becomes critical or continues after it was resolved. Above ten notices an hour (`mail.hourlyLimit`), the rest is combined into one mail.
- While the mail server is down, detection goes on and mails wait. Secuvara keeps trying for about two days; `secuvara smtp status` and the panel show the reason.
- Connections are encrypted with STARTTLS (port 587) or, with `smtp.security` set to `tls`, from the start (port 465). An invalid certificate is always refused. For a certificate authority of your own, set `smtp.certificateAuthority` to its PEM file. Revoked certificates are not recognized, because that needs access to the internet.
- The password is stored encrypted, is only sent to the server it was entered for, and never without encryption. Its key is in the folder `keys` of the data directory, so protect backups that contain both.
- Mails and reports contain no log excerpts, requests or account names. They contain a link to the panel if `hostNames` is configured.

### Chat and webhooks

Incidents can also be sent to a channel of Slack, Mattermost, Microsoft Teams or Discord, or as JSON to a program of your own. Create an incoming webhook in the settings of the channel (in Teams with the app "Workflows"), and enter its address in the panel under "Chat and webhooks" or on the command line, which asks for it:

```bash
secuvara webhook set "Security team" --kind slack --immediate high --lang en
secuvara webhook test "Security team"
secuvara webhook list
```

- `--kind` is `slack` (also for Mattermost), `teams`, `discord` or `generic`. The same rules apply as for mail: once per incident, and again only if it becomes critical or continues after it was resolved. Above `mail.hourlyLimit` messages an hour, the rest is combined.
- Whoever knows the address can write to the channel. It is stored encrypted and never shown again; the panel and the audit log only name its host. It must start with `https://`, except for a program on the same machine.
- Messages contain no log excerpts, requests or account names. With `--detail summary`, they also leave out the address of the attacker and the rules.
- If the other side does not answer, Secuvara tries again for two days and shows the reason in the panel. Redirects are not followed.
- `generic` sends `schemaVersion`, `type` (`incident`, `incidents` or `test`), `title` and `incidents`, each with `id`, `title`, `severity`, `outcome`, `hosts`, `firstSeenAt`, `lastSeenAt`, `authorizedTest`, `sourceIp`, `rules` and `url`.

### Reports

Create a report at any time, to read (`html`) or with every incident for a spreadsheet (`csv`):

```bash
secuvara report generate --period 7d --lang tr --output report.html
```

## Web panel

The panel opens with what needs attention now. "Live" shows every finding within seconds and can be paused and filtered. "Trends" compares the last 7, 30 or 90 days: incidents by day, how far they got, and the most frequent findings, sources and machines. "Attack map" sorts the rules by the tactics and techniques of [MITRE ATT&CK](https://attack.mitre.org): what is looked for, what is turned off, what was seen in incidents, and which tactics no rule covers. The panel also shows incidents with their evidence, the network, reports, what Secuvara can and cannot see, rules, mail, settings, users, penetration tests and an audit log. It is available in English and Turkish, with a light and a dark theme; both can be switched on every page, and before signing in.

After five wrong passwords or codes in a row, an account is locked for one minute. Every further failure doubles that, up to 15 minutes; a successful sign-in ends it. Somebody who knows a name can keep that account locked, so do not open the panel to the internet. A new setup code, see below, always lets you back in.

There is no default password. Create the first administrator with a code that only an administrator or root of the machine can request, then open the address it prints:

```bash
secuvara user setup-code
```

| Role | May |
|---|---|
| Viewer | See incidents, without log excerpts |
| Analyst | Also see evidence, change the status of incidents, assign them, write notes, approve gateways, block addresses, make exceptions, enter the actions of testers and download reports |
| Administrator | Also manage settings, rules, threat lists, mail, webhooks and users, let machines join and revoke them, allow penetration tests, and read the audit log. Requires an authenticator app. |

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
secuvara user create alice --role analyst
secuvara user disable alice
```

`secuvara config validate` checks `secuvara.json`, or another file before it takes its place, without restarting anything. To take the settings to another server:

```bash
secuvara config export settings.json
secuvara config import settings.json
```

The import first shows what it would change and asks. If one value is wrong, nothing is changed. The file contains no passwords, and no users, recipients, webhooks, threat lists, exceptions or thresholds; use a [backup](#back-up-and-restore) to move everything. Changes of the mail server need its password again.

### New versions

Secuvara can look once a day whether a newer version was released (`updates.check`). `secuvara setup` asks for it, and until somebody says yes, it is off. The panel and `secuvara status` then say so. Nothing is downloaded or installed. GitHub learns the address of your server and that it asks for Secuvara, but not which version it has:

```bash
secuvara config set updates.check on
```

### Storage

The database may use 5 GB (`storage.limit`). From 90 % on, Secuvara deletes the oldest events that never became part of an incident before their time is over, and warns with an incident of its own. Incidents and the audit log are never deleted for this, so the database can grow beyond the limit. The copies in the folder `backups` come on top. A database that has become large does not get smaller on the disk; the free space in it is used again.

## Measurements

The labelled logs and the idle Windows services were tested with version 0.2.0, everything else with 0.1.0, on an Intel Core i5-11400H with 16 GB of memory, measured on 24 December 2026. Linux is the installed Debian package in Ubuntu 22.04 with systemd (WSL 2). Windows is the programs of the package on Windows 11, started by hand.

| | Goal | Result |
|---|---|---|
| Attacks found in a labelled set of logs | 95% | 55 of 58 (95%) |
| Alerts for ordinary traffic in that set | None | None in 24 examples |
| 500 events a second for 10 minutes | Nothing lost | All 299,995 stored |
| Time from a line in the log to the incident, at that rate | 95% within 10 s | 95% within 1.4 s, longest 1.7 s |
| Memory of both services, idle | Below 300 MB | 243 MB (Linux), 196 MB (Windows). 407 MB at the end of the 10 minutes above |
| Processor, idle | Below 2% of four cores | 0.7% (Linux), 0.8% (Windows) |
| Installation | Below 10 minutes | 22 seconds until every log is read. Setting up an account and mail was not timed. |
| False alarms on a real server | At most 5 a week | **Not measured yet** |

The [labelled logs](tests/Secuvara.UnitTests/Detection/LabelledLogs.cs) were written for this project, so they say less than real attacks would. The first run found 46 of 50 (92%); two patterns were added after that. Version 0.2.0 added eight, for port scans and changes on the machine. The three that are missed look like ordinary traffic: many refused pages, a single quote, and a very slow port scan. ARP attacks are not part of the set. `packaging/linux/measure.py` repeats the other measurements.

## Privacy

Addresses, account names and access logs can be personal data. Secuvara stores them only on the machine of the server, deletes them after the retention time and hides the values in the addresses of web requests. It connects only to what an administrator enters, such as a mail server, a webhook or a threat list; threat lists are downloaded whole, so no address is ever looked up elsewhere. If it is allowed to look for [new versions](#new-versions), it also asks GitHub once a day. With Sysmon, the addresses that programs connect to are only stored when they are on a threat list. Informing employees and complying with laws such as the GDPR or KVKK is up to the company that installs it.

## Try it on your servers

Two weeks on a server that you are responsible for show more than any test. Ask whoever owns the server first.

1. Install Secuvara, approve the gateway and set up mail with a weekly report. Check with `secuvara status` that every log you expect says "Working".
2. In the first days, mark what turned out to be harmless as "False alarm" in the panel, and adjust the settings, for example `web.trustedProxies`.
3. After that, count the false alarms of a week. The goal is at most five. `secuvara report generate --period 7d --format csv --output week.csv` lists every incident with its status.
4. Let the scripts in [packaging/pilot](packaging/pilot) run every hour as root or as an administrator. `record` notes the memory, the processor use and every log that could not be read; `summary` says what came out, including the false alarms of the last 7 days. Set this up before Secuvara, or it reports the new scheduled task, as it should.
5. Report what was wrong or missing as an [issue](https://github.com/emirlls/secuvara/issues), without addresses, names or log lines.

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

Build a package on the system it is for, or on Windows with WSL for both:

```bash
bash packaging/publish.sh linux-x64 0.11.1 publish/linux
bash packaging/linux/build-deb.sh publish/linux 0.11.1 publish

bash packaging/publish.sh win-x64 0.11.1 publish/windows
dotnet build packaging/windows/Secuvara.Installer.wixproj -c Release -p:Version=0.11.1 -p:Programs=<full path>/publish/windows -o publish
```

`packaging/linux/test-package.sh` and `packaging/windows/test-package.ps1` install, upgrade, restore and remove the packages. Only run them on a machine you can throw away. CI does that for every change on Windows Server 2022 and 2025, Ubuntu 24.04 and Debian 12. A tag such as `v0.11.1` prepares a release.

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
| 4 | The server cannot be reached, or a service is not running |
| 5 | A value is not valid |
| 6 | There is no such incident, rule, setting, gateway, user, recipient, webhook, penetration test or machine |
| 7 | The mail server or the webhook did not accept a test message |
| 8 | Somebody did not confirm, or another self-test started |
| 9 | The self-test was not noticed, or a trace could not be left |
| 10 | `secuvara doctor` found a problem |

## License

[MIT](LICENSE)

The names of tactics and techniques come from MITRE ATT&CK®. © 2026 The MITRE Corporation. This work is reproduced and distributed with the permission of The MITRE Corporation.

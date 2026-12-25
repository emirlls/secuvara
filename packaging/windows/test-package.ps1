# Installs, upgrades, restores and removes the package on this machine, and checks what is left.
# Needs an administrator and a machine without Secuvara. Never run this on a server you use.
# Usage: test-package.ps1 <package> <newer package>
param([Parameter(Mandatory)] [string] $First, [Parameter(Mandatory)] [string] $Newer)

$ErrorActionPreference = 'Stop'
$programs = "$env:ProgramFiles\Secuvara"
$state = "$env:ProgramData\Secuvara"
$cli = "$programs\secuvara.exe"
$logs = Join-Path ([IO.Path]::GetTempPath()) "secuvara-test-$([Guid]::NewGuid())"
$backup = "$logs\backup.db"

function Step($name) { Write-Host "== $name" }

function Fail($message) {
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $started } -ErrorAction SilentlyContinue |
        Where-Object ProviderName -like 'secuvara*' | Select-Object -First 8 |
        ForEach-Object { "$($_.ProviderName): $($_.Message -replace '\s+', ' ')" } | Write-Host
    Write-Host '-- web server'
    Get-NetTCPConnection -State Listen -LocalPort 80, 443 -ErrorAction SilentlyContinue |
        ForEach-Object { "$($_.LocalAddress):$($_.LocalPort) $((Get-Process -Id $_.OwningProcess).Name)" } | Write-Host
    Get-Service W3SVC, WAS -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Name) $($_.Status)" } | Write-Host
    $sites = "$env:windir\System32\inetsrv\config\applicationHost.config"
    if (Test-Path $sites) { Select-String -Path $sites -Pattern '<logFile|HttpLoggingModule|<site ' | ForEach-Object Line | Write-Host }
    Get-ChildItem "$env:SystemDrive\inetpub\logs", "$env:windir\System32\LogFiles\HTTPERR" -Recurse -File -ErrorAction SilentlyContinue |
        ForEach-Object { "$($_.FullName) $($_.Length)"; Get-Content $_.FullName -Tail 2 } | Write-Host
    cmd.exe /c "`"$cli`" status 2>nul" | Write-Host
    throw $message
}

function Expect($what, $actual, $expected) {
    if ("$actual" -ne "$expected") { Fail "${what}: expected '$expected', got '$actual'" }
}

# Runs the command line interface and checks its exit code. Its error output only goes to the screen.
function Invoke-Secuvara([int] $ExitCode, [string[]] $Arguments, [string] $Secret) {
    $ErrorActionPreference = 'Continue'
    $output = if ($Secret) { $Secret | & $cli @Arguments } else { & $cli @Arguments }
    $actual = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($actual -ne $ExitCode) { Fail "secuvara ${Arguments}: expected '$ExitCode', got '$actual'`n$($output | Out-String)" }
    $output
}

function Invoke-Installer([string] $Action, [string] $Package) {
    $log = "$logs\$([IO.Path]::GetRandomFileName()).log"
    $process = Start-Process msiexec.exe -ArgumentList $Action, "`"$Package`"", '/qn', '/norestart', '/l*v', "`"$log`"" -Wait -PassThru

    if ($process.ExitCode -ne 0) {
        Get-Content $log -Tail 80 | Write-Host
        Fail "msiexec $Action failed with $($process.ExitCode)"
    }
}

function Wait-Status([string] $Text) {
    foreach ($attempt in 1..120) {
        $status = cmd.exe /c "`"$cli`" status 2>nul"
        if ("$status".Contains($Text)) { return }
        Start-Sleep -Milliseconds 500
    }
    Write-Host ($status | Out-String)
    Fail "The status never said '$Text'"
}

function Get-Incidents {
    (1..9 | ForEach-Object { cmd.exe /c "`"$cli`" incidents show $_ 2>nul" }) -join "`n"
}

# Waits until a rule shows up in one of the first incidents.
function Wait-Rule([string] $Rule) {
    foreach ($attempt in 1..60) {
        if ((Get-Incidents) -match "(?m)^$Rule ") { return }
        Start-Sleep -Seconds 1
    }
    Get-Incidents | Write-Host
    Fail "$Rule did not fire"
}

function Get-Accounts([string] $Path) {
    (Get-Acl $Path).Access | ForEach-Object { $_.IdentityReference.Value } | Sort-Object -Unique
}

if ((Test-Path $state) -or (Test-Path $programs)) { throw 'Secuvara is already on this machine.' }

$First = (Resolve-Path $First).Path
$Newer = (Resolve-Path $Newer).Path
$env:DOTNET_SYSTEM_GLOBALIZATION_INVARIANT = '1'
$firstVersion, $newerVersion = $First, $Newer | ForEach-Object { [regex]::Match($_, 'secuvara-(.+)-x64\.msi$').Groups[1].Value }
$started = Get-Date
New-Item -ItemType Directory $logs | Out-Null

Step 'Install'
$uploads = "$env:SystemDrive\inetpub\wwwroot\uploads"
New-Item -ItemType Directory -Force $uploads | Out-Null
auditpol.exe /set /subcategory:'{0CCE922B-69AE-11D9-BED3-505054503030}' /success:enable | Out-Null
Invoke-Installer '/i' $First
Wait-Status "Connected (v$firstVersion)"
foreach ($source in 'eventlog/Security', 'eventlog/System', 'processes/webserver', 'files/autostart', 'files/web') {
    Wait-Status "${source}: Working"
}
Expect 'server account' (Get-CimInstance Win32_Service -Filter "Name='SecuvaraServer'").StartName 'NT SERVICE\SecuvaraServer'
Expect 'accounts with access to the data' ((Get-Accounts "$state\data") -join ', ') `
    'BUILTIN\Administrators, NT AUTHORITY\SYSTEM, NT SERVICE\SecuvaraServer'
Expect 'users with access to the configuration' (Get-Accounts "$state\config" | Where-Object { $_ -like '*Users*' }) ''
Expect 'panel' (Invoke-WebRequest http://127.0.0.1:8470/ -UseBasicParsing).StatusCode 200
$open = Get-NetTCPConnection -State Listen | Where-Object { (Get-Process -Id $_.OwningProcess).Name -like 'secuvara*' }
Expect 'open ports' (($open | ForEach-Object { "$($_.LocalAddress):$($_.LocalPort)" }) -join ', ') '127.0.0.1:8470'
Invoke-Secuvara 0 user, setup-code | Out-Null
if ([Environment]::GetEnvironmentVariable('PATH', 'Machine') -notlike "*$programs*") { Fail 'The program is not in PATH' }

Step 'Test itself'
$selfTest = Invoke-Secuvara 0 selftest | Out-String
Write-Host $selfTest
if (-not $selfTest.Contains('eventlog/Security')) { Fail 'The refused login of the self-test was not noticed' }

Step 'Notice an intrusion'
$password = "Aa1!$([Guid]::NewGuid())".Substring(0, 14)
net.exe user mallory $password /add | Out-Null
Add-LocalGroupMember -SID S-1-5-32-544 -Member mallory
New-Service SecuvaraTest -BinaryPathName 'C:\Windows\Temp\x.exe --token secret-text' | Out-Null
Register-ScheduledTask SecuvaraTest -Action (New-ScheduledTaskAction -Execute 'C:\Windows\Temp\x.exe') | Out-Null
Set-Content "$uploads\x.aspx" 'x'
foreach ($rule in 'HOST-001', 'HOST-002', 'HOST-003', 'HOST-005') { Wait-Rule $rule }
if ((Get-Incidents) -match 'secret-text') { Fail 'A secret is in the evidence' }
Unregister-ScheduledTask SecuvaraTest -Confirm:$false
sc.exe delete SecuvaraTest | Out-Null
net.exe user mallory /delete | Out-Null
Remove-Item $uploads -Recurse -Force

Step 'Block an address'
$rule = 'Secuvara: blocked addresses'
Set-NetFirewallProfile -All -Enabled True
Invoke-Secuvara 0 block, add, 203.0.113.7, --hours, 1
if (Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue) { Fail 'Blocked without being allowed' }
Invoke-Secuvara 0 block, enable, --yes
foreach ($attempt in 1..60) {
    $found = Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue
    if ($found) { break }
    Start-Sleep -Milliseconds 500
}
if (-not $found) { Invoke-Secuvara 0 block, list | Write-Host; Fail 'The firewall does not know the block' }
Expect 'blocked address' ($found | Get-NetFirewallAddressFilter).RemoteAddress '203.0.113.7'
Expect 'rule' "$($found.Direction) $($found.Action) $($found.Enabled)" 'Inbound Block True'

# Nobody decides about this one. The failed logins are real and come from an address that this
# machine has for a moment. The sensor reads about them later, because own addresses are never blocked.
Invoke-Secuvara 0 config, set, blocking.automatic, on
$attacker = '203.0.113.50'
Stop-Service SecuvaraSensor
New-NetIPAddress -InterfaceIndex 1 -IPAddress $attacker -PrefixLength 32 -PolicyStore ActiveStore | Out-Null
try {
    foreach ($attempt in 1..20) {
        if ((Get-NetIPAddress -IPAddress $attacker).AddressState -eq 'Preferred') { break }
        Start-Sleep -Milliseconds 500
    }
    foreach ($attempt in 1..10) {
        cmd.exe /c "net use \\$attacker\IPC`$ wrong-$attempt /user:nobody-here <nul >nul 2>nul"
    }
} finally {
    Remove-NetIPAddress -IPAddress $attacker -Confirm:$false
}
Start-Service SecuvaraSensor
foreach ($attempt in 1..60) {
    $found = Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue
    if ($found -and ($found | Get-NetFirewallAddressFilter).RemoteAddress -contains $attacker) { break }
    Start-Sleep -Seconds 1
}
$blocks = Invoke-Secuvara 0 block, list | Out-String
if (-not $found -or ($found | Get-NetFirewallAddressFilter).RemoteAddress -notcontains $attacker) {
    Get-WinEvent -FilterHashtable @{ LogName = 'Security'; Id = 4625; StartTime = $started } -MaxEvents 3 -ErrorAction SilentlyContinue |
        ForEach-Object { ([xml]$_.ToXml()).Event.EventData.Data | Where-Object Name -in 'TargetUserName', 'LogonType', 'IpAddress' } |
        ForEach-Object { "$($_.Name)=$($_.'#text')" } | Write-Host
    Invoke-Secuvara 0 incidents, list | Write-Host
    Write-Host $blocks
    Fail 'The attack was not blocked automatically'
}
if ($blocks -notmatch 'rule:AUTH-001') { Write-Host $blocks; Fail 'The list does not say which rule blocked the attack' }
Invoke-Secuvara 0 config, set, blocking.automatic, off
Invoke-Secuvara 0 block, remove, $attacker

Invoke-Secuvara 0 block, disable
if (Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue) { Fail 'The block stayed after disabling' }
Invoke-Secuvara 0 block, remove, 203.0.113.7
Wait-Status "Connected (v$firstVersion)"

Step 'Back up and restore'
Invoke-Secuvara 0 config, set, retention.incidents, 90
Invoke-Secuvara 0 config, set, smtp.host, mail.example.com
Invoke-Secuvara 0 smtp, set-password -Secret 'secret'
Invoke-Secuvara 0 backup, create, $backup
Invoke-Secuvara 0 config, set, retention.incidents, 30
Invoke-Secuvara 0 backup, restore, $backup, --yes
Expect 'restored setting' (Invoke-Secuvara 0 config, get, retention.incidents) 90
Set-Content "$backup.broken" 'broken'
Invoke-Secuvara 5 backup, restore, "$backup.broken", --yes
Expect 'setting after a broken backup' (Invoke-Secuvara 0 config, get, retention.incidents) 90

Step 'Report to another server'
# Plays the other machine with a second server that has its own data, configuration and pipe.
$elsewhere = @{
    SECUVARA_CONFIG = "$logs\other\config\secuvara.json"
    SECUVARA_DATA_DIRECTORY = "$logs\other\data"
    SECUVARA_IPC_ENDPOINT = 'secuvara-elsewhere'
    SECUVARA_PANEL__PORT = '8480'
    SECUVARA_SENSORS__ADDRESS = '127.0.0.1'
}
function Invoke-Elsewhere([scriptblock] $Action) {
    $elsewhere.GetEnumerator() | ForEach-Object { Set-Item "env:$($_.Key)" $_.Value }
    try { & $Action } finally { $elsewhere.Keys | ForEach-Object { Remove-Item "env:$_" } }
}
$other = Invoke-Elsewhere { Start-Process "$programs\secuvara-server.exe" -PassThru -WindowStyle Hidden }
try {
    Invoke-Elsewhere { Wait-Status 'Never connected' }
    $code = (Invoke-Elsewhere { Invoke-Secuvara 0 sensors, add, lab-1 } | Select-Object -Last 1).Trim()
    Invoke-Secuvara 0 join, 127.0.0.1, --yes -Secret $code
    Expect 'accounts with access to the connection' ((Get-Accounts "$state\config\sensor-connection.json" |
        Where-Object { $_ -notlike "*\$env:USERNAME" }) -join ', ') 'BUILTIN\Administrators, NT AUTHORITY\SYSTEM'
    Invoke-Elsewhere { Wait-Status "lab-1: Connected (v$firstVersion)" }
    Wait-Status 'reports to 127.0.0.1:8471'
    Expect 'ports of the own server' (Get-NetTCPConnection -State Listen -LocalPort 8470 -ErrorAction SilentlyContinue) ''
    Invoke-Secuvara 0 leave, --yes
    Wait-Status "Connected (v$firstVersion)"
    Expect 'setting after leaving' (Invoke-Secuvara 0 config, get, retention.incidents) 90
} finally {
    Stop-Process -Id $other.Id -Force
}

Step 'Upgrade'
[IO.File]::WriteAllText("$state\config\secuvara.json", '{ "panel": { "port": 8471 } }')
Invoke-Installer '/i' $Newer
Wait-Status "Connected (v$newerVersion)"
Expect 'setting after the upgrade' (Invoke-Secuvara 0 config, get, retention.incidents) 90
Expect 'mail password' (Invoke-Secuvara 0 smtp, status, --json | Out-String | ConvertFrom-Json).hasPassword True
Expect 'configured port' (Invoke-WebRequest http://127.0.0.1:8471/ -UseBasicParsing).StatusCode 200

Step 'Remove'
Invoke-Installer '/x' $Newer
if (-not (Test-Path "$state\data\secuvara.db")) { Fail 'Removing deleted the data' }
if (-not (Test-Path "$state\config\secuvara.json")) { Fail 'Removing deleted the configuration' }
if (Test-Path $programs) { Fail 'The programs are still there' }
Expect 'services' (Get-Service 'Secuvara*').Count 0

Step 'Install again and delete the data'
Invoke-Installer '/i' $Newer
Wait-Status "Connected (v$newerVersion)"
Expect 'setting after installing again' (Invoke-Secuvara 0 config, get, retention.incidents) 90
Expect 'mail password after installing again' (Invoke-Secuvara 0 smtp, status, --json | Out-String | ConvertFrom-Json).hasPassword True
Invoke-Secuvara 0 data, delete, --yes
Expect 'files left in the data directory' (Get-ChildItem "$state\data" -Force).Count 0
Invoke-Installer '/x' $Newer
Expect 'files left' ((Get-ChildItem $state -Recurse -File -Force).Name) 'secuvara.json'
Remove-Item $state, $logs -Recurse -Force

Write-Host 'Everything passed.'

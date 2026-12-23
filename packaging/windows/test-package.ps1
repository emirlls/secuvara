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
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $started } -MaxEvents 30 -ErrorAction SilentlyContinue |
        Format-List TimeCreated, ProviderName, Message | Out-String | Write-Host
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
    Expect "secuvara $Arguments" $actual $ExitCode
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
Invoke-Installer '/i' $First
Wait-Status "Connected (v$firstVersion)"
Wait-Status 'eventlog/Security: Working'
Expect 'server account' (Get-CimInstance Win32_Service -Filter "Name='SecuvaraServer'").StartName 'NT SERVICE\SecuvaraServer'
Expect 'accounts with access to the data' ((Get-Accounts "$state\data") -join ', ') `
    'BUILTIN\Administrators, NT AUTHORITY\SYSTEM, NT SERVICE\SecuvaraServer'
Expect 'users with access to the configuration' (Get-Accounts "$state\config" | Where-Object { $_ -like '*Users*' }) ''
Expect 'panel' (Invoke-WebRequest http://127.0.0.1:8470/ -UseBasicParsing).StatusCode 200
$open = Get-NetTCPConnection -State Listen | Where-Object { (Get-Process -Id $_.OwningProcess).Name -like 'secuvara*' }
Expect 'open ports' (($open | ForEach-Object { "$($_.LocalAddress):$($_.LocalPort)" }) -join ', ') '127.0.0.1:8470'
Invoke-Secuvara 0 user, setup-code | Out-Null
if ([Environment]::GetEnvironmentVariable('PATH', 'Machine') -notlike "*$programs*") { Fail 'The program is not in PATH' }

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

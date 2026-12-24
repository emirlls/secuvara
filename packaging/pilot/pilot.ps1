# Records how an installed Secuvara is doing, for a trial of some weeks. Needs an administrator. Changes nothing.
# Usage: pilot.ps1 record    adds one line to the file, meant to be run every hour
#        pilot.ps1 summary   says what the lines and the incidents of the last 7 days show
# The file has no addresses, names or log lines.
param(
    [Parameter(Mandatory)][ValidateSet('record', 'summary')][string]$Action,
    [string]$File = "$env:ProgramData\secuvara-pilot.csv",
    [string]$Program = "$env:ProgramFiles\Secuvara\secuvara.exe"
)

$ErrorActionPreference = 'Stop'
$invariant = [Globalization.CultureInfo]::InvariantCulture

function Add-Record {
    # Before Secuvara is installed, there is nothing to say.
    if (-not (Test-Path $Program)) { return }

    $good = 'running', 'connected', 'working', 'notConfigured', 'turnedOff'
    $text = & $Program status --json | Out-String
    $problems = 'noAnswer'

    if ($text.Trim()) {
        $status = $text | ConvertFrom-Json
        $states = @(
            [pscustomobject]@{ name = 'server'; state = $status.server.state }
            [pscustomobject]@{ name = 'sensor'; state = $status.sensor.state }
            $status.sensor.sources
            $status.joined | Where-Object { $_ } | ForEach-Object {
                [pscustomobject]@{ name = $_.name; state = $_.sensor.state }
                $_.sensor.sources
            }
        )
        $problems = ($states | Where-Object { $_ -and $_.state -notin $good } | ForEach-Object { "$($_.name)=$($_.state)" }) -join ' '
    }

    $processes = @(Get-Process secuvara-server, secuvara-sensor -ErrorAction SilentlyContinue)
    $memory = ($processes | Measure-Object WorkingSet64 -Sum).Sum / 1MB
    $cpu = ($processes | ForEach-Object { $_.TotalProcessorTime.TotalSeconds } | Measure-Object -Sum).Sum

    if (-not (Test-Path $File)) { Set-Content $File 'time,memoryMb,cpuSeconds,problems' -Encoding ascii }
    Add-Content $File ([string]::Format(
            $invariant, '{0},{1:0},{2:0},{3}', [DateTimeOffset]::UtcNow.ToUnixTimeSeconds(), $memory, $cpu, $problems)) -Encoding ascii
}

function Show-Summary {
    if (-not (Test-Path $File)) { throw "There is no $File yet." }

    $lines = @(Import-Csv $File)
    $cores = [Environment]::ProcessorCount
    $cpu = 0; $elapsed = 0; $gaps = 0

    for ($i = 1; $i -lt $lines.Count; $i++) {
        $now = [long]$lines[$i].cpuSeconds; $last = [long]$lines[$i - 1].cpuSeconds
        # Counting starts again when a service restarts.
        $cpu += if ($now -ge $last) { $now - $last } else { $now }
        $between = [long]$lines[$i].time - [long]$lines[$i - 1].time
        $elapsed += $between
        if ($between -gt 5400) { $gaps++ }
    }

    # A service that does not run says nothing about its memory.
    $memory = $lines | Where-Object { [int]$_.memoryMb -gt 0 } | Measure-Object memoryMb -Average -Maximum
    $bad = @($lines | Where-Object problems)
    [string]::Format($invariant, 'Recorded            {0} times in {1:0.0} days, {2} gaps', $lines.Count, $elapsed / 86400, $gaps)
    if ($memory) {
        [string]::Format($invariant, 'Memory              {0:0} MB on average, {1:0} MB at most (goal: below 300 idle)', $memory.Average, $memory.Maximum)
    }
    if ($elapsed) {
        [string]::Format($invariant, 'Processor           {0:0.00}% of {1} cores on average (goal: below 2% of four, idle)', 100 * $cpu / $elapsed / $cores, $cores)
    }
    "Not everything well $($bad.Count) times"
    $bad | ForEach-Object {
        '  {0:yyyy-MM-dd HH:mm}  {1}' -f [DateTimeOffset]::FromUnixTimeSeconds([long]$_.time).LocalDateTime, $_.problems
    }

    ''
    'Incidents of the last 7 days, by status (goal: at most 5 false alarms):'
    $rows = @(& $Program report generate --period 7d --lang en --format csv | Where-Object { $_ })
    if ($LASTEXITCODE -ne 0) { throw 'The report could not be made.' }
    if ($rows.Count -lt 2) { '      0 incidents' }
    $rows | ConvertFrom-Csv | Group-Object Status | ForEach-Object { '{0,7} {1}' -f $_.Count, $_.Name }
}

if ($Action -eq 'record') { Add-Record } else { Show-Summary }

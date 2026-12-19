# Super PC safety tests: the admin helper must refuse anything outside its rules.
# Runs the helper directly (not elevated). Every case here must be refused BEFORE it touches anything.
param([string]$Exe = "$PSScriptRoot\..\src\bin\Release\net48\SuperPC.exe")

$fail = 0
function B64([string[]]$a) { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($a -join "`n"))) }
function Expect([string]$name, [string]$task, [string[]]$argv, [int[]]$okCodes) {
    $p = Start-Process $Exe -ArgumentList "--elevated $task $(B64 $argv)" -PassThru -Wait -WindowStyle Hidden
    $pass = $okCodes -contains $p.ExitCode
    if (-not $pass) { $script:fail++ }
    "{0,-5} {1} (exit {2})" -f ($(if ($pass) { "PASS" } else { "FAIL" })), $name, $p.ExitCode
}

# A file that must survive every test
$canary = Join-Path $env:TEMP "superpc-canary.txt"; "keep me" | Set-Content $canary

Expect "recycle refuses a user file"            "recycle"    @($canary) @(3)
Expect "recycle refuses C:\Windows"             "recycle"    @("$env:windir\System32\drivers") @(3)
Expect "recycle refuses path traversal"         "recycle"    @("$env:ProgramFiles\..\Windows") @(3)
Expect "reg-delete refuses Microsoft keys"      "reg-delete" @("SOFTWARE\Microsoft\Windows") @(3)
Expect "reg-delete refuses Classes"             "reg-delete" @("SOFTWARE\Classes\exefile") @(3)
Expect "reg-delete refuses Policies"            "reg-delete" @("SOFTWARE\Policies\Microsoft") @(3)
Expect "reg-import refuses files outside Backups" "reg-import" @($canary) @(3)
Expect "dns refuses unknown servers"            "dns"        @("6.6.6.6") @(64)
Expect "run-value refuses unknown locations"    "run-value"  @("nope", "x") @(64)
Expect "tweak refuses unknown tweaks"           "tweak"      @("nope", "on") @(64)
Expect "service refuses Windows services"       "service"    @("wuauserv", "manual") @(64)
Expect "service refuses Defender"               "service"    @("WinDefend", "manual") @(64)
Expect "service refuses unknown services"       "service"    @("nope", "manual") @(64)
Expect "service refuses quotes in names"        "service"    @('x" binPath= "cmd.exe', "manual") @(64)
Expect "service refuses unknown modes"          "service"    @("wuauserv", "disabled") @(64)
Expect "task-toggle refuses Windows tasks"      "task-toggle" @("\Microsoft\Windows\Defrag\ScheduledDefrag", "0") @(64)
Expect "task-toggle refuses unknown tasks"      "task-toggle" @("\nope", "0") @(64)
Expect "task-toggle refuses quotes in names"    "task-toggle" @('\x" /DELETE "', "0") @(64)
Expect "unknown tasks are refused"              "format-c"   @("C:\") @(64)

if (-not (Test-Path $canary)) { "FAIL  canary file was touched"; $fail++ } else { "PASS  canary file untouched"; Remove-Item $canary }
"`n$fail failure(s)"
exit $fail

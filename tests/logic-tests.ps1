# Super PC logic tests: quiet hours, pop-up choices and the Arabic text. Nothing on the PC is changed.
param([string]$Exe = "$PSScriptRoot\..\src\bin\Release\net48\SuperPC.exe")

$a = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe))
$L = $a.GetType("SuperPC.Core.L"); $N = $a.GetType("SuperPC.Models.Notifier"); $P = $a.GetType("SuperPC.Core.Prefs")
$fail = 0
function Check([string]$name, $got, $want) {
    $ok = "$got" -ceq "$want"; if (-not $ok) { $script:fail++ }
    "{0,-5} {1}{2}" -f ($(if ($ok) { "PASS" } else { "FAIL" })), $name, $(if ($ok) { "" } else { " (got $(($got | Out-String).Trim()))" })
}
function Quiet($h, $f, $t) { $N.GetMethod("InQuietHours").Invoke($null, @([int]$h, [int]$f, [int]$t)) }

Check "quiet at 23 when 22 to 9"     (Quiet 23 22 9) $true
Check "quiet at 0 when 22 to 9"      (Quiet 0 22 9) $true
Check "not quiet at 9 when 22 to 9"  (Quiet 9 22 9) $false
Check "quiet at 5 when 0 to 7"       (Quiet 5 0 7) $true
Check "not quiet at 20 when 0 to 7"  (Quiet 20 0 7) $false

$L.GetMethod("Use").Invoke($null, @("ar")) | Out-Null
function Ar([string]$s) { $L.GetMethod("Plain").Invoke($null, @($s)) }
function HasAr([string]$s) { $s -match '[\u0600-\u06FF]' }
$days = 1, 2, 5, 12, 103 | ForEach-Object { Ar ("$_ day" + $(if ($_ -ne 1) { "s" })) }
Check "five Arabic forms of 'day'"   ($days | Select-Object -Unique).Count 5
Check "sizes are translated"         (HasAr (Ar "6.4 GB")) $true
Check "names stay as they are"       (Ar "Google Chrome") "Google Chrome"
Check "a name inside a sentence"     ((Ar "Discord now starts with Windows") -match "Discord") $true
Check "a decimal is not split"       ((Ar "6.4 GB in the Recycle Bin") -match "6\.4") $true
foreach ($k in $N.GetField("Kinds").GetValue($null)) {
    Check "pop-up '$($k.Id)' has Arabic text" ((HasAr (Ar $k.Title)) -and (HasAr (Ar $k.Detail))) $true
}
Check "two sentences stay two"       ((Ar "8 times in 60 days, last 8 hr ago. This can damage files.") -match '[A-Za-z]') $false
Check "a size before a full stop"    ((Ar "36.4 GB free of 250 GB. Windows and its updates need room to work.") -match '[A-Za-z]') $false
Check "lines stay separate"          ((Ar "1 file\n2 files".Replace('\n', "`n")).Split("`n").Count) 2
Check "a final full stop is fine"    (HasAr (Ar "The PC lost power without shutting down.")) $true
$L.GetMethod("Use").Invoke($null, @("en")) | Out-Null
Check "English is left alone"        (Ar "6.4 GB in the Recycle Bin") "6.4 GB in the Recycle Bin"

# ---- the user's choices. Only in memory: nothing is saved. ----
$C = $a.GetType("SuperPC.Models.Choices"); $shared = $P.GetProperty("Shared").GetValue($null); $keep = $P.GetField("Choices").GetValue($shared)
function On($k) { $C.GetMethod("On").Invoke($null, @([string]$k)) }
$P.GetField("Choices").SetValue($shared, (New-Object 'System.Collections.Generic.List[string]'))
foreach ($k in "junk:RecycleBin", "junk:System", "junk:Shader", "junk:Developer", "run:repair", "task:winsock", "task:dism") { Check "starts off: $k" (On $k) $false }
foreach ($k in "junk:Temp", "junk:Browser", "run:clean", "scan:apps", "check:sec", "auto:Temp", "task:dns") { Check "starts on: $k" (On $k) $true }
$mine = New-Object 'System.Collections.Generic.List[string]'; $mine.Add("-run:clean"); $mine.Add("+junk:Shader"); $P.GetField("Choices").SetValue($shared, $mine)
Check "a switched-off choice stays off" (On "run:clean") $false
Check "a switched-on choice stays on"   (On "junk:Shader") $true
$P.GetField("Choices").SetValue($shared, $keep)
$J = $a.GetType("SuperPC.Models.JunkInfo"); $R = $a.GetType("SuperPC.Models.Risk")
foreach ($k in [Enum]::GetValues($a.GetType("SuperPC.Models.JunkKind"))) { Check "says what happens after cleaning: $k" ($J.GetMethod("After").Invoke($null, @($k)).Length -gt 20) $true }
Check "the Recycle Bin is marked as final" ($J.GetMethod("Level").Invoke($null, @([Enum]::Parse($a.GetType("SuperPC.Models.JunkKind"), "RecycleBin")))) "Final"

# ---- feedback email ----
$F = $a.GetType("SuperPC.Views.Feedback"); $d = $F.GetMethod("Details").Invoke($null, @())
Check "feedback names the app and version" ($d -match "App: Super PC" -and $d -match "Version: \d+\.\d+\.\d+" -and $d -match "Device: \S" -and $d -match "System: \S") $true
Check "feedback has no PC or user name"    ($d -match [regex]::Escape($env:COMPUTERNAME) -or $d -match [regex]::Escape($env:USERNAME)) $false
Check "feedback goes to the maker"         ($F.GetMethod("MailLink").Invoke($null, @($true, "a & b")) -match '^mailto:amir\.dev\.apps@gmail\.com\?subject=.+&body=a%20%26%20b$') $true

"`n$fail failure(s)"
exit $fail

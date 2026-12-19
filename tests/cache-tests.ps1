# Super PC cache test: builds a pretend app in %LOCALAPPDATA%, cleans its cache, and checks that everything private is still there.
param([string]$Exe = "$PSScriptRoot\..\src\bin\Release\net48\SuperPC.exe")

$a = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe)); $fail = 0
function Check([string]$name, [bool]$ok) { if (-not $ok) { $script:fail++ }; "{0,-5} {1}" -f ($(if ($ok) { "PASS" } else { "FAIL" })), $name }
$kind = $a.GetType("SuperPC.Models.JunkKind"); $scanner = $a.GetType("SuperPC.Models.JunkScanner"); $caches = $a.GetType("SuperPC.Models.AppCaches")

$app = Join-Path $env:LOCALAPPDATA "CacheTestApp"; $prof = Join-Path $app "User Data\Default"
if (Test-Path $app) { "The test folder already exists: $app"; exit 1 }
try {
    $private = "Login Data", "Cookies", "Network\Cookies", "History", "Bookmarks", "Preferences", "Web Data", "Local Storage\leveldb\000003.log", "IndexedDB\site\1.ldb", "Session Storage\1.log", "Service Worker\Database\1.ldb", "..\Local State"
    $junk = "Cache\Cache_Data\f_000001", "Code Cache\js\abc_0", "GPUCache\data_1", "Service Worker\ScriptCache\x_0"
    foreach ($f in $private + $junk) { $p = Join-Path $prof $f; New-Item -ItemType Directory -Force (Split-Path $p) | Out-Null; [IO.File]::WriteAllText($p, "x" * 2000) }

    $running = New-Object 'System.Collections.Generic.HashSet[string]'
    function Scan { $args2 = [object[]]@([Enum]::Parse($kind, "AppCache"), $running.PSObject.BaseObject, $null, $null); $scanner.GetMethod("Scan").Invoke($null, $args2) | Where-Object { $_.Path -like "$app\*" } }

    # While the app holds its cache open, nothing may be offered.
    $lock = [IO.File]::Open((Join-Path $prof "Cookies"), "Open", "Read", "Read")
    Check "an open app is left alone" (@(Scan).Count -eq 0)
    $lock.Close()

    $items = @(Scan)
    Check "the app is found without being on any list" ($items.Count -ge 4)
    Check "only cache folders are offered" (@($items | Where-Object { $_.Path -notmatch '\\(Cache|Code Cache|GPUCache|ScriptCache)\\' }).Count -eq 0)
    foreach ($i in $items) { $scanner.GetMethod("Remove").Invoke($null, @($i.PSObject.BaseObject, $null)) | Out-Null }
    Check "the cache is gone" (@($junk | Where-Object { Test-Path (Join-Path $prof $_) }).Count -eq 0)
    foreach ($f in $private) { Check "kept: $f" (Test-Path (Join-Path $prof $f)) }

    # Asking for a private file directly must be refused.
    $file = $a.GetType("SuperPC.Models.FileItem"); $bad = [Activator]::CreateInstance($file, [object[]]@([string](Join-Path $prof "Cookies").ToString(), [long]2000, $true, ""))
    $scanner.GetMethod("Remove").Invoke($null, @($bad.PSObject.BaseObject, $null)) | Out-Null
    Check "deleting Cookies is refused" (Test-Path (Join-Path $prof "Cookies"))
}
finally { if ($lock) { $lock.Dispose() }; if (Test-Path $app) { Remove-Item $app -Recurse -Force } }
"`n$fail failure(s)"
exit $fail

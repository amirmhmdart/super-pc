# Super PC: research notes

How the well-known paid Windows care apps work, which of their features Super PC has, and how each one is done the Windows way.

## Apps studied

| App | Price (paid tier) | What it's known for |
|---|---|---|
| IObit Advanced SystemCare 20 Pro | subscription | One-click "AI" care, Turbo Boost, Smart RAM, registry cleaner, Internet Booster, security reinforce, Rescue Center, Toolbox |
| CCleaner Professional | subscription | Junk and browser cleaning, Health Check, software updater, driver updater, startup manager |
| Wise Care 365 Pro | subscription | System cleaner, registry cleaner, privacy, startup and process tools |
| Glary Utilities Pro | subscription | 1-Click Maintenance, registry repair, shortcut fixer, file shredder, uninstaller |
| Revo Uninstaller Pro | license | Uninstall, then a leftover scan of files and registry |
| WizTree / WinDirStat | free / donation | Disk-space maps |
| Process Lasso | license | ProBalance: lowers the priority of background CPU hogs |
| O&O ShutUp10++ | free | Windows privacy settings with a recommended preset |
| Patch My PC Home Updater | free | Updates installed apps |

The reference install was **Advanced SystemCare 20 Pro**. Its own tool executables show how the product is split up: `AutoRamClean` (Smart RAM), `DiskScan` (Disk Doctor), `DNSProtect`, `RescueCenter`, `smBootTime` (boot time), `BrowserProtect`, `Monitor` (performance monitor), `ReProcess` (real-time tune-up), `AppsUpdater`, `AutoCare` and `AutoSweep` (scheduled care).

## Feature parity

| Feature (paid apps) | Super PC | How it works in Super PC |
|---|---|---|
| One-click care / AI mode | **Smart Care** | Scans every module at once. **Run** does only the safe parts: junk, ticked threats, broken entries and non-admin maintenance. It never clears history, because that can't be undone. |
| Junk cleaner | **Cleanup** | Allowlisted cache folders only. Skips running apps. Never follows junctions (reparse points). The Recycle Bin and admin junk are opt-in. |
| Windows Update leftovers | Cleanup › System (admin) | Elevated helper; stops `wuauserv` while it cleans. |
| Registry cleaner | **Toolbox › Registry & shortcuts** | HKCU only: entries pointing to `.exe` files that no longer exist on a fixed local drive. Each key is exported to a `.reg` file first. Microsoft says registry cleaning isn't needed for speed, and the app says so too. |
| Shortcut fixer | Toolbox › Registry & shortcuts | `.lnk` files on the desktop, Start menu or taskbar whose target on a fixed drive is gone. They go to the Recycle Bin. |
| Privacy sweep | Protection › Privacy | Chromium and Firefox history and cookies, Recent items, Run MRU, clipboard, DNS cache. |
| Anti-tracking / privacy settings | Protection › Windows privacy settings | 19 telemetry, advertising and activity settings. Every old value is saved so **Restore all** works. |
| Spyware / adware removal | Protection › Threats | Startup entries and scheduled tasks checked against adware signatures and risky locations. Fixes are backed up. |
| Antivirus | Microsoft Defender | Shows Defender status (WMI `MSFT_MpComputerStatus`) and runs Defender scans (`MpCmdRun`). Super PC is not an antivirus. |
| Security reinforce / vulnerability fix | **Protection › Security checkup** | Firewall, UAC, SmartScreen, PUA blocking, ransomware protection, SMBv1, Remote Desktop, file extensions, AutoPlay, Windows Update, memory integrity. Each one is fixed with Windows' own switch. |
| Ransomware protection (ASC Pro) | Security checkup | Defender **Controlled folder access**, built into Windows. |
| Anti-adware (ASC Pro) | Security checkup | Defender **PUA protection** (`Set-MpPreference -PUAProtection Enabled`). |
| Turbo Boost (work/game mode) | **Performance › Turbo Boost** | High-performance plan, Game Mode, memory trim, closes the background apps you pick. **Off** restores the previous plan and reopens those apps. |
| Smart RAM | Performance › Smart RAM | Opt-in. When memory is over 85%, at most every 5 minutes: `EmptyWorkingSet` on your own processes. |
| Real-time tune-up / ProBalance | Performance › Auto boost | Opt-in. Every 30 seconds, background CPU hogs drop to *Below normal* priority. Nothing is killed. |
| Deep RAM clean | Maintenance › Purge standby memory | `NtSetSystemInformation(MemoryPurgeStandbyList)` (admin). |
| Startup optimizer | Performance › Startup apps | The `StartupApproved` registry flag (`02` = on, `03` = off), the same switch Task Manager uses. Nothing is deleted. |
| Internet Booster / DNS protector | **Toolbox › Internet Boost** | Times real DNS lookups (UDP 53) against Cloudflare, Google, Quad9 and AdGuard. Sets the chosen one with `netsh` on connected adapters (admin), or back to automatic. AdGuard blocks ads and trackers for every app. |
| Disk Doctor | Toolbox › Win Fix › Check disk | `chkdsk C: /scan`, an online scan with no reboot (admin). |
| Disk health / SMART | Toolbox › System info | `MSFT_PhysicalDisk.HealthStatus` (Storage WMI). Warns to back up when a disk isn't healthy. |
| Boot time | Toolbox › System info | Diagnostics-Performance event 100 (`BootTime`) where readable, otherwise last boot and uptime. |
| Win Fix | **Toolbox › Win Fix** | Restart Explorer, icon cache, `wsreset`, DNS flush, `chkdsk /scan`, `DISM /RestoreHealth`, `sfc /scannow`, Windows Update reset, print spooler, winsock reset. |
| Rescue Center | **Toolbox › Rescue Center** | Lists every `.reg` backup and imports it after checking it. Creates or opens restore points. Restores privacy settings. |
| Defrag / optimize | Maintenance › Optimize drives | `defrag C: /O`: TRIM on SSDs, defrag on hard drives. |
| System repair | Maintenance | `DISM /StartComponentCleanup`, `sfc /scannow`. |
| Uninstaller with leftovers (Revo) | **Applications** | Runs the app's own uninstaller (`msiexec /X{GUID}` for MSI), then a conservative leftover scan: exact name matches only, registry backed up, files to the Recycle Bin. Restore point first. |
| Store bloatware | Applications › Store | `Remove-AppxPackage` (package name validated). |
| Software updater | Applications › Updates | `winget upgrade` / `winget upgrade --id` (id validated). |
| Driver updater | Toolbox › Windows tools | Opens Windows Update › Optional updates. Drivers from your PC's maker, signed by Microsoft. Third-party driver updaters are a common source of wrong drivers. |
| Large / duplicate / old files | **My Clutter** | Size, then a quick hash, then full SHA-256 for duplicates. Everything goes to the Recycle Bin. File shredder with confirmation. |
| Disk map | **Space Lens** | Squarified treemap. Parallel top-level scan with `FindFirstFileEx` large fetch. |
| Scheduled care (AutoCare) | **Autopilot** | A Task Scheduler task (`schtasks /XML`): runs at noon or as soon as possible, never on battery. Safe junk only, plus smart alerts. |
| Auto shutdown | Toolbox › Auto shutdown | `shutdown /s /t N`, cancelled with `shutdown /a`. |
| System information | Toolbox › System info | WMI: CPU, GPU and driver, RAM modules and speed, board, BIOS. |
| Tray monitor | Tray icon | Open, Smart Care scan, Free up memory, Quit. |
| Crash analyzer (Ashampoo) | **Toolbox › Crash Doctor** | System events 41, 1001 and 6008, Application Error 1000. Known codes are explained in plain words. Cleanup keeps crash dumps for 14 days. |
| What changed before a problem | **Toolbox › PC Timeline** | Windows Update events, MSI installs, app install dates, driver dates and Super PC's own history in one list. |
| Live speed and disk temperature (ASC 20) | **Toolbox › Live Monitor** | `IOCTL_STORAGE_QUERY_PROPERTY` for drives, NVML or GPU Engine counters for graphics. No driver, no admin. Optional always-on-top widget. |
| Sleeping apps (CCleaner) | **Toolbox › Sleeping apps** | EcoQoS and idle priority for apps you pick. A foreground-window event wakes them. Closing Super PC wakes them all. |
| Service manager (Ashampoo) | Performance › Startup apps › Services, Scheduled tasks | Off sets a service to Manual, not Disabled. The admin helper refuses Windows and security services and anything under `\Microsoft\`. |
| Proof that it helped | **Toolbox › Before & after** | Free disk space and memory before and after each run; startup time from Diagnostics-Performance event 100 (admin). |

### Not included on purpose

| Paid-app feature | Why not |
|---|---|
| Aggressive registry cleaning / registry defrag | Microsoft doesn't support registry cleaners ([KB2563254](https://support.microsoft.com/help/2563254)). The risk isn't worth a gain that isn't there. |
| Third-party driver downloads | Windows Update delivers signed drivers safely. Mismatched drivers can stop a PC from starting. |
| FaceID (intruder photo) | Takes photos of people. A privacy problem in a privacy tool. |
| Its own antivirus engine | Microsoft Defender is already a full antivirus. Super PC checks and drives it. |
| "Internet speed" TCP tweaks | Modern Windows auto-tunes TCP. The old registry tweaks don't help and can hurt. |

## Safety model

1. **Reversible by default.** Files go to the Recycle Bin (`SHFileOperation` + `FOF_ALLOWUNDO`). Registry keys are exported to `.reg` before deletion. Changed settings remember their old values. Restore points are made before uninstalls.
2. **Allowlists, not denylists.** Junk is deleted only directly inside known cache folders. Super PC never follows junctions or symlinks (reparse points).
3. **Admin only when needed.** A second copy of `SuperPC.exe` starts through UAC (`runas`). It runs a fixed list of tasks and re-checks every path, key and id itself. It never runs a command line it was given. `tests/safety-tests.ps1` proves it refuses bad input.
4. **No network** except the optional GitHub update check, winget, and DNS timing when you open Internet Boost.
5. **Ignore list** for folders Super PC never touches.

## Windows know-how used

| Topic | API or tool |
|---|---|
| Glass window | DWM `DWMWA_SYSTEMBACKDROP_TYPE` = Acrylic, with `DwmExtendFrameIntoClientArea` ([docs](https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type)) |
| Signature check | `WinVerifyTrust` ([docs](https://learn.microsoft.com/windows/win32/api/wintrust/nf-wintrust-winverifytrust)) |
| Memory trim | `EmptyWorkingSet` ([docs](https://learn.microsoft.com/windows/win32/api/psapi/nf-psapi-emptyworkingset)) |
| Disk health | `MSFT_PhysicalDisk` ([docs](https://learn.microsoft.com/windows-hardware/drivers/storage/msft-physicaldisk)) |
| Image repair | DISM ([docs](https://learn.microsoft.com/windows-hardware/manufacture/desktop/repair-a-windows-image)) and SFC ([docs](https://support.microsoft.com/windows/using-system-file-checker-in-windows-365e0031-36b1-6031-f804-8fd86e0ef4ca)) |
| SMBv1 | [Detect, enable and disable SMB](https://learn.microsoft.com/windows-server/storage/file-server/troubleshoot/detect-enable-and-disable-smbv1-v2-v3) |
| PUA blocking | [Defender PUA protection](https://learn.microsoft.com/defender-endpoint/detect-block-potentially-unwanted-apps-microsoft-defender-antivirus) |
| Ransomware | [Controlled folder access](https://learn.microsoft.com/defender-endpoint/controlled-folders) |
| App updates | [winget](https://learn.microsoft.com/windows/package-manager/winget/) |

## What people dislike about these apps

Gathered on 19 December 2026 from search summaries of reviews, forums and news. These are users' own reports, not measurements, and many other reviewers are happy with the same apps.

| Complaint | Where | What Super PC does |
|---|---|---|
| Pop-ups for other products, even after paying | [IObit on Trustpilot](https://www.trustpilot.com/review/www.iobit.com?page=2), [CCleaner forum](https://community.ccleaner.com/t/ccleaner-7-from-useful-utility-to-background-bloatware-paid-user-rant/160155) | Nothing to sell. Pop-ups have switches, a daily limit and quiet hours. |
| Extra programs offered or ticked in the installer | [IObit on Trustpilot](https://ca.trustpilot.com/review/www.iobit.com?page=3), [AlternativeTo](https://alternativeto.net/software/advanced-systemcare-free/about) | Nothing bundled. |
| Monitoring that turns itself back on, a close button that only hides the app | [CCleaner 5.45, gHacks](https://www.ghacks.net/2018/08/01/ccleaner-5-45-dont-install/), [BetaNews](https://betanews.com/2018/08/02/avast-responds-to-ccleaner-controversy/) | Closing closes. Staying in the tray is a choice, and so is every helper. |
| Forced updates that bring back features you had switched off | [CCleaner forum](https://community.ccleaner.com/t/ccleaner-7-from-useful-utility-to-background-bloatware-paid-user-rant/160155) | Updates are offered, never installed for you. Choices carry over. |
| Deleting things people wanted to keep | [Avast forum](https://community.avast.com/t/how-do-i-undo-all-changes/761031), [Firefox extension settings, gHacks](https://www.ghacks.net/?p=163561) | A list before and after, the Recycle Bin for personal files, caches only for apps. |
| Uninstalling it broke other programs | [TechSpot](https://www.techspot.com/news/94108-avast-working-fix-after-uninstalling-ccleaner-accidentally-removed.html) | The uninstaller removes only Super PC's own folder, shortcuts and schedule. |
| Exaggerated problems | [FTC, 2024](https://www.ftc.gov/news-events/news/press-releases/2024/03/tech-support-firms-will-pay-26-million-settle-ftc-charges-they-deceived-consumers-buying-repair) (other companies, the same pattern) | The score shows its maths. Registry tidying is off in Run and labelled as tidying. |

## Sources

- IObit Advanced SystemCare: https://www.iobit.com/en/advancedsystemcarepro.php
- CCleaner: https://www.ccleaner.com/ccleaner
- Wise Care 365: https://www.wisecleaner.com/wise-care-365.html
- Glary Utilities: https://www.glarysoft.com/glary-utilities/
- Revo Uninstaller: https://www.revouninstaller.com/
- WizTree: https://diskanalyzer.com/
- Process Lasso (ProBalance): https://bitsum.com/
- O&O ShutUp10++: https://www.oo-software.com/en/shutup10
- Patch My PC: https://patchmypc.com/
- Microsoft support policy for registry cleaners: https://support.microsoft.com/help/2563254

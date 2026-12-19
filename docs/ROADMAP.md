# Super PC: what to build next

Researched 19 December 2026, against Super PC 1.1.1. Versions 1.2 to 1.4 shipped the same day.

## The idea

Competitors sell "2X faster". The common complaints about them are scary scan results, upselling, and cleaning too much ([How-To Geek](https://www.howtogeek.com/162683/pc-cleaning-apps-are-a-scam-heres-why-and-how-to-speed-up-your-pc), [MakeTechEasier](https://maketecheasier.com/reasons-not-use-pc-cleaning-tools-windows)).

Super PC already covers most of the cleaning side. The gap worth filling is **explaining**: why is the PC slow, why did it crash, what changed, and did the fix work?

## What competitors have that Super PC doesn't

From each maker's own page. CCleaner and Avast blocked automated reading, so CCleaner's row comes from search summaries of press coverage.

| Feature | Who has it |
|---|---|
| Live network speed and disk temperature | [Advanced SystemCare 20](https://www.iobit.com/en/pressroom-advanced-systemcare-20-released--less-junk.-fewer-glitches.-more-space.--794.php) |
| Putting background apps to sleep | CCleaner ([TechRepublic](https://www.techrepublic.com/article/how-to-use-ccleaner-performance-optimizer-speed-up-pc/)) |
| Crash analyzer, service manager, context menu manager, file recovery, file encryption | [Ashampoo WinOptimizer](https://www.ashampoo.com/en-us/winoptimizer) |
| Website notification control, real-time registry protection | [Wise Care 365](https://www.wisecleaner.com/wise-care-365.html) |
| File recovery | [Glary Utilities](https://www.glarysoft.com/glary-utilities-pro/) |
| Pop-up control, mini toolbar | [Microsoft PC Manager](https://pcmanager.microsoft.com/) |
| Installation monitor | Revo Uninstaller Pro ([Softpedia](https://www.softpedia.com/blog/revo-uninstaller-pro-explained-usage-video-and-download-505171.shtml)) |

## 1.2: "Why is my PC like this?" (done)

Built without a driver and with less admin than planned: drive temperature comes from `IOCTL_STORAGE_QUERY_PROPERTY`, graphics from NVML. Only services and startup time need admin. Some scheduled tasks do too.

Effort: S = small, M = medium, L = large.

| # | Tool | What it does | How on Windows | Effort |
|---|---|---|---|---|
| 1 | **PC Timeline** | One timeline of app installs, updates, drivers and crashes, so you can see what changed just before a problem began. None of the product pages read here lists this. | `Win32_ReliabilityRecords`, Windows Update history, event log | M |
| 2 | **Crash Doctor** | Explains blue screens, sudden power-offs and repeated app crashes in plain words, with a next step | System events 41 and 1001, Application Error 1000. Cleanup removes crash dumps today, so it must offer to read them first. | M |
| 3 | **Live Monitor + mini widget** | CPU, memory, GPU, network speed per second and disk temperature, with a small always-on-top widget | Performance counters, `NetworkInterface`, `nvidia-smi`; disk temperature through the admin helper | M |
| 4 | **Sleeping apps** | Background apps you choose drop to low power and wake when you open them | EcoQoS through [`SetProcessInformation`](https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-setprocessinformation). Gentler than closing them, and nothing is disabled. | M |
| 5 | **Startup Manager+** | Adds services and scheduled tasks to startup apps, in plain words. Microsoft's own are locked. | Service control manager, Task Scheduler; admin helper with saved old values | M |
| 6 | **Proof** | Measures boot time, free memory and disk space before and after, and says so when nothing changed | Data Super PC already reads | S |

## 1.3: "Tell me what to do" (done)

- **New home page**: the three most important things to do, each with a button
- **Honest health score**: 100 minus the points of what was found; hidden items still count
- **Clear names** for startup apps, services and scheduled tasks
- **Scan results in order**: problems, what Run does, what can wait, what is fine
- **About page** with the maker, links and version

## 1.4: "It speaks your language" (done)

- **Arabic interface**, right to left, switchable without a restart
- **Smart pop-ups** near the clock: eleven kinds, each with its own switch and preview, a daily limit, quiet hours, and nothing during games or full screen
- **Control page**: what is scanned, what Run does and what counts in the score, with a list to confirm before every clean and a report after it
- **Safety labels** (Safe, Read first, Can't be undone) wherever something can be removed
- **Caches app by app**, with remembered choices
- **Mini bar** with a one-click memory cleaner
- **Write to the maker** from inside the app

## Later

| # | Tool | What it does | How on Windows | Effort |
|---|---|---|---|---|
| 7 | **Camera & mic log** | Which apps last used the camera, microphone or location, and when | `CapabilityAccessManager\ConsentStore`. Shows only the latest use per app, not a full history. | S |
| 8 | **Install Monitor** | Records what an installer adds, so it can be fully removed later | Before and after snapshots of folders and registry. Can't catch everything, and must say so. | L |
| 9 | **Browser care** | Extensions and what they can access, and sites allowed to send notifications | Read browser profiles; make changes in the browser itself | M |
| 10 | **Right-click menu cleaner** | Turns off context menu entries you don't want | Shell extension blocked list; reversible | M |
| 11 | **Driver backup** | Saves all third-party drivers, and lists old unused copies | [`pnputil /export-driver`](https://learn.microsoft.com/windows-hardware/drivers/devtest/pnputil-command-syntax); deleting never uses `/force` | M |
| 12 | **Similar photos** | Finds near-identical shots, not only exact duplicates | Perceptual hash, side-by-side compare, Recycle Bin | M |

## 1.5: finishing touches

- **Game profiles**: Turbo Boost turns on when a chosen game starts (S)
- **Who's locking this file?** through Restart Manager (S)
- **File recovery**: a simple front end for Microsoft's `winfr` (M)
- **Battery health** for laptops, from `powercfg /batteryreport` (S)

## Look and feel

1. **Home that's useful before a scan**: last results, live gauges and the three things most worth doing.
2. **Results in order of importance**, not as equal cards. Today "153 apps" looks as urgent as a security problem.
3. **Less empty space**: Cleanup with three categories leaves over half the window blank.
4. **Details on the card**: what will be removed, from where, and whether it can be undone.
5. **First-run tour** of three screens, with a light theme later.

## Not worth building

| Feature | Why not |
|---|---|
| CPU temperature through a kernel driver | The common WinRing0 driver is [flagged by Defender as vulnerable](https://support.microsoft.com/windows/security/threat-malware-protection/microsoft-defender-antivirus-alert-vulnerabledriver-winnt-winring0). |
| Deep registry cleaning, registry defrag | Risk without a real gain |
| "Identity masking", fake fingerprints | Promises more than it can deliver |
| Driver downloads from third parties | Windows Update is safer |
| An antivirus engine | Defender already does this |

## Before a public release

- **Code signing.** Unsigned installers trigger SmartScreen. Microsoft's Artifact Signing limits individual developers to the [US and Canada](https://learn.microsoft.com/azure/artifact-signing/quickstart), so other options need checking.
- **Testing on other PCs**, especially Windows 10, a laptop, and a PC with another antivirus. Everything so far ran on one Windows 11 desktop.

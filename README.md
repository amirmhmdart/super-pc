<p align="center">
  <img src="src/Assets/logo_a.png" width="120" alt="Super PC">
</p>

<h1 align="center">Super PC</h1>

<p align="center">
  <b>Free, private care for your Windows PC, in dark glass.</b><br>
  It tells you what matters, why, and fixes it with one button.
</p>

<p align="center"><b>English</b> · <a href="README.ar.md">العربية</a></p>

<p align="center">
  <a href="https://github.com/amirmhmdart/super-pc/releases/latest"><img src="https://img.shields.io/github/v/release/amirmhmdart/super-pc?label=download&color=8B5CF6" alt="Download"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%26%2011-3B82F6" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/languages-English%20%2B%20العربية-EC4899" alt="English and Arabic">
  <img src="https://img.shields.io/badge/price-free-10B981" alt="Free">
  <img src="https://img.shields.io/badge/license-MIT-F59E0B" alt="MIT">
</p>

<p align="center">
  <a href="https://github.com/amirmhmdart/super-pc/releases/latest"><img src="docs/cover.jpg" width="960" alt="Super PC on Windows"></a>
</p>

## Download

**[⬇ Download Super PC for Windows](https://github.com/amirmhmdart/super-pc/releases/latest)**

1. Run `SuperPC-Setup`. Installing needs no admin rights.
2. Windows may say "Windows protected your PC", because the app isn't code-signed yet. Click **More info**, then **Run anyway**. You can compare the SHA-256 on the release page first.

Works on 64-bit Windows 10 (version 1903 or later) and Windows 11. It needs .NET Framework 4.8, which those versions include. Uninstalling also removes the Autopilot schedule; your settings stay in `%LOCALAPPDATA%\Super PC`.

## It starts with what matters

<p align="center">
  <img src="docs/screenshots/en/home.jpg" width="49%" alt="Home page with the health score">
  <img src="docs/screenshots/en/results.jpg" width="49%" alt="Scan results in order of importance">
</p>

- **An honest health score.** It starts at 100, and every problem shows the points it costs.
- **The three things to do first**, each with a button.
- **Run does only what you switched on**, and shows you the list first. It never deletes your files or clears your history.

## You're in control

<p align="center">
  <img src="docs/screenshots/en/review.jpg" width="49%" alt="The list shown before anything happens">
  <img src="docs/screenshots/en/control.jpg" width="49%" alt="Control settings">
  <img src="docs/screenshots/en/appcaches.jpg" width="49%" alt="Choosing caches app by app">
  <img src="docs/screenshots/en/cleanup.jpg" width="49%" alt="Cleanup with safety labels">
</p>

- **You see it before it happens.** Every clean starts with a list in plain words and a Cancel button.
- **Three labels, the same everywhere:** `Safe`, `Read first` and `Can't be undone`, with one line on what you'd notice.
- **Choose app by app.** Super PC finds the caches of Chrome, Edge, Adobe apps, Discord, Figma and other apps on your PC. Pick what to clean in each, and it remembers. Passwords, cookies, history and sign-ins are never part of Cleanup.
- **Choose what it checks.** Switch off any scan, any part of Run, or any check in your health score.
- **See what was removed.** Each clean keeps a list on your PC, in Settings › History.
- **Never touch this.** One click protects a file or folder for good.

### What people dislike about PC cleaners, and what we did

| The complaint | In Super PC |
|---|---|
| Ads and nagging pop-ups | No ads and nothing to buy. Pop-ups are about your PC only, limited per day, and each kind has a switch. |
| Extra programs in the installer | None. Two choices: a desktop shortcut, and opening with Windows (off). |
| Closing the window doesn't close it | Closing it closes it, unless you ask it to stay near the clock. |
| Updates that switch things back on | Your choices stay. Updates are never installed without you. |
| Files deleted without a word | A list before and a list after. If a file is too big for the Recycle Bin, Windows asks you first. |
| Scary numbers | The score shows how it was counted. We say it when a step is only tidying or changed nothing. |

Where these come from: [docs/RESEARCH.md](docs/RESEARCH.md#what-people-dislike-about-these-apps).

## Smart pop-ups near the clock

<p align="center"><img src="docs/popups.jpg" width="960" alt="Smart pop-ups"></p>

Small glass cards that show how your PC is doing and what it needs:

- A PC summary, scan reminders, Windows crashes, security switched off, a full disk or memory, a busy CPU, a hot drive, new startup apps and more.
- **Every kind has its own switch and a preview**, and you can turn them all off.
- A daily limit, quiet hours, and nothing during games or full screen.

## Understand your PC

<p align="center">
  <img src="docs/screenshots/en/crash.jpg" width="49%" alt="Crash Doctor">
  <img src="docs/screenshots/en/timeline.jpg" width="49%" alt="PC Timeline">
  <img src="docs/screenshots/en/monitor.jpg" width="49%" alt="Live Monitor">
  <img src="docs/screenshots/en/lens.jpg" width="49%" alt="Space Lens">
</p>

- **Crash Doctor** explains blue screens, power loss and app crashes in plain words, with a next step.
- **PC Timeline** puts installs and updates next to what went wrong, for the last 7, 30 or 60 days.
- **Live Monitor** shows CPU, memory, graphics, network and drive temperature every second, and a slim bar that stays on top. Click its logo to free up memory.
- **Space Lens** is an interactive map of what fills your disk.

## Every feature

| Feature | What it does |
|---|---|
| **Smart Care** | One scan for junk, protection, performance, apps and clutter. |
| **Cleanup** | Temp files, browser and app caches chosen app by app, crash reports, Windows Update leftovers, Recycle Bin. |
| **Protection** | Adware in startup items, Microsoft Defender scans, browsing traces, 19 Windows tracking settings. |
| **Security checkup** | Firewall, UAC, SmartScreen, ransomware protection, SMBv1, Remote Desktop, updates and more. |
| **Maintenance** | Frees memory, TRIMs or defragments drives, repairs system files with DISM and SFC. |
| **Startup** | Turns off apps, services and tasks other companies added, with clear names and what happens when you do. |
| **Turbo Boost** | High performance for games and heavy work. Closes the apps you pick and reopens them afterwards. |
| **Sleeping apps** | Apps you choose use less in the background and wake when you open them. |
| **Smart RAM and Auto boost** | Frees memory and balances priorities in the background. Both off until you turn them on. |
| **Applications** | Full uninstall with leftovers, Store apps, updates through winget, drag and drop to uninstall. |
| **My Clutter** | Large files, duplicates, old installers, empty folders, and a file shredder. |
| **Toolbox** | Registry and shortcut repair, Win Fix, DNS speed test and switch, system info, disk health, auto shutdown. |
| **Rescue Center** | Registry backups, restore points and tracking settings, so changes can be undone. |
| **Before & after** | Measures disk space, memory and startup time, and says so when nothing changed. |
| **Autopilot** | Daily, weekly or monthly cleanup through Windows Task Scheduler, with no background service. |
| **Command palette** | Press `Ctrl+K` and type, in English or Arabic. |
| **History and disk forecast** | What was cleaned, and roughly when your disk will be full. |
| **Write to the maker** | Report a problem or suggest an idea. The email opens with your app version, device model and Windows version filled in. You see it all and press Send. |
| **English and Arabic** | A full right-to-left interface that switches instantly in Settings. |

<p align="center">
  <img src="docs/screenshots/en/toolbox.jpg" width="32%" alt="Toolbox">
  <img src="docs/screenshots/en/turbo.jpg" width="32%" alt="Turbo Boost">
  <img src="docs/screenshots/en/notifications.jpg" width="32%" alt="Notification settings">
</p>

<sub>Crashes, events, apps and folders in these pictures are sample data.</sub>

How it compares with Advanced SystemCare, CCleaner, Wise Care 365 and others: [docs/RESEARCH.md](docs/RESEARCH.md).

## Safe by design

- **Undo where it counts.** Your files go to the Recycle Bin, registry keys are backed up before removal, and changed settings remember their old values. Shredding, emptying the bin and clearing Windows history are permanent, and the app says so.
- **Only known places.** Junk is removed only from known cache and temp folders. Super PC never follows junctions or symlinks, and honours your Ignore list.
- **Admin only when needed.** The admin helper runs a fixed list of tasks and checks every path again. [`tests/safety-tests.ps1`](tests/safety-tests.ps1) tests its refusals.
- **Private.** No account, no ads, no tracking. It goes online only to check for its own updates, update your apps through winget, and time DNS servers.

## Honest limits

- It isn't an antivirus. It checks and runs Microsoft Defender, which is one.
- It doesn't download drivers. It opens Optional updates in Windows Update.
- There's no CPU temperature, because reading it needs a kernel driver.
- Crash Doctor reads what Windows recorded. Power loss leaves no cause behind, so it says what the pattern looks like.
- Pop-ups, sleeping apps and the widget work while Super PC is running. It can wait near the clock.
- So far it has been tested on one Windows 11 PC. If something goes wrong on yours, [tell us](https://github.com/amirmhmdart/super-pc/issues).

## Build from source

You need the .NET SDK, plus [Inno Setup 6](https://jrsoftware.org/isinfo.php) for the installer.

```powershell
dotnet build src\SuperPC.csproj -c Release
```

```powershell
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\SuperPC.iss
```

Tests:

```powershell
tests\safety-tests.ps1
```

```powershell
tests\logic-tests.ps1
```

```powershell
tests\cache-tests.ps1
```

`SuperPC.exe --shots <folder>` renders every screen from real, read-only scans. `--promo <folder>` takes the pictures above with sample data. Add `--lang ar` for Arabic.

**Translations** live in [`src/Assets/ar.txt`](src/Assets/ar.txt), one line each. What's next is in the [roadmap](docs/ROADMAP.md).

## On a Mac?

Meet the sibling, [Super Mac](https://github.com/amirmhmdart/super-mac).

## License

[MIT](LICENSE) · Designed and built by [Amir Mohamed](https://github.com/amirmhmdart). Not affiliated with Microsoft.

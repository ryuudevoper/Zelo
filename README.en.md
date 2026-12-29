<div align="center">

<img src="docs/imagens/zelo.png" width="96" height="96" alt="Zelo logo">

<h1>Zelo</h1>

<p><b>Diagnostics, health checks, cleanup and tuning for Windows PCs, with every step explained.</b></p>

<p>
<a href="https://github.com/ryuudevoper/Zelo/actions/workflows/ci.yml"><img alt="Continuous validation" src="https://img.shields.io/github/actions/workflow/status/ryuudevoper/Zelo/ci.yml?branch=main&label=continuous%20validation&logo=github&style=flat-square"></a>
<a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-1f6feb?style=flat-square"></a>
<img alt="Windows 10 and 11" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-555b66?style=flat-square">
<img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet&logoColor=white&style=flat-square">
<img alt="C# 14" src="https://img.shields.io/badge/C%23-14-178600?style=flat-square">
<img alt="WPF" src="https://img.shields.io/badge/UI-WPF-0e7490?style=flat-square">
<a href="https://github.com/ryuudevoper/Zelo/releases/latest"><img alt="Latest version" src="https://img.shields.io/github/v/release/ryuudevoper/Zelo?label=version&color=d97706&style=flat-square"></a>
</p>

<p>
<a href="https://github.com/ryuudevoper/Zelo/releases/latest"><b>Download</b></a>
&nbsp;·&nbsp;
<a href="https://hub.nyxz.vip"><b>Install with Nyxz Hub</b></a>
&nbsp;·&nbsp;
<a href="https://nyxz.vip/en/zelo/">Website</a>
&nbsp;·&nbsp;
<a href="#building">Build</a>
</p>

<p><a href="README.md">Português</a> &nbsp;|&nbsp; <b>English</b> &nbsp;|&nbsp; <a href="README.es.md">Español</a></p>

<br>
<img src="docs/imagens/zelo-demo.gif" width="860" alt="Animation with the Zelo opening and the Overview, Security, Sensors, Cleanup, Tweaks and Tools pages">

<p><sub>If Zelo helped you, give the repository a star: that is how more people find the project.</sub></p>

</div>

---

Zelo shows what is inside your PC, checks the health of each part, finds out why it crashed, measures FPS in games, updates drivers and apps, cleans up leftovers and applies tweaks that can be undone. Every item tells you what was found, why it matters and what to do about it.

Open source (MIT), no account, no ads, no data collection. In English, Portuguese and Spanish, with a tray icon next to the clock that shows temperatures.

<table>
<tr>
<td width="50%"><img src="docs/imagens/overview.png" alt="Overview page, with the star showing the state of the PC"></td>
<td width="50%"><img src="docs/imagens/security.png" alt="Security and privacy page"></td>
</tr>
<tr>
<td><img src="docs/imagens/sensors.png" alt="Sensors page"></td>
<td><img src="docs/imagens/tools.png" alt="Tools page"></td>
</tr>
</table>

## Features

### Diagnostics

| Page | What it covers |
|---|---|
| **Overview** | CPU, motherboard, BIOS, RAM stick by stick, GPU, monitors, disks, partitions and network. Exports an HTML report. |
| **Health** | Disks (SMART, wear, temperature, errors), free space, battery, antivirus, unexpected shutdowns, blue screens, hardware errors (WHEA), temperatures, RAM without XMP/EXPO, monitors below their maximum refresh rate, faulty devices, TRIM, outdated Windows, SSD lifespan (how much of the rated writes is used and how much is left at the same pace) and old graphics drivers, with the vendor's official link. |
| **Crashes** | A 90-day timeline of blue screens, shutdowns, hardware and disk errors and GPU driver resets. Reads the blue screen minidumps and points to the likely driver, with the stop code explained. |
| **Sensors** | Live temperature, load, clocks, fans and power, with minimum and maximum. |
| **History** | Temperature and load for the last 24 hours, 7 or 30 days. Shows a notification when the CPU or GPU runs too hot, the system drive fills up or Windows flags a disk at risk. Can keep watching with Zelo closed. |
| **Games and FPS** | FPS, average, 1% and 0.1% lows and a frame time graph for DirectX 9 to 12 games, measured from Windows events (the same method as PresentMon), with nothing injected into the game. In-game overlay, match recording with hotkeys and per-game profiles. |
| **Benchmark** | CPU, memory and disk with history, plus a stability test that stops on its own if temperatures get too high. |
| **Network** | Ping, jitter and packet loss to the router, the internet and a server of your choice, with a diagnosis of where the problem is. Shows how much each app is downloading and uploading. Compares DNS servers. |
| **Security** | Defender, tamper protection, firewall, Secure Boot, TPM, BitLocker, UAC, memory integrity, SmartScreen, Remote Desktop, SMB 1.0 and administrator accounts. Lists which apps used the camera, microphone and location. |
| **Suspicious programs** | Scheduled tasks, services, startup and running programs, and browser extensions, with the reason for each alert: no digital signature, running from a temp folder, hidden command, extension with access to every website. VirusTotal lookups send only the file hash, never the file. |
| **Power and battery** | Wear, cycles, runtime and capacity over time. What woke the PC, which devices can wake it (with block and allow) and what is preventing sleep. |

### Maintenance and tuning

| Page | What it covers |
|---|---|
| **Drivers** | Version and date of every driver, faulty devices explained and updates through Windows Update. |
| **Apps** | Update and install through winget, installed apps with last-used date, and uninstall. |
| **Cleanup** | Temp files, caches, browser caches (passwords and history untouched), leftover installers, Windows Update files, shader caches, Recycle Bin, app leftovers, large stale files and duplicates. |
| **Disk space** | A treemap of what takes up space, folder by folder, with a keyboard-friendly list. |
| **Tools** | SFC and DISM with progress and an explained result, driver backup and restore, and tests for the screen (dead pixels), keyboard, mouse (real polling rate and buttons), speakers (left and right) and microphone. Reinstall kit: saves the winget app list, drivers, tweaks and preferences to a folder and reinstalls everything after a clean install. |
| **Tweaks** | 22 tweaks grouped as Safe, Moderate and Risky, each with its benefit and side effect. All of them can be undone. |
| **Startup** | What starts with Windows, and broken entries left by removed apps. |
| **Fans** | Temperature curves with safety limits, back to automatic on exit. |
| **Change center** | Everything Zelo changed that is still in effect (tweaks, startup, tasks, devices that no longer wake the PC, schedules), with undo one by one or all at once. |

## What it does not do, on purpose

- **Registry cleaning.** It does not make the PC faster and can break apps.
- **"Free up RAM".** Windows already uses free memory as cache; emptying it only makes things slower later.
- **Turning off antivirus, firewall, UAC or Windows Update.** The Security page shows the state and opens the right Windows settings; the decision is yours.
- **"Driver updater" websites.** Drivers come only from Windows Update or the manufacturer.
- **Popular tweaks with no measured effect**, such as NetworkThrottlingIndex.

## Install

**From GitHub**, on the [Releases](https://github.com/ryuudevoper/Zelo/releases/latest) page:

| File | For |
|---|---|
| `Zelo-x.y.z-setup.exe` | Installer with a Start menu shortcut and uninstall through Windows. |
| `Zelo-x.y.z-win-x64.exe` | A single file that runs without installing. |
| `Zelo-x.y.z-win-x64-leve.zip` | Much smaller, but needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). |

`SHA256SUMS.txt` lets you check that the download matches what was published.

**With [Nyxz Hub](https://hub.nyxz.vip)**, a launcher that installs apps and keeps them up to date. When installed through the Hub, Zelo updates arrive through it.

Zelo asks for administrator rights when it opens. Without them, Windows does not allow reading disk SMART data, sensors, blue screen files and drivers, or applying tweaks. If you decline, it opens in limited mode.

The executable is not code-signed yet, so SmartScreen may show "Windows protected your PC". Click "More info" and then "Run anyway", or build it yourself.

## Security and privacy

- Before changing the system, Zelo offers to create a Windows restore point. The box starts unchecked and explained; you decide.
- The original value of every tweak is saved, and "Undo" restores exactly what was there.
- App leftovers and personal files go to the Recycle Bin. Only cache and temp files are deleted directly.
- Every action that changes something is logged in `%LOCALAPPDATA%\Zelo\zelo.log`.
- Zelo only goes online when you ask it to: Windows Update, winget, network tests, checking GitHub for a new version and sending feedback.
- Feedback is sent only when you click Send, after ticking the consent box. It includes what you wrote and attached, plus the Zelo and Windows versions. No token is stored in the app: the project server delivers the message.
- Temperature history stays on the PC and is deleted after 30 days.

## Command line

```powershell
Zelo.exe --saude --json | Out-Host
```

| Command | What it does |
|---|---|
| `--saude [--json]` | Health check. Exit code 0 (ok), 1 (warning) or 2 (critical). |
| `--seguranca [--json]` | Windows protection status. |
| `--falhas [--json]` | Blue screens, shutdowns and hardware errors from the last 90 days. |
| `--limpar-seguro` | Cleans only the categories marked as Safe. |
| `--relatorio [file]` | HTML report of the PC. |
| `--backup-drivers [folder]` | Copies third-party drivers. |

## Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on 64-bit Windows 10 or 11.

```powershell
git clone https://github.com/ryuudevoper/Zelo.git
cd Zelo
dotnet run --project src/Zelo
```

## Contributing

Bug reports and ideas are welcome through the **Enviar feedback** page inside the app or through [issues](https://github.com/ryuudevoper/Zelo/issues). Please read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request, and [SECURITY.md](SECURITY.md) for security issues.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org). Only files built by GitHub Actions from this repository are signed, after approval by the maintainer. Zelo does not transfer any information to other networked systems unless specifically requested by the user. Details in [docs/ASSINATURA.md](docs/ASSINATURA.md).

## License

MIT. See [LICENSE](LICENSE). Created by RyuuDev, distributed by [Nyxz](https://nyxz.vip/en/).

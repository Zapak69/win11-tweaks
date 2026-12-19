# Win11 Tweak

Removes bloatware, turns off ads and telemetry, and tunes Windows 11 for speed. You pick the tweaks in a window before anything changes, and you can undo them later.

**[Website](https://tweaks.bariciak.dev)** · **[Download the app](https://github.com/Zapak69/win11-tweaks/releases/download/Release/Win11Tweak.exe)** · **[All tweaks](https://tweaks.bariciak.dev/tweaks)** · **[Help](https://tweaks.bariciak.dev/help)**

![The Win11 Tweak window with groups of tweaks in columns, an activity log and the Backup & apply button](https://raw.githubusercontent.com/Zapak69/win11-tweaks/refs/heads/main/docs/screenshot.png)

## Run it

Every option has the same tweaks and asks for administrator rights.

### App

[Download Win11Tweak.exe](https://github.com/Zapak69/win11-tweaks/releases/download/Release/Win11Tweak.exe) and double-click it. There is nothing to install.

The app is not code-signed, so SmartScreen may warn you the first time. To run it anyway, click **More info**, then **Run anyway**.

### PowerShell

```powershell
irm https://raw.githubusercontent.com/Zapak69/win11-tweaks/refs/heads/main/Win11Tweak.ps1 | iex
```

### Command Prompt

```cmd
powershell -c "irm https://raw.githubusercontent.com/Zapak69/win11-tweaks/refs/heads/main/Win11Tweak.ps1 | iex"
```

### Offline script

[Download the ZIP](https://github.com/Zapak69/win11-tweaks/archive/refs/heads/main.zip), extract it and double-click `Run.bat`.

## What it can change

There are 77 tweaks. 43 are preselected, the other 34 are optional.

The tool detects your processor and graphics card. Tweaks for hardware you do not have are greyed out, for example AMD tweaks on an Intel and NVIDIA PC.

| Group | Tweaks | What it covers |
| --- | --- | --- |
| Bloatware | 7 | Preinstalled apps, OneDrive, Copilot, Recall, Widgets and ads |
| Privacy | 6 | Telemetry, activity history, location and Bing results in Start |
| Edge & AI | 5 | Edge ads, Copilot, background processes and AI features |
| Firefox | 1 | Telemetry, studies, Pocket and sponsored content |
| Appearance | 11 | Animations, transparency, taskbar, Start menu and dark mode |
| File Explorer | 6 | Compact view, hidden files, extensions and the context menu |
| Lock screen | 6 | Spotlight, notifications, blur and your e-mail address |
| Graphics & displays | 1 | Black screens and flicker with several monitors |
| AMD | 3 | Telemetry, ULPS and Ryzen X3D processors |
| Intel | 2 | Telemetry and idle power of Arc cards |
| Performance | 14 | Power plan, game priority, services and temporary files |
| Games & input | 3 | Windowed games, Sticky Keys and mouse acceleration |
| System & updates | 12 | Restarts, drivers, Fast Startup, hibernation and storage |

[See what each tweak does](https://tweaks.bariciak.dev/tweaks).

## Undo

1. Click **Restore...** and open the folder named after the date and time of the run.
2. Pick `changes.json`.
3. Restart your PC.

**Backup & apply** also creates a system restore point and a registry export. **Apply without backup** only saves `changes.json`, which is enough for **Restore...**

Removed apps and deleted temporary files cannot be restored. You can reinstall the apps from the Microsoft Store and OneDrive from [onedrive.com/download](https://onedrive.com/download).

| Started with | Backup folder |
| --- | --- |
| `Win11Tweak.exe` | `Backups` next to the exe |
| PowerShell or cmd command | `%LOCALAPPDATA%\Win11Tweak\Backups` |
| `Run.bat` | `Backups` next to the script |

The app and the script can restore each other's backups.

## Build the app

You need the [.NET SDK](https://dotnet.microsoft.com/download).

```cmd
dotnet build Win11TweakApp -c Release
```

The result is `Win11TweakApp\bin\Release\net48\Win11Tweak.exe`.

| Path | Contents |
| --- | --- |
| `Win11Tweak.ps1` | PowerShell version |
| `Win11TweakApp/` | C# app (.NET Framework 4.8) |
| `docs/` | Website |

## License

[MIT](LICENSE). Use at your own risk. Not affiliated with Microsoft.

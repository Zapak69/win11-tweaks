# Win11 Tweak

A clean, fast and minimal Windows 11 in a few clicks: removes bloatware, turns off ads and telemetry, removes visual effects, and tunes the lock screen and performance settings.

Every run is journaled, so you can revert it with **Restore**. "Backup & apply" also creates a system restore point and a registry export.

## Run it

Open **PowerShell** and paste:

```powershell
irm https://raw.githubusercontent.com/Zapak69/win11-tweaks/refs/heads/main/Win11Tweak.ps1 | iex
```

or from **cmd**:

```cmd
powershell -c "irm https://raw.githubusercontent.com/Zapak69/win11-tweaks/refs/heads/main/Win11Tweak.ps1 | iex"
```

The script asks for administrator rights (UAC) and opens the window. No console window stays open.

Offline: download the repository and double-click `Run.bat`.

### Windows app (.exe)

[Download Win11Tweak.exe](https://github.com/Zapak69/win11-tweaks/releases/download/Release/Win11Tweak.exe). It is the same tool as a standalone C# app. It needs no PowerShell window and no installation, only Windows 11. The exe is not code-signed, so SmartScreen may show a warning on first launch. License activation is only in the PowerShell version.

Build it yourself with the .NET SDK:

```cmd
dotnet build Win11TweakApp -c Release
```

The result is `Win11TweakApp\bin\Release\net48\Win11Tweak.exe`.

## Where are the backups?

- Started from the web: `%LOCALAPPDATA%\Win11Tweak\Backups`
- Started with `Run.bat`: the `Backups` folder next to the script
- Started with `Win11Tweak.exe`: the `Backups` folder next to the exe

Both versions use the same journal format, so either one can restore a backup made by the other.

Click **Backups** in the app to open the folder. To revert a run, click **Restore...** and pick its `changes.json`.

## Notes

- Removed apps cannot be restored automatically. Reinstall them from the Microsoft Store.
- Some tweaks only take effect after a restart.
- Use at your own risk.

## License

[MIT](LICENSE)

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

## Where are the backups?

- Started from the web: `%LOCALAPPDATA%\Win11Tweak\Backups`
- Started with `Run.bat`: the `Backups` folder next to the script

Click **Backups** in the app to open the folder. To revert a run, click **Restore...** and pick its `changes.json`.

## Notes

- Removed apps cannot be restored automatically. Reinstall them from the Microsoft Store.
- Some tweaks only take effect after a restart.
- Use at your own risk.

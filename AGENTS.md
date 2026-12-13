# Cozy Game Launcher

Work one milestone at a time. Build, test, and report what was verified in the running app. Wait for the user's approval before committing each milestone or starting the next one. Preserve the existing Git history.

## Build, test, and run

From the repository root in PowerShell, use the .NET 10 x64 SDK installed for the current user.

```powershell
$env:DOTNET_ROOT = Join-Path $env:USERPROFILE '.dotnet'
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$sdkExe = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
& $sdkExe --info
& $sdkExe tool restore
& $sdkExe build
& $sdkExe test
& $sdkExe run --project src/Launcher.App
```

## Constraints

- No store platform integration (Steam, Epic, GOG or others): no library import, logins, store links or launcher protocols such as `steam://`. SteamGridDB is allowed because it is only used as an art database.
- No accounts, telemetry or cloud features.
- The app must work offline and without API keys, using manual entry.
- Encrypt API keys with Windows DPAPI. Never log or commit them.
- Store data in `%LOCALAPPDATA%\CozyLauncher`.
- Keep the UI responsive: network, folder scanning and image decoding run off the UI thread. Scrolling must stay smooth with 1,000 games.
- Removing a game from the library never deletes its files.
- Ask before adding direct NuGet dependencies outside the approved stack and tools.

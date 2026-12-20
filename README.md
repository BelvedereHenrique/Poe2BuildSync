# PoE2 Build Sync

PoE2 Build Sync is a Windows companion app for Path of Exile 2. It syncs Mobalytics guides to the in-game Build Planner and compares copied equipment with the recommendations for a selected build variant.

## Install

Download the Windows installer from [GitHub Releases](https://github.com/BelvedereHenrique/Poe2BuildSync/releases). The installed app checks for application updates.

## Sync a guide

1. In **Settings**, confirm the BuildPlanner folder.
2. In **Builds**, enter a name and a Mobalytics guide URL, then select **Add Build**.
3. Open or reopen the in-game Build Planner to see the synced variants.

You can resync individual guides or all guides at once. The app can check for guide updates and resync them automatically if enabled. Closing the main window keeps the app running in the system tray. To quit, choose **Exit** from the tray menu.

## Compare equipment

1. In **Analyze**, select a synced build variant.
2. Use **Windowed** or **Windowed Fullscreen** in PoE2.
3. Hover over an item and press **Ctrl+Shift+D**. Press the shortcut on another item to refresh the overlay. Press **Space** while the overlay has focus or click **×** to close it.

For manual analysis, copy the item with **Ctrl+C** in PoE2, paste it into **Analyze**, and choose **Analyze active variant** or **Analyze all variants**. The parser supports English item descriptions.

The comparison shows recognized stat matches and named uniques from the guide's exported slot recommendations. Expand **Guide notes** for the full text, including conditions or trade-offs. Match counts describe recognized priorities only.

## Build from source

Requires Windows 10 or 11 and the .NET 10 SDK.

```powershell
dotnet run --project Poe2BuildSync.csproj
```

Settings and build registrations are stored in `%APPDATA%\Poe2BuildSync`. The item icon catalog is cached in `%LOCALAPPDATA%\Poe2BuildSync\IconCache`.

PoE2 Build Sync is an independent project. It is not affiliated with or endorsed by Grinding Gear Games or Mobalytics. See [Third-party notices](THIRD-PARTY-NOTICES.md) for attribution.

# PoE2 Build Sync (.NET 10)

Windows WPF application that registers Mobalytics PoE 2 build-guide URLs and downloads the actual **Build Planner Export → Download Build File** files through the Mobalytics API (no browser required).

## Features

- Register a build name and Mobalytics URL.
- Download every build variant of the guide as a `.build` file.
- Copy files directly into the BuildPlanner folder (PoE2 ignores subfolders) using the registered name as prefix:
  `My Build - Original Variant Name.build`
- Persist registrations and the manually selected BuildPlanner directory.
- Per-build status, last successful sync, individual sync and Resync all.
- Confirmed deletion of the synced `.build` files.

## Requirements

- Windows 10/11
- .NET 10 SDK
- Internet access
- Mobalytics guide pages accessible without an interactive login challenge

## Run

From this directory:

```powershell
dotnet restore
dotnet build
dotnet run
```

## Data locations

Settings and registrations are stored in:

`%APPDATA%\\Poe2BuildSync\\settings.json`  
`%APPDATA%\\Poe2BuildSync\\builds.json`

Downloaded files are stored under the BuildPlanner directory selected in the UI.

## Important implementation notes

- The downloader uses accessible button text and dialog text rather than brittle CSS class names. Mobalytics can change its page structure; if that happens, update the selectors in `Services/MobalyticsDownloader.cs`.
- It currently downloads the file returned by the dialog. If a guide exposes multiple variants as separate tabs rather than one ZIP, the site may require selecting each variant and exporting it separately. The app does not guess variant tabs.
- The app only accepts `mobalytics.gg` URLs.
- The program does not overwrite unrelated root-level files. If a generated destination name already exists, it adds `(2)`, `(3)`, etc.
- For safety, ZIP extraction is performed by .NET's `ZipFile.ExtractToDirectory`, which validates extraction paths.
- The application is a source-code starter and has not been integration-tested against every Mobalytics page layout or account state.

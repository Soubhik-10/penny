# Penny

Offline desktop budgeting for two accounts, with a calendar, category reports and customisable themes.

## Quick install

Download [Penny Setup](https://github.com/Soubhik-10/penny/releases/latest/download/Penny-Setup.exe), run it, and open Penny from the Start menu. Installation is per user and does not require an administrator account. The .NET runtime is included.

For a portable copy, download the [portable ZIP](https://github.com/Soubhik-10/penny/releases/latest/download/Penny-portable-win-x64.zip), extract it into a writable folder, and run `Penny.exe`.

Both downloads are for Windows x64 and start with empty accounts. Release builds are unsigned. Checksums are included with each [release](https://github.com/Soubhik-10/penny/releases/latest).

## Features

- Two bank accounts, opening balances, reconciliation and transfers.
- Dated income and expenses, recurring schedules and itemised purchases.
- Account balances before and after each posted transaction, including both accounts for transfers.
- Saved purchase items with fixed prices or a price entered each time.
- Monthly calendar with transaction details and no-expense check-ins.
- Category reports for custom date ranges, account filters and CSV exports.
- Monthly budgets, savings goals, custom categories and transaction columns.
- Purple, blue, pink, teal and amber themes covering the app background, sidebar, controls and accents.
- Category colours and a separate income / expense amount heatmap.
- Local JSON backups and restore.

Select a theme in **Settings → App theme**. Theme preferences are saved locally; category colours and income / expense indicators keep their own meaning.

In **Transactions**, entries on the same date follow the order they were recorded. Search and filters change the income, spending and net totals. Each row's balances include all earlier posted entries. Scheduled entries show dashes until they post. Use **Columns** to hide balances in the table and CSV export.

## Data

The installed app saves data in `%LOCALAPPDATA%\Penny\Data`. The portable app uses a `Data` folder beside `Penny.exe`. Neither sends data to a server. Backups are ordinary local JSON files and are not encrypted.

Export a backup from Settings before moving computers. Installer upgrades and uninstalling the application preserve the separate data folder. Keep the portable `Data` folder when replacing a portable executable.

This repository contains application source and synthetic test data only. Live ledgers, backups, local setup notes and personal screenshots are excluded. Daily completion can be checked locally in the app; external push reminders are not part of the installer.

## Build

Install the .NET 10 SDK on Windows. Then run:

```sh
dotnet run --project source/Checks/Penny.Checks.csproj -c Release
dotnet run --project source/Penny.csproj -c Release
```

To publish a self-contained executable:

```sh
dotnet publish source/Penny.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableSingleFileAnalyzer=false -p:PublishTrimmed=false -p:DebugType=None \
  -o artifacts/publish
```

`bash scripts/build-release.sh` builds the portable ZIP and installer using 7-Zip and Inno Setup 6.3 or later. Set `PENNY_ISCC` if the compiler is installed elsewhere. Pass `--portable-only` to skip the installer.

GitHub Actions runs the checks and builds both downloads for each push to `main` and pull request. Push a version tag matching `source/Penny.csproj` (for example, `v1.2.0`) to publish verified installer and portable downloads. No live data is used during builds.

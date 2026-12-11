## Changed in 1.2.1

Calendar day totals now show income minus expenses, with positive totals in green and negative totals in red. Transfers and balance corrections do not affect this total.

## Install

- **Penny-Setup.exe** installs for the current user and adds a Start menu shortcut. No administrator account or separate .NET installation is required.
- **Penny-portable-win-x64.zip** contains the portable app. Extract it into a writable folder and run Penny.exe.
- **SHA256SUMS.txt** contains checksums for both downloads.

Both versions start with empty accounts. No personal ledgers, backups, setup notes or financial screenshots are included.

## Included

- Purple, blue, pink, teal and amber themes in Settings → App theme.
- Two accounts, transfers, reconciliation, itemised purchases and recurring entries.
- Calendar, daily check-ins, category reports, custom date ranges and CSV export.
- Budgets, savings goals, custom categories and saved purchase items.

Installed data is kept locally in `%LOCALAPPDATA%\Penny\Data`; portable data stays beside the executable. Upgrades preserve data. There is no sign-in, analytics or bank connection. External push reminders are not included in the installer.

Release builds pass calculation and persistence checks, verify download checksums and check the portable archive contains only Penny.exe. Binaries are unsigned.

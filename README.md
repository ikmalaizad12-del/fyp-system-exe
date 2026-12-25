# ForensicsSandboxApp

WPF (.NET 10) SQLite column profiling and version comparison tool for `ADS_ID`, `PHONE_NUMBER`, `EMAIL`, and `GPS_COORDINATE`.

## Folder Structure
- `src/ForensicsSandboxApp/` — Source code (`.csproj`, XAML, `Core/`, `Models/`, `IO/`)
- `tests/sample_dbs/` — Sample SQLite databases (`v1.db`, `v2.db`, ...) for testing
- Releases — Compiled binary / `system.exe` package

## How to Test
1. Open the app and click **Choose Folder...**.
2. Select `tests/sample_dbs/`.
3. Switch between **Profiling** and **Extracted Data**, then export HTML/CSV report.

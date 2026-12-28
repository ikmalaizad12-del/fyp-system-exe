# ForensicsSandboxApp

A Windows desktop tool that profiles the columns of SQLite databases and compares them across versions of a mobile application. It identifies four types of evidence: `ADS_ID`, `PHONE_NUMBER`, `EMAIL` and `GPS_COORDINATE`.

Final Year Project, National Defence University of Malaysia.

## What you need

| Item | Requirement |
|---|---|
| Operating system | Windows 10 or 11 (the app does not run on macOS or Linux) |
| SDK | [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) |
| Git | [Git for Windows](https://git-scm.com/download/win) (not needed if you download the ZIP) |
| Internet | Needed on the first build to download the SQLite package |

## Install and run

Open **Command Prompt** or **PowerShell** and run these commands one line at a time:

```bat
git clone https://github.com/ikmalaizad12-del/fyp-system-exe.git
cd fyp-system-exe
dotnet run --project src/ForensicsSandboxApp
```

The window **Column Profiling Dashboard** opens. The first start takes longer because the project has to be built.

**For later starts**, open a terminal in the project folder and run:

```bat
dotnet run --project src/ForensicsSandboxApp
```

**Without Git:** on the GitHub page, click **Code → Download ZIP**, extract it, open a terminal inside the extracted folder and run the `dotnet run` command above.

## Test examples

All sample databases contain dummy data. There are three test sets:

| Folder | Files | Purpose |
|---|---|---|
| `tests/negative_test` | `v1.db`, `v2.db` | Many invalid values that the app must reject |
| `tests/realistic_test` | `Version1.db`, `Version2.db` | Mostly valid data with renamed tables and columns |
| `tests/testapp2` | `v1.db`, `v2.db`, `v3.db` | Changes across three versions |

### How to run a test

1. Click **Choose Folder...** and select **one** of the three folders.
2. Wait for **Done** at the bottom of the window.
3. In **Profiling** mode, compare the column names between versions.
4. Select **Extracted Data** to see the counts and sample values.
5. Compare the **Summary Table** with the expected results below.
6. Click **Export Report...** to save the result as HTML or CSV.

### Expected results

Counts are the number of accepted values, in version order.

**negative_test**

| Entity | v1 → v2 | Overall overlap |
|---|---|---|
| ADS_ID | 10 → 9 | 85.7% |
| PHONE_NUMBER | 7 → 9 | 75.0% |
| EMAIL | 9 → 12 | 70.6% |
| GPS_COORDINATE | 8 → 7 | 100.0% |

**realistic_test**

| Entity | v1 → v2 | Overall overlap |
|---|---|---|
| ADS_ID | 10 → 9 | 81.8% |
| PHONE_NUMBER | 8 → 9 | 76.9% |
| EMAIL | 9 → 12 | 66.7% |
| GPS_COORDINATE | 8 → 7 | 85.7% |

**testapp2**

| Entity | v1 → v2 → v3 | Overall overlap | Average step overlap |
|---|---|---|---|
| ADS_ID | 3 → 5 → 3 | 83.3% | 40.2% |
| PHONE_NUMBER | 1 → 2 → 2 | 44.4% | 72.2% |
| EMAIL | 2 → 4 → 3 | 50.0% | 50.0% |
| GPS_COORDINATE | 1 → 4 → 4 | 25.0% | 62.5% |

### Values that are rejected on purpose

| Value | Reason |
|---|---|
| `not-a-phone`, `12345`, `0000000000` | Not a valid phone number |
| `+60123456789`, `+60198765432`, `+60123456788` | Six or more digits in sequence, treated as fake |
| `alice@example.com` | `example.com` is a placeholder domain |
| `user@invalid`, `@domain.com` | Incomplete email address |
| `00000000-0000-0000-0000-000000000000` | Empty advertising ID |
| `0,0`, `999,999`, `abc,def` | Not a valid location |

## Using your own databases

Put **at least two** SQLite files in one folder and name them by version number:

- Accepted: `v1.db`, `v2.db`, `version3.db`, `v4.sqlite`, `versi5.sqlite3`
- Not accepted: `data.db`, `backup_old.db`

The app opens databases in read-only mode. Always work on a copy of evidence files, and never upload real personal data to GitHub.

## Troubleshooting

| Problem | Solution |
|---|---|
| `dotnet` is not recognised | Install the .NET 10 SDK, then open a new terminal |
| `git` is not recognised | Install Git, then open a new terminal |
| "Project file does not exist" | Make sure the terminal is in the repository's main folder |
| **Invalid Folder** message | The folder needs at least two files named as shown above |
| A phone number is missing | Only numbers beginning with `60` or `+` are detected |

## Folder structure

```
src/ForensicsSandboxApp/   Source code (.csproj, XAML, Core/, Models/, IO/)
tests/negative_test/       Invalid-value test set
tests/realistic_test/      Realistic test set
tests/testapp2/            Three-version test set
```

## Limitations

- Only SQLite databases are analysed.
- The whole cell value must match a pattern. Data inside sentences, JSON or BLOBs is not extracted.
- GPS is detected only when latitude and longitude are in the same cell.
- A 16-digit number (for example a timestamp) may be wrongly classified as `ADS_ID`.
- Value overlap is calculated from up to 100 distinct values per column.

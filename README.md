# Disk Cleaner

A Windows desktop app built with C#, WPF, and .NET 9. Find large files, review temporary files before cleanup, and see how much space is available on your drive.

## App preview
![Disk Cleaner storage overview](./overview.png)
## Features

- **Storage overview** — View used and available disk space, refresh the figures, and open the Recycle Bin.
- **Large files** — Scan your PC, Downloads, or a folder you choose. Follow scan progress, filter results by size or date, and open a file’s location before deciding whether to move it to the Recycle Bin.
- **Temporary files** — Review the file count and size for each category. Confirm before permanently deleting eligible temporary files.
- **Security scan** — Start a Microsoft Defender quick scan and open Windows Security to review the findings.

## Run locally

1. Open `DiskCleaner.sln` in Visual Studio on Windows with the .NET desktop development workload and .NET 9 SDK installed.
2. Press **F5** to build and run the app.

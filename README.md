<h1 align="center">Background Clicker</h1>

<p align="center">
  <a href="https://github.com/duykhang020806/BackgroundClickerWpf/releases/latest"><img src="https://img.shields.io/github/v/release/duykhang020806/BackgroundClickerWpf?style=flat-square" alt="Release"></a>
  <a href="https://github.com/duykhang020806/BackgroundClickerWpf/releases/latest"><img src="https://img.shields.io/badge/platform-Windows-0078D4?style=flat-square" alt="Platform"></a>
  <a href="https://dotnet.microsoft.com/en-us/download/dotnet-framework/net472"><img src="https://img.shields.io/badge/.NET%20Framework-4.7.2%2B-512BD4?style=flat-square" alt=".NET Framework 4.7.2+"></a>
  <img src="https://img.shields.io/badge/languages-11-2EA44F?style=flat-square" alt="11 Languages">
</p>

<p align="center">
  Lightweight Windows WPF automation tool for background clicking, mouse &amp; keyboard macro recording, and profile management.
</p>

## Features

- **Three operating modes**
  - **Single Click** — click a fixed coordinate inside a background window without moving the cursor or stealing focus.
  - **Record Click (Bg)** — record and replay mouse actions (move, click, drag, scroll) directly in the background.
  - **Record Key + Click** — record and replay full keyboard and mouse macros with automatic target window focus.
- **Macro profiles** — create, rename, overwrite, clear, and delete reusable recording profiles.
- **Flexible playback** — configurable click interval, auto-repeat toggle, fixed repeat count, or infinite loop (`0`).
- **Global hotkeys** — quick control without switching away from your active window.
- **Point picker & window selector** — pick coordinates directly under the cursor or choose from open desktop windows.
- **Built-in multilingual UI** — supports 11 languages out of the box (English, Vietnamese, Chinese, German, Spanish, French, Italian, Polish, Portuguese, Russian, and Turkish).
- **Persistent settings** — remembers your selected mode, target window, coordinates, interval, language, and saved macro profiles.

## Hotkeys

| Hotkey | Action |
|---|---|
| `F7` | Start / stop recording (Record modes) |
| `F8` | Start / stop clicking or macro playback |
| `F10` | Pick target point (or hold left click for 3 seconds) |
| `Esc` | Cancel point selection |

## Download

Download the latest release from [GitHub Releases](https://github.com/duykhang020806/BackgroundClickerWpf/releases/latest).

1. Download **`BackgroundClickerWpf-v1.0.0-win.zip`**.
2. Extract the archive and keep `BackgroundClickerWpf.exe` and `BackgroundClickerWpf.exe.config` in the same folder.
3. Run `BackgroundClickerWpf.exe`.

**Requirements:** Windows with **.NET Framework 4.7.2 or 4.8** (included on modern Windows versions; no .NET SDK required).

## Build from Source

### Prerequisites

- Windows
- .NET SDK 8.0+ (or Visual Studio with .NET Framework 4.7.2 targeting pack)

### Commands

```powershell
git clone https://github.com/duykhang020806/BackgroundClickerWpf.git
cd BackgroundClickerWpf

# Build Release binary
dotnet build .\BackgroundClickerWpf\BackgroundClickerWpf.csproj -c Release

# Build, package ZIP, and generate SHA256SUMS.txt
.\build.ps1
```

Packaged release files are generated under `artifacts\v1.0.0`. Use `-DotNetPath` to specify a custom `dotnet` executable if needed.

## Project Structure

```text
BackgroundClickerWpf/
├── BackgroundClickerWpf/
│   ├── I18n/                  # Localization engine
│   ├── Lang/                  # 11 UI language packs (JSON)
│   ├── Themes/                # WPF palette & control styles
│   ├── assets/                # Application icon
│   ├── fonts/                 # Bundled Roboto font
│   ├── AppSettings.cs         # XML settings persistence
│   ├── BackgroundFocusGuard.cs
│   ├── MacroProfileManager.cs # Macro profile storage & management
│   ├── MouseMacroRecorder.cs  # Input hook recording & replay
│   └── MainWindow.xaml(.cs)   # Main WPF interface
├── build.ps1                  # Release build & packaging script
└── README.md
```

## Local Data

Settings and macro profiles are stored locally under:

```text
%APPDATA%\BackgroundClickerWpf\
```

## License

Copyright © TheHolyOneZ 2026.

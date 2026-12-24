<p align="center"><img src="src/Klip/Assets/Klip.png" alt="Klip icon" width="144"></p>

<h1 align="center">Klip</h1>

<p align="center">Everything you copied is still here.</p>

<p align="center">
</p>

<p align="center">
  <a href="../../actions/workflows/release.yml"><img src="https://img.shields.io/github/actions/workflow/status/opngo/klip/release.yml?style=flat-square&amp;labelColor=120B36&amp;label=installers&amp;logo=githubactions&amp;logoColor=white" alt="Release build"></a>
  <a href="../../releases/latest"><img src="https://img.shields.io/github/release-date/opngo/klip?style=flat-square&amp;labelColor=120B36&amp;color=9B22F2&amp;label=released" alt="Release date"></a>
</p>

<p align="center">
</p>

<p align="center">
</p>

<p align="center">
  <a href="https://dotnet.microsoft.com"><img src="https://img.shields.io/badge/.NET-10-9B22F2?style=flat-square&amp;labelColor=120B36&amp;logo=dotnet&amp;logoColor=white" alt=".NET 10"></a>
  <a href="https://learn.microsoft.com/windows/apps/winui/winui3/"><img src="https://img.shields.io/badge/UI-WinUI%203-9B22F2?style=flat-square&amp;labelColor=120B36&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTEgMWgxMC41djEwLjVIMXpNMTIuNTAwIDFIMjN2MTAuNUgxMi41MDB6TTEgMTIuNTAwaDEwLjUwMFYyM0gxek0xMi41MDAgMTIuNTAwSDIzVjIzSDEyLjUwMHoiLz48L3N2Zz4%3D&amp;logoColor=white" alt="WinUI 3"></a>
  <a href="src/Klip"><img src="https://img.shields.io/badge/language-C%23%2014-9B22F2?style=flat-square&amp;labelColor=120B36" alt="C# 14"></a>
  <a href="#privacy"><img src="https://img.shields.io/badge/history-SQLite-9B22F2?style=flat-square&amp;labelColor=120B36&amp;logo=sqlite&amp;logoColor=white" alt="SQLite"></a>
  <a href="installer/Klip.iss"><img src="https://img.shields.io/badge/installer-Inno%20Setup-9B22F2?style=flat-square&amp;labelColor=120B36" alt="Inno Setup"></a>
</p>

<p align="center">
</p>

Klip is a clipboard manager for Windows 10 (1809 or later) and Windows 11. Everything you copy is kept.
Press **Win+V** anywhere, type to search, and press Enter to paste. Built with WinUI 3.

## Download

Pick a file from the **[latest release](../../releases/latest)**, or use the direct links on the [website](https://opngo.github.io/klip/).

| Windows | Installer | Portable |
| --- | --- | --- |
| 64-bit (x64), most PCs | `Klip<version>-setup-x64.exe` | `Klip<version>-portable-x64.zip` |
| ARM64, such as Snapdragon | `Klip<version>-setup-arm64.exe` | `Klip<version>-portable-arm64.zip` |
| 32-bit (x86) | `Klip<version>-setup-x86.exe` | `Klip<version>-portable-x86.zip` |

The installer needs no administrator rights. The portable version keeps its data in the folder `Data` next to `Klip.exe`.
Klip is not code-signed, so SmartScreen may warn about it. Choose "More info", then "Run anyway".

## Keys

| Key | Action |
| --- | --- |
| Up / Down | Move through the list |
| Enter | Paste into the app you came from |
| Ctrl+1 to Ctrl+9 | Paste that item of the list |
| Ctrl+Enter, Ctrl+C | Copy only |
| Ctrl+K | All actions, including "Paste as" |
| Ctrl+E | Edit the text |
| Ctrl+N | Write a new item |
| Ctrl+P / Ctrl+D / Ctrl+O | Pin / delete / open |
| Ctrl+Z | Bring back a deleted item, until Klip closes |
| Ctrl+Tab | Next filter: pinned items or one type |
| Ctrl+, | Settings |
| Esc | Close |

Point at an item to pin or delete it with the mouse. "Paste as" changes the text first: another color format, a link
without tracking or as Markdown, formatted JSON, one line, upper or lower case.

Enter pastes when Klip was opened with a shortcut. Opened from the tray icon, the previous app is
not known, so the entry is only copied.

## Win+V

While Klip runs, Win+V opens Klip instead of the clipboard panel of Windows. Windows itself is not changed: quit Klip, or
turn the option off in Settings, and Win+V works as before. Klip uses a keyboard hook for this, which only looks for that
one combination. While an app that runs as administrator has focus, Windows hides keys from Klip and shows its own panel.

## Settings

- **Look:** Standard, Midnight, Heat, Glass, Mica, Colorful or Plain, as a start for your own
- **Window:** acrylic (also dark, light and thin), Mica (also dark and Alt) or solid color, any background color, transparency, theme, corners, border, size, position
- **Preview:** on or off, left or right, list width, information table, font, text size, long lines
- **List:** item size, one to three lines of text, item icons (pictures, type icons or none), colored icons, bold titles, app and time, numbers, lines, buttons
- **Item effect:** gradient, large icon, both or none; on hover, also when selected, or always; color, strength, shape, speed
- **Websites:** icons, a service for missing icons, titles and cover images
- **History:** save images, save files, apps to ignore, history size, delete old items
- **Shortcuts and general:** Win+V, a second shortcut, single-click paste, move used items to the top, start with Windows

Acrylic and Mica look plain when "Transparency effects" is off in the Windows settings. Mica needs Windows 11.

## Privacy

Everything stays on your PC, unencrypted, in `%LOCALAPPDATA%\Klip` or in the `Data` folder of the portable version. Entries that password managers mark as private are skipped,
and so is everything from the apps you choose to ignore.

Klip goes online only for copied links, and each part can be turned off in Settings:

- **Icons** come from the website itself. Only its name is used, not the full link.
- **Previews** load the title and cover image from the website when you select a link. Links that look like a sign-in,
  password reset or other private link are skipped, and so are addresses in a local network.
- **Find missing icons** is off by default. It asks DuckDuckGo, which then learns the name of the website.

Clearing the history also deletes the saved icons, titles and covers.

## Build

In PowerShell, from this folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Run
```

This builds Klip, its installer and its portable version into `artifacts`, and starts the app.
Visual Studio is not needed. A missing .NET 10 SDK or Inno Setup is downloaded into `.tools`.

| Option | Effect |
| --- | --- |
| `-Run` | Start Klip after building |
| `-SkipInstaller` | Build only the app (faster) |
| `-Test` | Run the tests first |
| `-Arch x86`, `arm64`, `all` | Build for another architecture instead of x64, or for all three |
| `-Bump Minor` | 1.0.0 to 1.0.1, for small changes |
| `-Bump Major` | 1.0.1 to 1.1.0, for big changes |

## Releases

Every push to `main` that changes the app, or adds a version to [CHANGELOG.md](CHANGELOG.md), is tested, built for all
architectures and published as a release.

- **Version:** the newest one in `CHANGELOG.md`. It is also in the app and in the file names, such as
  `Klip1.4.1-setup-x64.exe`. `.\build.ps1 -Bump Minor` or `-Bump Major` starts the section for you.
  A push that changes the app without a new section becomes the last release + 0.0.1.
- **Description:** the section of that version in [CHANGELOG.md](CHANGELOG.md) if there is one, the commits since the last
  release, and the downloads.
- **No release:** write `[skip ci]` in the commit message.

The website in `site` is published to GitHub Pages when it changes and after every release, with the new version and
download links. Turn it on once under Settings > Pages > Source:
"GitHub Actions".

## License

[MIT](LICENSE). The website uses the fonts Pilowlava by Anton Moglia and Jérémy Landes, and Gulax by Morgan Gilbert, both
from [Velvetyne](https://velvetyne.fr) under the SIL Open Font License. See the [credits](site/credits.txt).

<p align="center"><img src="site/cover.jpg" alt="Klip" width="100%"></p>

Klip is a clipboard manager for Windows 10 (1809 or later) and Windows 11. Everything you copy is kept.
Press **Win+V** anywhere, type to search, and press Enter to paste. Built with WinUI 3.

## Download

| Windows | Installer | Portable |
| --- | --- | --- |
| 64-bit (x64), most PCs | [Klip-Setup-x64.exe](../../releases/latest/download/Klip-Setup-x64.exe) | [Klip-Portable-x64.zip](../../releases/latest/download/Klip-Portable-x64.zip) |
| ARM64, such as Snapdragon | [Klip-Setup-arm64.exe](../../releases/latest/download/Klip-Setup-arm64.exe) | [Klip-Portable-arm64.zip](../../releases/latest/download/Klip-Portable-arm64.zip) |
| 32-bit (x86) | [Klip-Setup-x86.exe](../../releases/latest/download/Klip-Setup-x86.exe) | [Klip-Portable-x86.zip](../../releases/latest/download/Klip-Portable-x86.zip) |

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
| Ctrl+P / Ctrl+D / Ctrl+O | Pin / delete / open |
| Ctrl+Z | Bring back a deleted item, until Klip closes |
| Ctrl+Tab | Next type in the filter |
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

- **Window:** acrylic (also dark, light and thin), Mica, Mica Alt or solid color, transparency, theme, size, position, preview, information table
- **List:** item size, item icons (pictures, type icons or none), colored icons, bold titles, app and time, lines, buttons
- **Item effect:** gradient, large icon, both or none; on hover, also when selected, or always; color, strength, shape, speed
- **Websites:** icons, a service for missing icons, titles and cover images
- **Shortcuts and general:** Win+V, a second shortcut, single-click paste, start with Windows, history size

Acrylic and Mica look plain when "Transparency effects" is off in the Windows settings. Mica needs Windows 11.

## Privacy

Everything stays on your PC, unencrypted, in `%LOCALAPPDATA%\Klip` or in the `Data` folder of the portable version. Entries that password managers mark as private are skipped.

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

Every push to `main` that changes the app is tested, built for all architectures and published as a release. Changes to
the website or to Markdown files alone do not make one.

- **Version:** the number in `VERSION` if it is newer than the last release, otherwise the last release + 0.0.1.
  For a big change, run `.\build.ps1 -Bump Major` before you commit.
- **Description:** the section of that version in [CHANGELOG.md](CHANGELOG.md) if there is one, the commits since the last
  release, and the downloads.
- **No release:** write `[skip ci]` in the commit message.

The website in `site` is published to GitHub Pages when it changes. Turn it on once under Settings > Pages > Source:
"GitHub Actions".

## License

[MIT](LICENSE). The website uses the fonts Pilowlava by Anton Moglia and Jérémy Landes, and Gulax by Morgan Gilbert, both
from [Velvetyne](https://velvetyne.fr) under the [SIL Open Font License](site/fonts).

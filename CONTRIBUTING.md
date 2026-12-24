# Contributing

You need Windows 10 or 11. Visual Studio is optional.

```powershell
.\build.ps1 -Test -Run -SkipInstaller
```

This runs the tests, builds Klip and starts it. A missing .NET 10 SDK is downloaded into `.tools`.

| Folder | Contents |
| --- | --- |
| `src/Klip/Core` | Logic without Windows: history, search, detection of types, settings |
| `src/Klip/Native`, `Services` | Clipboard, keyboard hook, pasting, website icons, startup |
| `src/Klip/Views` | The user interface |
| `tests/Klip.Tests` | Tests for `Core`. They also run on Linux and macOS. |
| `installer` | Inno Setup script |
| `site` | The website, one HTML file |

`build.ps1` must also work in Windows PowerShell 5.1, so keep it ASCII only.

The newest version in `CHANGELOG.md` is the version of Klip. `.\build.ps1 -Bump Minor` starts a new section: describe your
change there for users.

Commit messages are added to the release description, so write them for users: "Fix paste into Excel" rather than "wip".
Messages that start with "Fix" are listed under Fixes.

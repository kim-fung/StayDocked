<p align="center"><img src="design/logo.png" width="112" alt="StayDocked logo"></p>

<h1 align="center">StayDocked</h1>

<p align="center"><b>Keep one window in view while everything else goes full size.</b><br>
A tiny, free app for Windows 10 and 11.</p>

<p align="center">
  <a href="https://github.com/kim-fung/StayDocked/releases">Download</a> ·
  <a href="#how-to-use-it">How to use it</a> ·
  <a href="#good-to-know">Good to know</a>
</p>

<p align="center"><img src="docs/before-after.svg" width="100%" alt="Without StayDocked, a maximized document covers the chat window. With StayDocked, the document stops beside the chat, so both stay visible."></p>

Dock your chat, notes or music at the side of the screen. When you maximize another window, it fills the space that's left instead of covering the one you docked.

## How to use it

Click the StayDocked icon near the clock and choose a window. To switch sides, click the left or right of the little screen. **Put back** returns the window to where it was. The strip in the tray icon lights up blue while a window is docked.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/choose-dark.png">
    <img src="docs/choose-light.png" width="48%" alt="The StayDocked panel listing three open windows to dock: Chat, Notes and Music">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/docked-dark.png">
    <img src="docs/docked-light.png" width="48%" alt="The StayDocked panel showing Chat docked on the right, with a Put back button">
  </picture>
</p>

| What you want | How |
|---|---|
| Dock the window you're using | Press **Ctrl+Alt+D** |
| Put it back | Press **Ctrl+Alt+D** in that window, or drag it away by its title bar |
| Change the width | Drag the docked window's inner edge |
| Free the space for a while | Minimize the docked window |

If another app already uses Ctrl+Alt+D, StayDocked uses Ctrl+Shift+Alt+D instead. The panel shows which one you have.

## Install

1. Download `StayDocked.exe` from [Releases](https://github.com/kim-fung/StayDocked/releases).
2. Put it somewhere you'll keep it, then open it.
3. To have it ready every day, turn on **Start with Windows** in the panel.

It's a single file under 100 KB, with nothing else to install on an up-to-date PC. The app isn't signed, so Windows may show a warning the first time you open it.

**To remove it:** turn off **Start with Windows**, right-click the tray icon and choose **Quit**, then delete the file. Your settings are in `%LocalAppData%\StayDocked`, which you can delete too.

## Good to know

- **Private:** there's no account, and the app never goes online.
- **One at a time:** you can dock one window. Docking another swaps them.
- **Some windows can't be docked:** this includes fixed-size windows and apps running as administrator.
- **Several monitors:** this hasn't been tested yet. If something looks wrong, please [open an issue](https://github.com/kim-fung/StayDocked/issues).

## For developers

StayDocked is written in C# with WPF on .NET Framework 4.8, which Windows already includes. It reserves space using the same Windows feature as the taskbar. To build it, you need a recent .NET SDK:

```powershell
dotnet publish src/StayDocked -c Release -o publish
```

<details>
<summary>Running the checks and making a release</summary>

The checks open real windows and move the mouse, so leave the PC alone while they run:

```powershell
dotnet run --project tests/StayDocked.Checks -c Release
```

Add these after `--`:

- `--no-input` runs the checks that don't need the mouse or keyboard. It waits until the PC is idle and stops if you use it.
- `--ui=<folder>` also checks the panel and saves pictures of it.
- The path to `StayDocked.exe` also tests the shortcut with Edge and File Explorer.

To make a release, change `Version` in `src/StayDocked/StayDocked.csproj`, update `RELEASE_NOTES.md` and push a matching tag, such as `v0.3.1`. GitHub builds the app and saves a draft release to check and publish.

</details>

## License

[MIT](LICENSE) © 2026 Kim Fung

<p align="center"><img src="design/logo.png" width="112" alt="StayDocked logo"></p>

<h1 align="center">StayDocked</h1>

<p align="center"><b>Keep one window in view, even when you maximize another.</b><br>
Dock an app to the side of your screen on Windows 10 and 11. Free, tiny and open source.</p>

<p align="center">
  <a href="https://github.com/kim-fung/StayDocked/releases">Download</a> ·
  <a href="#how-to-use-it">How to use it</a> ·
  <a href="#common-questions">Common questions</a> ·
  <a href="#good-to-know">Good to know</a>
</p>

<p align="center"><img src="docs/before-after.svg" width="100%" alt="Without StayDocked, a maximized document covers the chat window. With StayDocked, the document stops beside the chat, so both stay visible."></p>

StayDocked keeps one app always visible while you work. Dock Teams, WhatsApp, Spotify, your notes or a video at the left or right edge, and it reserves that space, like the taskbar does. When you maximize another window, it fills the space that's left instead of covering the one you docked.

## How to use it

<p align="center"><img src="docs/demo.gif" width="720" alt="Maximizing a report covers the chat window. After docking the chat with Ctrl+Alt+D, the maximized report stops beside it."></p>

Click the StayDocked icon near the clock and choose a window. To switch sides, click the left or right of the little screen. **Put back** returns the window to where it was. The strip in the tray icon lights up blue while a window is docked.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/choose-dark.png">
    <img src="docs/choose-light.png" width="48%" alt="The StayDocked panel listing three open windows to dock: Chat, Notes and Music">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/docked-dark.png">
    <img src="docs/docked-light.png" width="48%" alt="The StayDocked panel showing Chat docked on the right, with a Put back button and an Always dock Chat switch">
  </picture>
</p>

| What you want | How |
|---|---|
| Dock the window you're using | Press **Ctrl+Alt+D** |
| Put it back | Press **Ctrl+Alt+D** in that window, or drag it away by its title bar |
| Swap between the last two windows you docked | Press **Ctrl+Shift+Alt+D** |
| Dock an app whenever it opens | Dock it, then turn on **Always dock** in the panel |
| Change the width | Drag the docked window's inner edge. Each app keeps its own width |
| Choose another screen | Click its number in the panel, which appears when you have more than one |
| Change a shortcut | Click it in the panel, then press the new keys |
| Free the space for a while | Minimize the docked window |

If another app already uses Ctrl+Alt+D, StayDocked docks with Ctrl+Shift+Alt+D instead, and you can choose a new shortcut for swapping. The panel always shows the ones you have.

## Install

1. Download `StayDocked.exe` from [Releases](https://github.com/kim-fung/StayDocked/releases).
2. Put it somewhere you'll keep it, then open it.
3. To have it ready every day, turn on **Start with Windows** in the panel.

It's a single file of about 100 KB, with nothing else to install on an up-to-date PC. The app isn't signed, so Windows may show a warning the first time you open it.

**To remove it:** turn off **Start with Windows**, right-click the tray icon and choose **Quit**, then delete the file. Your settings are in `%LocalAppData%\StayDocked`, which you can delete too.

## Common questions

### How is this different from Windows Snap?

Snap puts windows side by side, but maximizing one still covers the other. With StayDocked, the docked window keeps its space, so you can maximize, switch and close other apps beside it.

### Why not use an always-on-top app?

An always-on-top window floats over your other apps and hides whatever is behind it. A docked window has its own space, so nothing is hidden.

### Can I use it with PowerToys FancyZones?

They do different jobs. FancyZones arranges windows into layouts, while StayDocked reserves space that maximized windows can't cover. Using them together hasn't been tested.

### Is it like OneNote's "Dock to Desktop"?

Yes, it's the same idea, but for almost any app.

### Which apps can I dock?

Most windows you can resize, including browsers, chat, notes, music and video apps. The exceptions are below.

## Good to know

- **Private:** there's no account, and the app never goes online.
- **One at a time:** you can dock one window. Docking another swaps them. **Always dock** also works for one app at a time.
- **Some windows can't be docked:** this includes fixed-size windows and apps running as administrator.
- **Arm PCs:** it works on Windows 11. Windows 10 on Arm hasn't been tested and may not work.
- **Several monitors:** you can choose a screen, but this has only been tested with simulated ones. If you unplug that screen, the window should move to another and return when you reconnect it. If something looks wrong, please [open an issue](https://github.com/kim-fung/StayDocked/issues).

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

To make a release, change `Version` in `src/StayDocked/StayDocked.csproj`, update `RELEASE_NOTES.md` and push a matching tag, such as `v0.4.0`. GitHub builds the app and saves a draft release to check and publish.

</details>

## License

[MIT](LICENSE) © 2026 Kim Fung

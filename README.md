# InputLock

Lock your keyboard, mouse and touchpad on Windows, so you can wipe the keyboard, let a child watch a video, or step
away without anything being typed or clicked. The screen stays visible.

InputLock is a single portable `.exe` of about 275 KB. It needs no installer, no admin rights and no extra runtime; it
runs on Windows 11 and on Windows 10 version 1903 or later.

<p align="center">
  <img src="docs/screenshots/main.png" width="400" alt="InputLock main window">
  <img src="docs/screenshots/main_keyboard_locked.png" width="400" alt="Main window while the keyboard is locked">
</p>

## Features

- **Three lock modes:** keyboard only, mouse and touchpad only, or both.
- **Global shortcuts** that work from any app: `Ctrl+Alt+K`, `Ctrl+Alt+M` and `Ctrl+Alt+B`. You can change them all.
- **Safe unlocking:**
  - With the keyboard locked and the mouse free, click **Unlock keyboard** in the app.
  - Any lock: press your secret unlock combo, which you choose at first start.
  - Keyboard locked: type your password and press Enter. Nothing appears while you type.
- **Automatic unlock**, if you want it: every lock ends by itself after 1, 2, 5 or 10 minutes.
- **A safety check before a full lock:** you must prove you remember your combo or password before both the keyboard
  and the mouse are locked.
- **Touchpad switch-off** during a mouse lock, which also stops gestures, not just the cursor.
- **A badge that stays out of the way:** a frosted-glass label says what's locked for 3 seconds, then shrinks to a small
  see-through padlock at the top of the screen. Clicks pass through it, and it never steals focus or reacts to typing.
- **Protected unlock settings:** changing the password, and seeing or changing the unlock combo, needs your current
  password.
- **One window** with a sidebar, plus a **tray icon** with all actions.
- **Start with Windows** and a **Start menu shortcut**, both optional. They update themselves when you move the `.exe` and
  open it from its new place.
- **No stuck keys:** keys held when a lock starts, such as the shortcut you pressed, are released normally.

<p align="center">
  <img src="docs/screenshots/badge.png" width="640" alt="Frosted-glass locked badge over the top of a browser">
  <br>
  <img src="docs/screenshots/badge_small.png" width="640" alt="The same badge after 3 seconds, now a small padlock">
</p>

<p align="center">
  <img src="docs/screenshots/lock_test.png" width="400" alt="Check before a full lock">
  <img src="docs/screenshots/security.png" width="400" alt="Security page">
</p>

## Download and run

1. Download `InputLock.exe` from the [Releases](../../releases) page.
2. Run it. On first start, choose your password, your secret unlock combo and whether to show InputLock in the Start menu.
3. Optional: under **Options**, turn on **Start with Windows**. You can also change the Start menu choice there.

To update, exit InputLock from its tray menu and replace the `.exe`. Your settings are kept.

The `.exe` isn't code-signed, so Windows may show "Windows protected your PC". Click **More info**, then **Run anyway**.

## How to unlock

| Lock | How to unlock |
|---|---|
| Keyboard | Click the tray icon, then **Unlock keyboard**. The combo and password also work |
| Mouse and touchpad | Your secret unlock combo |
| Keyboard and mouse | Your secret unlock combo, **or** type your password and press Enter (Esc clears what you typed) |
| Any, with automatic unlock on | Wait. While only the keyboard is locked, the app shows the time left |
| Emergency | `Ctrl+Alt+Del`, then Task Manager, then end InputLock. If the touchpad stays off afterwards, start InputLock again and it switches the touchpad back on |

## Privacy and storage

- Settings are stored in `%APPDATA%\InputLock\settings.ini`.
- The password is stored only as a salted PBKDF2-SHA256 hash. It can't be recovered: if you forget it, use **Security**,
  then **Forgot your password?** to reset InputLock and set it up again.
- **Start with Windows** adds one entry for your user account under
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, and switching it off removes it.
- For its glass effect, the badge blurs a copy of the small screen area behind it. The copy stays in memory and is dropped
  after 3 seconds; it's never saved.
- Nothing is sent anywhere; InputLock makes no network connections.
- Sharing the `.exe` never shares your settings or password.

## Limits

These come from Windows and the hardware, not from InputLock:

- No app can block `Ctrl+Alt+Del`, the power button or lid, or Fn keys that the laptop handles in its firmware.
- InputLock runs without admin rights, so input isn't blocked while an admin window (such as Task Manager) has focus.
- **Touchpad switch-off** needs Windows 11 version 24H2 or later and a precision touchpad. Some PCs ignore the direct
  "touchpad off" setting. InputLock then turns off "Leave touchpad on when a mouse is connected", which only takes
  effect while Windows sees a mouse as connected. Where neither works, the mouse block still stops the cursor, clicks,
  taps and scrolling, but touchpad gestures may get through.
- InputLock is meant to keep hands, children and pets out. Its password stops casual changes, not someone determined:
  anyone using your unlocked PC can reset InputLock or delete its settings file. For security when you walk away, lock
  Windows with `Win+L`.

## How it works

- Low-level keyboard and mouse hooks (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`) run on their own thread and drop input while
  locked. They are re-installed every few seconds in case Windows ever removes them.
- The touchpad is switched off with `SPI_SETTOUCHPADPARAMETERS`. It is switched back on at unlock and on exit, and
  after a crash the next time InputLock starts.
- The badge is a per-pixel-alpha layered window, marked click-through and no-activate. Its white is 30% transparent,
  over blurred glass at first and over the bare screen once it's small.
- The UI is Windows Forms with custom-drawn Fluent controls on .NET Framework 4.8, which is built into Windows.

## Building from source

You don't need Visual Studio or any SDK. The C# compiler that ships with Windows is enough.

Both builds are written to `dist\InputLock.exe` and replace what's there, so exit InputLock first if it runs from that
folder. For a test build, where every lock auto-unlocks after 60 seconds (safe while developing), run:

```
.\build.cmd
```

For the final build, run:

```
.\build.cmd -Release
```

| Folder | Contents |
|---|---|
| `src/` | The app. `SelfTest.cs` is only included in test builds |
| `tools/MakeIcons.cs` | Draws the icons at build time |
| `tests/LockTest.cs` | End-to-end test harness |
| `docs/screenshots/` | Images used in this README |

### Running the tests

The build also creates the test harness. Run it against a build:

```
.\build\LockTest.exe dist\InputLock.exe build\test-output --release
```

It checks blocking, pass-through, stuck keys, the unlock combo, the password, the touchpad switch-off and the automatic
unlock. Leave out `--release` when testing a test build; that run also checks the safety auto-unlock and clicks through
every page of the window. Test keystrokes never reach your apps, but your own keyboard and mouse pause for a few seconds
at a time while it runs.

## License

InputLock is released under the [MIT License](LICENSE). You are free to use, modify and share it.

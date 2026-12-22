# InputLock

Lock your keyboard, mouse and touchpad on Windows, so you can wipe the keyboard, let a child watch a video, or step
away without anything being typed or clicked. The screen stays visible.

InputLock is a single portable `.exe` of about 250 KB. It needs no installer, no admin rights and no extra runtime; it
runs on Windows 11 and on Windows 10 version 1903 or later.

<p align="center">
  <img src="docs/screenshots/main.png" width="420" alt="InputLock main window">
  <img src="docs/screenshots/main_keyboard_locked.png" width="420" alt="Main window while the keyboard is locked">
</p>

## Features

- **Three lock modes:** keyboard only, mouse and touchpad only, or both.
- **Global shortcuts** that work from any app: `Ctrl+Alt+K`, `Ctrl+Alt+M` and `Ctrl+Alt+B`. You can change them all.
- **Safe unlocking:**
  - With the keyboard locked and the mouse free, click **Unlock keyboard** in the app.
  - Any lock: press your secret unlock combo (default `Ctrl+Alt+U`).
  - Keyboard locked: type your password and press Enter. Nothing appears while you type.
- **A safety check before a full lock:** you must prove you remember your combo or password before both the keyboard
  and the mouse are locked.
- **Touchpad switch-off** during a mouse lock, which also stops gestures, not just the cursor.
- **A small, semi-transparent badge** at the top of the screen that says what's locked. You can see through it, clicks
  pass through it, and it never steals focus.
- **Tray icon** with all actions. Optional **Start menu shortcut**, which updates itself when you move the `.exe` and
  open it from its new place.
- **No stuck keys:** keys held when a lock starts, such as the shortcut you pressed, are released normally.

<p align="center">
  <img src="docs/screenshots/badge_keyboard.png" width="640" alt="Semi-transparent locked badge over a browser's address bar">
</p>

<p align="center">
  <img src="docs/screenshots/lock_test.png" width="420" alt="Check before a full lock">
  <img src="docs/screenshots/settings.png" width="380" alt="Settings">
</p>

## Download and run

1. Download `InputLock.exe` from the [Releases](../../releases) page.
2. Run it. On first start, choose your unlock password.
3. Optional: click **Add to Start menu**.

The `.exe` isn't code-signed, so Windows may show "Windows protected your PC". Click **More info**, then **Run anyway**.

## How to unlock

| Lock | How to unlock |
|---|---|
| Keyboard | Click the tray icon, then **Unlock keyboard**. The combo and password also work |
| Mouse and touchpad | Your secret unlock combo |
| Keyboard and mouse | Your secret unlock combo, **or** type your password and press Enter (Esc clears what you typed) |
| Emergency | `Ctrl+Alt+Del`, then Task Manager, then end InputLock. If the touchpad stays off afterwards, start InputLock again and it switches the touchpad back on |

## Privacy and storage

- Settings are stored in `%APPDATA%\InputLock\settings.ini`.
- The password is stored only as a salted PBKDF2-SHA256 hash.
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
- InputLock is meant to keep hands, children and pets out. For security when you walk away, lock Windows with `Win+L`.

## How it works

- Low-level keyboard and mouse hooks (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`) run on their own thread and drop input while
  locked. They are re-installed every few seconds in case Windows ever removes them.
- The touchpad is switched off with `SPI_SETTOUCHPADPARAMETERS`. It is switched back on at unlock and on exit, and
  after a crash the next time InputLock starts.
- The badge is a per-pixel-alpha layered window, 30% transparent, marked click-through and no-activate.
- The UI is Windows Forms with custom-drawn Fluent controls on .NET Framework 4.8, which is built into Windows.

## Building from source

You don't need Visual Studio or any SDK. The C# compiler that ships with Windows is enough.

For a test build, where every lock auto-unlocks after 60 seconds (safe while developing), run:

```
.\build.cmd
```

For the final build, written to `dist\InputLock.exe`, run:

```
.\build.cmd -Release
```

| Folder | Contents |
|---|---|
| `src/` | The app |
| `tools/MakeIcons.cs` | Draws the icons at build time |
| `tests/LockTest.cs` | End-to-end test harness |
| `docs/screenshots/` | Images used in this README |

### Running the tests

The build also creates the test harness. Run it against a build:

```
.\build\LockTest.exe dist\InputLock.exe build\test-output --release
```

It checks blocking, pass-through, stuck keys, the unlock combo, the password and the touchpad switch-off. Leave out
`--release` when testing a test build; that run also checks the safety auto-unlock. Test keystrokes never reach your
apps, but your own keyboard and mouse pause for a few seconds while it runs.

## License

InputLock is released under the [MIT License](LICENSE). You are free to use, modify and share it.

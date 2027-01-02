# InputLock privacy policy

Last updated: 2 January 2027. Applies to InputLock 2.0.0 and later.

InputLock works entirely on your PC. It makes no network connections, has no accounts, ads, analytics or tracking, and
sends nothing to the developer or anyone else.

## What is stored on your PC

InputLock saves one settings file, `%APPDATA%\InputLock\settings.ini`, in your Windows user profile. It contains:

- **Your password, as a salted PBKDF2-SHA256 hash.** The password itself is never saved.
- **Your unlock combo and lock shortcuts.** These are saved as key codes and are not encrypted, so someone who can open
  the file could work out your unlock combo.
- **Your preferences**, such as the badge, touchpad and automatic unlock settings.

If you turn them on, InputLock also adds a startup entry for your Windows account (**Start with Windows**) and a Start
menu shortcut. Both contain only the location of the app.

## What is used but not saved

- **Key presses and mouse input.** InputLock handles these to block them, to recognize your shortcuts and to check your
  password or combo. What you type is kept in memory only as long as needed for that, and is never saved or sent.
- **A small part of the screen.** For its glass effect, the badge blurs a copy of the area behind it. The copy stays in
  memory and is dropped after about 3 seconds.

InputLock writes no log by default. If you start it with the `--log` option, it writes times, lock and unlock events and
error details to the file you choose. It never writes what you type.

## Deleting your data

Switch off **Start with Windows** and the Start menu shortcut in InputLock, exit it from its tray menu, then delete the
`%APPDATA%\InputLock` folder. Removing only the app leaves these behind.

## Downloads and GitHub

InputLock is downloaded from GitHub. GitHub and, if you use it, Windows Package Manager have their own privacy policies.

## Changes and questions

Changes to this policy are published on this page. For questions, open an issue at
<https://github.com/jamil-at/InputLock/issues>. Issues are public, so don't include your password or unlock combo.

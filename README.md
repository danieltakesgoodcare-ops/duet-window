# Duet Window for Windows (unofficial)

Claude Duet has apps for iPhone, Android and Mac, but none for Windows (as of December 2026). This small tray app gives it a window of its own on Windows.

**Unofficial.** Not made, endorsed or supported by Anthropic. Claude is a trademark of Anthropic. You need your own Claude account with a plan that includes Duet.

**▶ [Watch the start-to-finish tour (MP4)](docs/tour.mp4)**

[![Watch the Duet Window start-to-finish tour](docs/tour.jpg)](docs/tour.mp4)

## What it does

- Opens `claude.ai/duet` in its own window, without tabs or an address bar
- **Ctrl + Alt + D** shows or hides it, from any program
- Can stay on top of other windows and start with Windows
- Keeps its own sign-in, apart from your normal browser
- **Laptop link:** starts [Claude Code's Remote Control](https://code.claude.com/docs/en/remote-control) in one folder you choose, so Duet can ask Claude Code to do work there

## Install

1. Download `DuetWindow.exe` from [Releases](../../releases) and put it in a folder where it can stay.
2. Double-click it. Windows may warn you, because the file isn't signed. If you'd rather not trust a download, build it yourself (below).
3. Sign in once in the window.

It needs Windows 10 or 11 with Microsoft Edge or Google Chrome. Nothing else gets installed.

## Build it yourself

Download this repository and double-click `build.cmd`. It uses the compiler that comes with Windows, downloads nothing, and runs the tests first. All the code is in one file, `DuetWindow.cs`.

## The laptop link

Duet runs in the cloud and can't see files on a Windows computer. Claude Code can. To connect them:

1. Install [Claude Code](https://code.claude.com/docs) and sign in with the same account.
2. Right-click the tray icon and choose **Start the laptop link**. Pick one project folder, not your whole user folder.
3. The first time in a new folder, Claude Code has to ask you whether you trust it. The app offers to open it for that: answer, type `/exit`, and start the link again.
4. In Duet's settings, allow access to Claude Code sessions. Then ask Duet for something in that folder.

Claude Code still asks before risky steps, the way you set it up. Close its window to end the link. It is off until you start it.

## Safety

- The app never reads, clicks or changes anything inside the Claude page. It only opens the page in Edge or Chrome.
- Browser extensions and browser sync are off in this window, so nothing else runs next to your chat.
- It has no server, no tracking and no update check, and it never sees your password.
- It doesn't pass an Anthropic API key from your system on to Claude Code.
- Its files are in `%LOCALAPPDATA%\DuetWindow`. The folder `browser` in there holds your sign-in, so don't share it.

## Remove it

Turn off **Start with Windows** in the tray menu, choose **Exit**, then delete the exe and `%LOCALAPPDATA%\DuetWindow`.

MIT license.

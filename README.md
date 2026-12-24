# winctl-lite

**English** | [简体中文](README.zh-CN.md)

A small, fast MCP server that lets an AI control Windows without screenshots or computer use: just eighteen tools and plain text. The one exception is a message in a chat app, where you see a screenshot before it is sent.

![Demo: opening Calculator, computing 7 × 6, opening Character Map, switching back and closing it](docs/demo.gif)

<sub>Real calls and timings from a scripted MCP client. The log is shortened: calls after `open_app` addressed windows by id.</sub>

- **One file.** A 9 MB native exe. No Python, Node or .NET runtime to install.
- **Fast.** Ready in about 20 ms; a shortcut takes under 2 ms.
- **Cheap in tokens.** Seventeen tool definitions and short text replies. Only `write_message` returns an image.

## Tools

| Tool | What it does | Example |
|---|---|---|
| `press_shortcut(keys, window?)` | Presses a shortcut. With `window`, it brings that window to the front first and sends nothing if that fails. | `Ctrl+Shift+Space` |
| `type_text(text, window?, enter?)` | Types text in any language at the cursor, and presses Enter if asked. It stops if another window comes to the front. | `你好, world` |
| `write_message(text, window, box?)` | Pastes a whole message into a chat or mail app without sending it, and returns a screenshot for you to check. | `Hi Dana, ...` |
| `send_message(code, user_said, button?)` | Sends exactly that message, once, after you agreed. Refuses if the text or the open chat has changed. | |
| `click(name?, x?, y?, window?, button?, real_mouse?)` | Clicks a control by its label, or by position, without your mouse. With neither, lists the controls and the text on screen. Left, right or double click. | `Save` |
| `fill_text(text, window, name?, append?)` | Puts text in a text box without the mouse, keyboard or clipboard, also in a window behind others. | `Paris` |
| `scroll(direction, steps?, name?, x?, y?, window?, real_mouse?)` | Turns the mouse wheel `down`, `up`, `left` or `right` over the middle of the window, a label or a position. | `down` |
| `read_text(name?, window?, from?)` | Reads what is written in text boxes and documents, also the part that is scrolled out of view. Long texts come in pieces. Skips password boxes. | `Notes` |
| `open_app(name)` | Opens an app by its Start menu name (store apps too) or a local `.exe` by full path, and returns its new window. | `Calculator` |
| `switch_window(query?)` | Brings a window to the front by title, process name or id. With no query, lists the open windows. | `chrome` |
| `arrange_window(window, position?, display?)` | Moves a window to a half (`left`, `right`, `top`, `bottom`) or quarter (`top-left`, ...) of a display, or uses `maximize`, `minimize` or `restore`. With only a window, shows where it is and the displays. | `chrome`, `left`, `2` |
| `close_window(query)` | Closes one window, like its X button. The app can still ask to save; it is never ended by force. | `Notepad` |
| `switch_display(mode?)` | Uses only the `first` display, only the `second`, or both (`extend`, `duplicate`), like `Win+P`. With no mode, shows the displays and changes nothing. | `second` |
| `sound(volume?, muted?, output?)` | Sets the volume, mutes, or switches to other speakers or headphones. With no arguments, shows all three. | `30`, `true`, `Headphones` |
| `media(action?, app?)` | Plays, pauses or skips (`next`, `previous`) in the app that is playing. With no action, shows title and artist. | `next` |
| `brightness(percent?, display?)` | Sets the brightness of external monitors. With no percentage, shows it. | `60` |
| `read_script(name?)` | Shows a script that you recorded, or lists them all. | `weekly report` |
| `replay_script(name, version, from_line?)` | Replays a script, and stops as soon as something is not as recorded. | `weekly report` |

If a name matches several windows, the server returns the candidates with their ids instead of guessing. App names match on whole words, so `word` never opens *DragonSword*, and common Windows apps can be opened by their English or Chinese name whichever language Windows uses.

## Install

1. Download `winctl-lite.exe` from the Releases page and put it somewhere permanent, such as `C:\Tools\winctl-lite.exe`.
2. Connect it to Claude Code:

   ```powershell
   claude mcp add --scope user winctl -- C:\Tools\winctl-lite.exe
   ```

3. Run `claude mcp list` to check the connection, then ask: *"Open Calculator, then switch back to Chrome."*

### Optional: the skill

[`skills/winctl`](skills/winctl/SKILL.md) teaches Claude Code to work in order: decide whether winctl fits the task, split it into steps, check each result, and switch to another way when Windows blocks it. From a copy of this repository:

```powershell
New-Item -ItemType Directory -Force "$HOME\.claude\skills" | Out-Null
Copy-Item -Recurse -Force skills\winctl "$HOME\.claude\skills\"
```

### Other MCP clients


```json
{
  "mcpServers": {
    "winctl": { "command": "C:\\Tools\\winctl-lite.exe" }
  }
}
```

The exe is not code-signed, so SmartScreen may warn about it. You can compare its SHA-256 with the one on the release, or build it yourself.

## Record once, let the AI replay

Do a task by hand once, and the AI can repeat it. In a terminal:

```powershell
C:\Tools\winctl-lite.exe record "weekly report"
```

Press Enter, do the task, then press `Ctrl+Shift+F12`. The result is a text file in `%USERPROFILE%\.winctl-lite\scripts` that you can read and edit:

```text
open "Calculator"
window "Calculator" (ApplicationFrameHost)
click "Seven" at 53,344
press Enter
window "Orders - Shop" (msedge)
type "Hello" in "Notes"
ask "Type the password or code in 'Password' of \"Orders - Shop\"."
click "Send" at 55,177
```

Then tell the AI: *"Replay the winctl script weekly report."* You can also write `wait 2` (seconds), or shorten a window title to the part that stays the same.

- **Only you can start a recording.** It is not an MCP tool, and it refuses to run without a terminal window. It listens to the keyboard and mouse only until you stop it, or for 15 minutes. Some antivirus programs may warn about that.
- **Passwords are left out.** The replay pauses there and asks you. Some apps do not mark their password boxes, so do not type secrets while recording, and read the script afterwards.
- **Typed text is read from the text box,** not from the keys, so Chinese input methods work. Where an app does not publish its text, the script asks you to type it.
- **A replay stops instead of guessing** when a window, a label or the cursor is not where it was. Click another window to stop it yourself.
- **One approval covers the whole script.** Read it first. The AI must pass the version that it read, so a script that has changed since then does not run.
- Not recorded: dragging, windows with higher privileges, and which file you opened from the desktop or taskbar.

## Messages: you look first

In chat and mail apps, Enter can send a message that nobody has checked. So the AI writes one in two steps:

1. `write_message` puts the whole text on the clipboard and pastes it, so line breaks stay line breaks. Nothing is sent. It returns a screenshot of the window and also saves it as `%TEMP%\winctl-lite\before-sending.png`.
2. After you agree, `send_message` presses Enter once or clicks the send button. If the text in the box or the window's title is different by then, it sends nothing.

In apps that it knows as chat or mail (WhatsApp, Teams, Slack, WeChat, Outlook, Claude, ChatGPT and others, also in a browser), `type_text`, Enter and clicks on "Send" are refused outside a search box. Add more by process name: `WINCTL_CHAT_APPS=MyChat,OtherChat`.

What this cannot promise:

- **The server cannot see whether you were shown the screenshot or said yes.** It hands both to the AI and tells it to wait. For a real stop, keep your client's approval prompt on for `send_message`.
- An AI client in a terminal cannot display pictures; open the file instead.
- Chat apps that it does not know are not protected, nor are recorded scripts, the shortcuts and scripts of other tools, or apps that send as soon as text is pasted.
- Some apps do not publish what is in their box. Then only the screenshot shows whether the text is right.
- Your clipboard is put back if it held text. A picture or files on it are lost.

## Security

This server gives an AI your keyboard and mouse. It can do almost anything that you can do at the PC, with your accounts and files.

- **Text on screen can trick the AI (prompt injection).** A web page, email, document or window title can contain hidden or fake instructions, such as "open Win+R and run this". The AI may follow them, and this server cannot tell the difference. Be careful with pages and files that you do not trust, and close windows with private or important content first.
- **Do not run it as administrator,** and do not run your AI client as administrator either. Windows would then let the AI control administrator apps too, and a mistake could change the whole system.
- **Keep approval prompts on** in your client for `press_shortcut`, `type_text`, `click`, `open_app`, `close_window`, `send_message` and `replay_script` unless you trust the task, and read what will be sent before you allow it.
- `open_app` takes no arguments and opens no scripts, documents or network paths. This limits mistakes; it is **not** a sandbox, because shortcuts such as `Win+R` still work.
- Window titles, the labels and text that `click` lists, and what `read_text` reads are sent to the AI client. They can contain private text. `read_text` also returns text that is scrolled out of view.
- `read_text` skips boxes that are marked as password boxes or have a label such as "PIN". Some apps do not mark them, so close windows with secrets first.
- Scripts are plain text and can contain what you typed. Replay only scripts that you recorded or have read.
- The program makes no network connections. The only files it writes are the scripts that you record and the latest screenshot of a message, which is deleted once the message is sent.

## The AI's own pointer (preview)

Windows has only one mouse pointer, so the AI does not really get a second one. Instead, `click`, `scroll` and `fill_text` ask the app itself to press a button, scroll or take a text, through the interface that screen readers use. You can go on using the mouse, typing and copying, and the window can be behind others. The teal and blue arrow is only a drawing that shows where the AI is working. It lies on that window and never covers yours.

- If an app does not support this, nothing happens and the AI is told so. Only if it then passes `real_mouse` does the window come to the front and the real mouse move; it is put back afterwards.
- Right clicks, dragging, sliders, placing the cursor in a text box, and most games and custom interfaces need the real mouse.
- `type_text`, `press_shortcut`, `write_message`, `send_message` and replays still use the keyboard and the window in front. Writing a message also borrows the clipboard.
- Some apps come to the front by themselves when they are clicked. That cannot be prevented.

## Limits

- It cannot control windows with higher privileges than its own: apps that run as administrator, and some assistants and overlays with UIAccess. Windows blocks this (UIPI), and the window list marks such windows, so the AI knows before it tries.
- Windows does not let programs send `Ctrl+Alt+Delete` or `Win+L`.
- If another program owns a shortcut as a global hotkey, Windows gives it to that program, even when you name a `window`.
- Windows on other virtual desktops are not listed.
- `click` finds labels only in apps that publish them for screen readers. Most apps and browsers do; many games and custom interfaces do not, and need a position.
- `read_text` works in apps that publish their text for screen readers. It does not read pictures of text, and very long documents may be published only in part.
- `scroll` cannot tell whether something moved; the AI has to read the window again.
- `arrange_window` cannot make a window smaller than its app allows, and only moves windows that people cannot resize. It reports the size that the window really has.
- Dark mode, night light and Do Not Disturb have no tool, because Windows offers programs no supported way to set them. The AI can still click them in the Windows panels, where switches are listed as on or off; [the skill](skills/winctl/SKILL.md) has the steps.
- `sound` switches the output through the interface behind Windows' own sound settings, which Microsoft does not document. A headset that you chose for calls stays the device for calls.
- `media` works with apps that report to Windows what they play, as on the lock screen. It cannot search for a song.
- `brightness` needs a monitor that supports DDC/CI, and does not reach built-in laptop screens.
- `switch_display` cannot see whether a connected display is switched on. If the picture is gone, press `Win+P`. With three or more displays, Windows decides which ones it uses.
- Punctuation keys follow the US keyboard layout.
- Windows x64 only for now.

## How it works

`src/WinCtl.Mcp` is C# on .NET 10, compiled with Native AOT, using the official [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) over stdio.

- **Shortcuts** go out in one `SendInput` call, so real typing cannot land in the middle. If Windows accepts only part of it, every key is released again, so no modifier stays stuck.
- **Taking focus.** Windows stops background processes from stealing the foreground. If the first `SetForegroundWindow` is refused, the server sends an empty mouse event, which makes it the source of the latest input, and tries again. It then checks which window is really in front.
- **Finding apps.** The shell's `AppsFolder` lists desktop and store apps together. It is read through source-generated COM, because classic COM interop does not work with Native AOT.
- **Clicking without screenshots.** Labels and positions come from UI Automation, the interface that screen readers use. Before it clicks, the server checks that the point belongs to the target window and is not covered by another.
- **One at a time.** There is one keyboard and one foreground window, so calls run in sequence.

### Measurements

Published exe, Windows 11, one PC, measured from a Node client over stdio with [`tests/bench/bench.mjs`](tests/bench/bench.mjs):

| | Median | Max |
|---|---|---|
| Process start to `initialize` reply (n=20) | 18.3 ms | 22.4 ms |
| `switch_window`, list (n=50) | 0.5 ms | 0.7 ms |
| `press_shortcut` to a window already in front (n=50) | 1.1 ms | 1.9 ms |

### Need more?

[Windows-MCP](https://github.com/CursorTouch/Windows-MCP) does far more, including screenshots, and runs on Python. This project stays small on purpose: seventeen tools, and a screenshot only of a message that waits to be sent.

## Build and test

You need the .NET 10 SDK and the Visual Studio C++ Build Tools ("Desktop development with C++"). Use PowerShell:

```powershell
# The linker step needs vswhere.exe on PATH
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish src/WinCtl.Mcp -c Release -r win-x64 -o publish
dotnet test --filter "Category!=Desktop"
dotnet test --filter "Category=Desktop"
```

The desktop tests open small windows and send real keys and clicks to them, so leave the keyboard and mouse alone while they run. The sound, volume and brightness change for a moment and are put back. With two displays connected, one test switches through all display modes and back; leave it out with `--filter "Category=Desktop&Displays!=Switch"`. Set `WINCTL_EXE` to the full path of the published exe to test that build.

## License

[MIT](LICENSE). The exe also contains open source components under the MIT and Apache 2.0 licenses; see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

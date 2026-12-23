# winctl-mcp

**English** | [简体中文](README.zh-CN.md)

A small, fast MCP server that lets an AI control Windows with no screenshots and no computer use: just six tools and plain text.

![Demo: opening Calculator, computing 7 × 6, opening Character Map, switching back and closing it](docs/demo.gif)

<sub>Real calls and timings from a scripted MCP client. The log is shortened: calls after `open_app` addressed windows by id.</sub>

- **One file.** An 8 MB native exe. No Python, Node or .NET runtime to install.
- **Fast.** Ready in about 20 ms; a shortcut takes under 2 ms.
- **Cheap in tokens.** Six tool definitions and short text replies, never an image.

## Tools

| Tool | What it does | Example |
|---|---|---|
| `press_shortcut(keys, window?)` | Presses a shortcut. With `window`, it brings that window to the front first and sends nothing if that fails. | `Ctrl+Shift+Space` |
| `type_text(text, window?, enter?)` | Types text in any language at the cursor, and presses Enter if asked. It stops if another window comes to the front. | `你好, world` |
| `click(name?, x?, y?, window?, button?)` | Clicks a control by its label, or by position. With neither, lists the controls and the text on screen. Left, right or double click. | `Save` |
| `open_app(name)` | Opens an app by its Start menu name (store apps too) or a local `.exe` by full path, and returns its new window. | `Calculator` |
| `switch_window(query?)` | Brings a window to the front by title, process name or id. With no query, lists the open windows. | `chrome` |
| `close_window(query)` | Closes one window, like its X button. The app can still ask to save; it is never ended by force. | `Notepad` |

If a name matches several windows, the server returns the candidates with their ids instead of guessing. App names match on whole words, so `word` never opens *DragonSword*, and common Windows apps can be opened by their English or Chinese name whichever language Windows uses.

## Install

1. Download `winctl-mcp.exe` from the Releases page and put it somewhere permanent, such as `C:\Tools\winctl-mcp.exe`.
2. Connect it to Claude Code:

   ```powershell
   claude mcp add --scope user winctl -- C:\Tools\winctl-mcp.exe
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
    "winctl": { "command": "C:\\Tools\\winctl-mcp.exe" }
  }
}
```

The exe is not code-signed, so SmartScreen may warn about it. You can compare its SHA-256 with the one on the release, or build it yourself.

## Security

This server gives an AI your keyboard. Keep your client's approval prompts on for `press_shortcut`, `type_text`, `click`, `open_app` and `close_window` unless you trust the task.

- `open_app` takes no arguments and opens no scripts, documents or network paths. This limits mistakes; it is **not** a sandbox, because shortcuts such as `Win+R` still work.
- Window titles, and the labels and text that `click` lists, are sent to the AI client. They can contain private text.
- The server makes no network connections and writes no files.

## Limits

- It cannot control windows with higher privileges than its own: apps that run as administrator, and some assistants and overlays with UIAccess. Windows blocks this (UIPI), and the window list marks such windows, so the AI knows before it tries.
- Windows does not let programs send `Ctrl+Alt+Delete` or `Win+L`.
- If another program owns a shortcut as a global hotkey, Windows gives it to that program, even when you name a `window`.
- Windows on other virtual desktops are not listed.
- `click` finds labels only in apps that publish them for screen readers. Most apps and browsers do; many games and custom interfaces do not, and need a position.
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
| Process start to `initialize` reply (n=20) | 17.1 ms | 21.5 ms |
| `switch_window`, list (n=50) | 0.7 ms | 1.0 ms |
| `press_shortcut` to a window already in front (n=50) | 1.3 ms | 2.1 ms |

### Need more?

[Windows-MCP](https://github.com/CursorTouch/Windows-MCP) does far more, including clicks and screenshots, and runs on Python. This project stays small on purpose.

## Build and test

You need the .NET 10 SDK and the Visual Studio C++ Build Tools ("Desktop development with C++"). Use PowerShell:

```powershell
# The linker step needs vswhere.exe on PATH
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish src/WinCtl.Mcp -c Release -r win-x64 -o publish
dotnet test --filter "Category!=Desktop"
dotnet test --filter "Category=Desktop"
```

The desktop tests open small windows and send real keys and clicks to them, so leave the keyboard and mouse alone while they run. Set `WINCTL_EXE` to the full path of the published exe to test that build.

## License

[MIT](LICENSE)

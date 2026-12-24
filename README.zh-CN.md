# winctl-lite

[English](README.md) | **简体中文**

一个又小又快的 MCP server，让 AI 不用截图、不用 computer use，直接控制 Windows。只有十八个工具，只返回文字。唯一的例外：在聊天程序里发消息前，会先给你看截图。

![演示：打开计算器，算 7 × 6，打开字符映射表，切回计算器并关闭字符映射表](docs/demo.gif)

<sub>由脚本化的 MCP 客户端真实调用，耗时为实测。记录有简化：`open_app` 之后的调用实际用窗口 id 指定窗口。</sub>

- **单个文件：**9 MB 的原生 exe，不用装 Python、Node 或 .NET 运行时。
- **快：**约 20 ms 启动，按一次快捷键不到 2 ms。
- **省 token：**只有十七个工具定义和简短的文字结果，只有 `write_message` 会传一张图。

## 工具

| 工具 | 作用 | 例子 |
|---|---|---|
| `press_shortcut(keys, window?)` | 按快捷键。指定 `window` 时会先切到该窗口，切换失败就不按。 | `Ctrl+Shift+Space` |
| `type_text(text, window?, enter?)` | 在光标处输入任何语言的文字，可选输入后按 Enter。中途有别的窗口跑到最前就停止。 | `你好, world` |
| `write_message(text, window, box?)` | 把整条消息贴进聊天或邮件程序，不发送，并返回截图给你检查。 | `你好 Dana，……` |
| `send_message(code, user_said, button?)` | 你同意后，把刚才那条消息发送一次。文字或打开的聊天变了就不发。 | |
| `click(name?, x?, y?, window?, button?, real_mouse?)` | 按名字或位置点击，不动你的鼠标。两者都不给就列出可点的东西和画面上的文字。支持左键、右键、双击。 | `Save` |
| `fill_text(text, window, name?, append?)` | 直接把文字放进输入框，不用鼠标、键盘和剪贴板，窗口也不用到前面。 | `Paris` |
| `scroll(direction, steps?, name?, x?, y?, window?, real_mouse?)` | 滚动鼠标滚轮：`down`、`up`、`left`、`right`。默认在窗口中间滚，也可以指定名字或位置。 | `down` |
| `read_text(name?, window?, from?)` | 读出文本框和文档里写的内容，包括滚出画面的部分。太长就分段读，跳过密码框。 | `Notes` |
| `open_app(name)` | 按开始菜单里的名称打开程序（包括商店应用），或用完整路径打开本地 `.exe`，并返回新窗口。 | `Calculator` |
| `switch_window(query?)` | 按标题、进程名或 id 切换窗口。不传参数则列出所有窗口。 | `chrome` |
| `arrange_window(window, position?, display?)` | 把窗口放到某个屏幕的一半（`left`、`right`、`top`、`bottom`）或四分之一（`top-left` 等），或最大化（`maximize`）、最小化（`minimize`）、还原（`restore`）。只传窗口则显示它在哪里和有哪些屏幕。 | `chrome`、`left`、`2` |
| `close_window(query)` | 关闭一个窗口，相当于点右上角的 X。程序仍可提示保存，不会强制结束。 | `Notepad` |
| `switch_display(mode?)` | 切换显示器：只用第一个（`first`）、只用第二个（`second`）、扩展（`extend`）或复制（`duplicate`），等于 `Win+P`。不传参数只显示现状，不做改动。 | `second` |
| `sound(volume?, muted?, output?)` | 调音量、静音，或换到别的音箱、耳机。不传参数时显示这三项的现状。 | `30`、`true`、`Headphones` |
| `media(action?, app?)` | 控制正在播放的程序：播放、暂停、下一首（`next`）、上一首（`previous`）。不传参数时显示歌名和歌手。 | `next` |
| `brightness(percent?, display?)` | 调外接显示器的亮度。不传百分比时只显示现状。 | `60` |
| `read_script(name?)` | 查看你录好的脚本。不传名字就列出全部。 | `周报` |
| `replay_script(name, version, from_line?)` | 重放脚本，发现和录制时不一样就停下。 | `周报` |

匹配到多个窗口时，会返回候选和 id，不会乱猜。程序名按整个单词匹配，所以 `word` 不会打开 *DragonSword*；常见的 Windows 程序用中文名或英文名都能打开，不管系统是哪种语言。

## 安装

1. 从 Releases 页面下载 `winctl-lite.exe`，放到固定位置，例如 `C:\Tools\winctl-lite.exe`。
2. 连接 Claude Code：

   ```powershell
   claude mcp add --scope user winctl -- C:\Tools\winctl-lite.exe
   ```

3. 用 `claude mcp list` 检查连接，然后试试：“打开计算器，再切回 Chrome。”

### 可选：skill

[`skills/winctl`](skills/winctl/SKILL.md) 教 Claude Code 按顺序做事：先判断 winctl 能不能做，再拆成步骤，逐步检查结果，被 Windows 挡住时换别的办法。在本仓库的文件夹里运行：

```powershell
New-Item -ItemType Directory -Force "$HOME\.claude\skills" | Out-Null
Copy-Item -Recurse -Force skills\winctl "$HOME\.claude\skills\"
```

### 其他 MCP 客户端


```json
{
  "mcpServers": {
    "winctl": { "command": "C:\\Tools\\winctl-lite.exe" }
  }
}
```

exe 没有代码签名，SmartScreen 可能会警告。你可以核对 Release 上的 SHA-256，或自己编译。

## 录一遍，让 AI 重放

手动做一遍，以后让 AI 照着做。在终端里运行：

```powershell
C:\Tools\winctl-lite.exe record "周报"
```

按 Enter 开始，做完后按 `Ctrl+Shift+F12` 停止。脚本是文本文件，保存在 `%USERPROFILE%\.winctl-lite\scripts`，看得懂，也能改：

```text
open "Calculator"
window "Calculator" (ApplicationFrameHost)
click "Seven" at 53,344
press Enter
window "Orders - Shop" (msedge)
type "你好" in "Notes"
ask "Type the password or code in 'Password' of \"Orders - Shop\"."
click "Send" at 55,177
```

然后对 AI 说：“重放 winctl 脚本 周报”。你也可以自己加 `wait 2`（等 2 秒），或把窗口标题缩短成不会变的那部分。

- **只有你能开始录制。**它不是 MCP 工具，没有终端窗口就不会运行。只在录制期间监听键盘和鼠标，最长 15 分钟。有些杀毒软件可能会因此报警。
- **不录密码。**重放到密码框会停下来让你自己填。有些程序不会标明密码框，所以录制时别输入密码，录完也要看一遍脚本。
- **文字读自输入框，**不是读按键，所以支持中文输入法。程序不公开文字时，脚本会改为请你自己输入。
- **对不上就停，不会猜。**窗口、按钮名字或光标位置和录制时不同就停下。点一下别的窗口也能让它停。
- **一次确认会放行整个脚本，**所以要先看内容。AI 必须带上它读过的版本号，脚本改过就不会运行。
- 不会录：拖动、权限更高的窗口，以及你从桌面或任务栏打开的是哪个文件。

## 发消息：你先看，再发送

在聊天和邮件程序里，按 Enter 可能会把没人检查过的消息发出去。所以 AI 分两步做：

1. `write_message` 把整段文字放进剪贴板再粘贴，换行还是换行，不会发送。它返回窗口截图，也存成 `%TEMP%\winctl-lite\before-sending.png`。
2. 你同意后，`send_message` 才按一次 Enter，或点发送按钮。如果这时框里的文字或窗口标题变了，就不发送。

在它认识的聊天和邮件程序里（WhatsApp、Teams、Slack、微信、Outlook、Claude、ChatGPT 等，在浏览器里也算），除了搜索框，`type_text`、Enter 和点击“发送”都会被拒绝。可以按进程名添加更多：`WINCTL_CHAT_APPS=MyChat,OtherChat`。

它不能保证的事：

- **它看不到你有没有真的看到截图、有没有说可以。**它只能把截图交给 AI，并要求 AI 等你回答。想真正拦住，请在客户端里保留 `send_message` 的确认提示。
- 终端里的 AI 客户端显示不了图片，要自己打开那个文件。
- 不认识的聊天程序、录好的脚本、其他工具，以及一粘贴就发送的程序，都拦不住。
- 有些程序不公开框里的文字，这时只能靠截图判断对不对。
- 剪贴板原来是文字会放回去；是图片或文件就会丢失。

## 安全

这个 server 等于把键盘和鼠标交给 AI。你在电脑上能做的事，它几乎都能用你的账号和文件去做。

- **画面上的文字可能骗 AI 操作电脑（提示词注入）。**网页、邮件、文档或窗口标题里可能藏着假指令，例如“按 Win+R 运行这个”。AI 可能会照做，而这个 server 分辨不出来。打开不信任的网页和文件时要小心，并先关掉有私人或重要内容的窗口。
- **不要用管理员身份运行它，**也不要用管理员身份运行你的 AI 客户端。否则 AI 也能控制管理员程序，一次失误就可能改动整个系统。
- **保留确认提示。**除非你信任当前任务，否则请保留客户端对 `press_shortcut`、`type_text`、`click`、`open_app`、`close_window`、`send_message` 和 `replay_script` 的确认提示，允许之前先看清楚要发送什么。
- `open_app` 不接受参数，也不打开脚本、文档和网络路径。这只能减少误操作，**不是**沙箱，因为 `Win+R` 之类的快捷键仍然可用。
- 窗口标题、`click` 列出的名字和文字，以及 `read_text` 读到的内容会发给 AI 客户端，其中可能有私人内容。`read_text` 也会读到滚出画面的文字。
- `read_text` 会跳过标明是密码的框，以及名字像“密码”“PIN”的框。有些程序不会标明，所以请先关掉有机密内容的窗口。
- 脚本是纯文本，可能包含你输入过的内容。只重放自己录的或看过的脚本。
- 程序不联网，只会写入你录制的脚本，以及最近一条消息的截图；消息发送后截图会删除。

## AI 自己的鼠标（测试版）

Windows 只有一个系统鼠标，所以 AI 不会真的多出一个鼠标。`click`、`scroll` 和 `fill_text` 改成直接请程序按下按钮、滚动或写入文字，和屏幕阅读器用的是同一套接口。你可以同时用鼠标、打字、复制，窗口也可以被别的窗口挡住。青蓝色箭头只是一幅画，用来显示 AI 在操作哪里；它贴在那个窗口上面，不会盖住你自己的窗口。

- 程序不支持时什么都不做，并直接告诉 AI。只有 AI 明确传入 `real_mouse`，才会把窗口切到前面、借用真鼠标，用完放回原处。
- 右键、拖动、滑块、在输入框里放光标，以及大多数游戏和自绘界面，只能用真鼠标。
- `type_text`、`press_shortcut`、`write_message`、`send_message` 和重放脚本仍然要用键盘和最前面的窗口；写消息还会借用剪贴板。
- 有些程序被点击后会自己跳到最前面，拦不住。

## 限制

- 不能控制权限比它高的窗口：以管理员身份运行的程序，以及一些带 UIAccess 特权的助手和悬浮窗。这是 Windows 的限制（UIPI），遇到时会明确报错。
- Windows 不允许程序发送 `Ctrl+Alt+Delete` 和 `Win+L`。
- 如果某个快捷键被别的程序注册为全局快捷键，Windows 会把它交给那个程序，即使你指定了 `window`。
- 不列出其他虚拟桌面上的窗口。
- `click` 只能找到程序公开给屏幕阅读器的名字。多数程序和浏览器都有；很多游戏和自绘界面没有，只能用位置点击。
- `read_text` 只能读程序公开给屏幕阅读器的文字，读不了图片里的字；很长的文档，程序可能只公开一部分。
- `scroll` 不知道画面有没有真的动，AI 要再读一次窗口才知道。
- `arrange_window` 不能把窗口缩得比程序允许的更小；不能调大小的窗口只会移动。结果会写明窗口的实际大小。
- 深色模式、夜间模式和勿扰没有专门的工具，因为 Windows 没有给程序提供正式的设置方法。AI 仍然可以在 Windows 自己的面板里点它们，开关会标明是开还是关；步骤写在 [skill](skills/winctl/SKILL.md) 里。
- `sound` 切换输出设备，用的是 Windows 声音设置背后的接口，微软没有公开说明它。你为通话单独选的耳机不会被改掉。
- `media` 只对会把播放信息告诉 Windows 的程序有效，也就是锁屏上能看到歌名的那些。它不能搜歌。
- `brightness` 需要显示器支持 DDC/CI，也调不了笔记本自带的屏幕。
- `switch_display` 不知道接着的显示器有没有开电源。如果没有画面，按 `Win+P` 切回来。接了三台以上时，由 Windows 决定用哪几台。
- 标点键按美式键盘布局处理。
- 目前只支持 Windows x64。

实现原理、实测数据和编译方法见[英文版](README.md#how-it-works)。

## 许可证

[MIT](LICENSE)。exe 里还包含 MIT 和 Apache 2.0 许可的开源组件，见 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。

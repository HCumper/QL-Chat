# QL Chat

QL Chat is a conversational client for the Sinclair QL. The front end is written in Structured SuperBASIC. A Windows console bridge written in F# on .NET 8 calls OpenAI or OpenRouter Free and exchanges plain-text files with Q-emuLator or QPC II.

The source code is available on [GitHub at HCumper/QL-Chat](https://github.com/HCumper/QL-Chat).

## Portable Windows release

Extract the release ZIP and double-click **Start QL Chat.cmd**. Use your existing QPC II or Q-emuLator installation, .NET 8 Runtime (x64), and an API key from an OpenAI organization with credits. [Download the latest release](https://github.com/HCumper/QL-Chat/releases/latest) · [Portable release instructions](Portable.md)

To package the checked-in Windows bridge and QL client, run `.\New-QLChatZip.ps1 -Destination <output.zip>` from PowerShell.

## Use other AI services

The portable Windows ZIP uses OpenAI. The repository also includes OpenRouter Free, which connects to OpenRouter using its own account and API key.

### Use OpenRouter Free

Install the [Windows .NET 8 Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0), extract this repository to a writable folder, then double-click **Start-QLChatFree.cmd**. It runs the included QPC emulator. On the first launch, click **Open OpenRouter keys**, sign up or sign in, and create a regular API key. Paste the key into QL Chat's setup window and choose **Save and start**. You can use the free router without buying credits or creating an OpenAI account. [OpenRouter Free Models Router](https://openrouter.ai/docs/cookbook/get-started/free-models-router-playground)

Windows encrypts the key for your account under `%LOCALAPPDATA%\QLChat`. Start QL Chat the same way next time. To replace the key, run `.\Start-QLChatFree.cmd -ConfigureOpenRouter`. A Windows desktop shortcut named **QL Chat Free** does the same first-time setup in the `C:\Source\QLChat` installation.

This mode always sends ordinary chat to `openrouter/free`, which chooses a free model. Streaming, Stop, file attachments, and BASIC previews use the normal QL controls. `/model` and `/effort` display the free router and automatic effort. `/search` and web citations are available in OpenAI mode. Chats started in OpenRouter mode are saved in `shared-openrouter-chats` beside the mailbox.

For an existing Q-emuLator setup, run `.\Launch-QLChat.ps1 -OpenRouterFree` from the repository. To run the bridge directly, set `OPENROUTER_API_KEY` in its Windows environment and start it with the folder you have mounted as the mailbox.

```powershell
& .\runtime\windows\QLChat.Bridge.exe .\shared --openrouter-free
```

### Use a specific model or provider

OpenRouter Free chooses from the free models available for each request. Selecting a specific model such as Claude through OpenRouter would require a named-model option in the bridge and the relevant OpenRouter credits for a paid model. Direct access to another provider, such as Anthropic, DeepSeek, or Kimi, would require adding that provider's authentication, request format, and streaming support to the F# bridge. This can use the same QL client and mailbox. [OpenRouter model selection](https://openrouter.ai/docs/quickstart)

## Desktop launcher

Double-click **QL Chat** on the Windows desktop. The launcher loads the workspace API key, starts the bridge, and opens Q-emuLator with its own [configuration](QL%20Chat.QCF). Slot 1 mounts `C:\Source\QLChat\shared`, and the [boot program](ql/boot) starts the Turbo-compiled client as a separate QDOS job. Close the Q-emuLator window to stop the bridge.

Press **Ctrl+C on the QL keyboard** to switch between QL Chat and SuperBASIC. With the JS ROM used by the Q-emuLator launcher, switching back to chat repaints the full screen, including after a SuperBASIC program changes the display mode. **F4** also repaints QL Chat. `/quit` closes the chat job. To start it again in the same emulator session, enter `EXEC mdv1_qlchat_exe` at the SuperBASIC prompt. [QDOS keyboard switching](https://superbasic-manual.readthedocs.io/en/latest/Appendices/Appendix12.html)

Double-click **QL Chat QPC** to start QPC II 5.02 with SMSQ/E 3.38. The dedicated profile mounts the same `shared` folder as `DOS1_`. Its [boot program](ql/qpc_boot) renames the DOS device to `MDV_` and starts the same compiled chat job. QPC uses the same saved chats, so close the other QL Chat emulator before starting this one. Closing QPC stops the bridge. Use **Ctrl+C** to cycle between console windows until the one you want is visible. QL Chat repaints as soon as its window is active.

For the bundled QPC SMSQ/E 3.38 image, the launcher generates a separate `qlchat-smsqe.bin` that fixes missed Ctrl+C presses when the Windows keyboard driver has already translated the key. QPC loads it with `-os`. The original `smsqe.bin` stays available, and other SMSQ/E builds use their own keyboard driver code.

**QL Chat Debug** opens Q-emuLator with a visible PowerShell console showing bridge status. The shortcuts run [Launch-QLChat.ps1](Launch-QLChat.ps1). Run the script with `-Demo` from PowerShell to test offline. Add `-Qpc` for QPC or `-DebugConsole` to see bridge status.

Git contains copies of the [desktop shortcuts](desktop), the [published Windows bridge](runtime/windows), and the [QPC runtime and boot profile](runtime/qpc). The shortcuts use the existing `C:\Source\QLChat` layout. To restore this installation, close QL Chat and run the following from the checkout.

```powershell
$installedRuntime = 'C:\Source\codex-workspace\artifacts\qlchat'
New-Item -ItemType Directory -Force $installedRuntime, .\shared | Out-Null
Copy-Item .\runtime\windows, .\runtime\qpc -Destination $installedRuntime -Recurse -Force
Copy-Item .\ql\boot, .\ql\qlchat_exe, .\ql\qlchat_bas, .\ql\turbo_tk -Destination .\shared -Force
Copy-Item .\desktop\*.lnk -Destination ([Environment]::GetFolderPath('DesktopDirectory')) -Force
```

For subsequent releases, refresh the tracked runtime copies from the tested installation. Git ignores the live mailbox, saved chats (including offline demo chats), and attachments. Q-emuLator and the .NET 8 runtime are separate installs.

## Start the bridge manually

From `C:\Source\QLChat`, create a mailbox and copy in the compiled QL client.

```powershell
New-Item -ItemType Directory -Force .\shared | Out-Null
Copy-Item .\ql\qlchat_exe, .\ql\turbo_tk .\shared\
```

This workspace has an API key loader and a published bridge. The executable needs the .NET 8 runtime. On another machine, supply `OPENAI_API_KEY` in the Windows process environment.

```powershell
. C:\Source\codex-workspace\Use-OpenAI.ps1
& C:\Source\codex-workspace\artifacts\qlchat\windows\QLChat.Bridge.exe .\shared
```

To run from source with the .NET 8 SDK, use the same working directory and API key configuration.

```powershell
dotnet run --project .\Bridge\QLChat.Bridge.fsproj -- .\shared
```

The Windows default is `gpt-4.1-mini`. Set `QLCHAT_MODEL` before starting the bridge to change that default. Append `--demo` after `.\shared` for an offline echo test that shows whether the previous prompt reached the bridge. The demo works without an API key. Leave the console running while chatting and press Ctrl+C to stop it.

## Start the QL client manually

1. In Q-emuLator, use the JS ROM with 640 KiB RAM and enable Toolkit II. If Toolkit II is loaded but its commands are inactive, enter `TK2_EXT` at the SuperBASIC prompt.
2. On microdrive slot 1, select **Attach Directory** and choose `C:\Source\QLChat\shared`, the same directory the bridge is watching.
3. Before starting any jobs, enter `LRESPR mdv1_turbo_tk` at the SuperBASIC prompt to load the QDOS edition of Turbo Toolkit if it is not already resident. Then enter `EXEC mdv1_qlchat_exe`. The desktop launcher loads the toolkit at boot. [Turbo Toolkit manual](https://www.sinclairql.net/djw/docs/ebooks/QL%20Turbo%20Toolkit%20User%20Manual%20-%20Simon%20N%20Goodwin.pdf#page=24)

## Try other QL emulators

QPC II and Q-emuLator have tested launchers. Other emulators need manual setup and testing. The key requirement is a writable QL drive backed by the same live directory that the Windows bridge watches. For example, SMSQmulator has an SFA host-directory device and supports Q-emuLator file headers. [SMSQmulator documentation](https://www.wlenerz.com/smsqmulator/index.html), [file header support](https://www.wlenerz.com/smsqmulator/version.html)

1. Map a host folder to a writable QL device such as `sfa1_`. Check that Windows can see a file created by the QL and that the QL can read and delete a file created by Windows. A virtual disk image can hold the program, while the mailbox needs live access to the individual files.
2. The supplied client looks for `mdv1_`. If your emulator can expose the shared folder under that name, use the supplied executable. Otherwise, change `share$` in `ql/qlchat.ssb` to the mapped device and [rebuild the client](#edit-and-regenerate-the-client). Transfer `qlchat_exe` with its QDOS executable header intact, load Turbo Toolkit, then `EXEC` the job from its QL device.
3. Run the bridge in offline demo mode and send a short prompt. Check that a reply arrives before trying an API-backed session. Also check screen repaint and interpreter-memory operations on the emulator's ROM or SMSQ/E build before relying on them.

```powershell
& .\runtime\windows\QLChat.Bridge.exe .\shared --demo
```

## Run on a real Sinclair QL

Real hardware is an untested port. Start by transferring the compiled job and the Toolkit files to QL storage using a transfer method that preserves QDOS file headers. An expanded-memory QL is the starting point for testing, since the Q-emuLator profile uses 640 KiB and the stock 128 KiB configuration is unverified. The Windows PC still runs the bridge and holds the API key. [QL file transfer guide](https://sinclairql.net/djw/gen/pcqlxfer/index.html)

- **With a live host-backed drive**, use the same [manual mailbox setup](#try-other-ql-emulators) and set `share$` to that drive if needed. A microdrive cartridge, floppy, or SD card can transfer the program to the QL. Live chat also needs a connection that delivers each request and reply while both programs are running.
- **With a serial link**, connect the QL's `SER2` port to a PC serial port or USB-to-RS-232 adapter using a cable wired for your QL model. First verify text can travel in both directions. QL Chat would then need a serial transport on the QL and in the bridge, or a relay that copies the [mailbox files](#mailbox-format) in both directions. Start with a short offline request and reply before adding streaming and Stop. [QL serial cabling guide](https://www.sinclairql.net/djw/gen/serial/serial.html)

## Use QL Chat

Type a question and press **Enter**. Replies appear as display lines become available. **Esc** stops an incoming reply or clears the draft when idle. **Up/Down** scroll the transcript. **Left/Right** recall earlier prompts for editing, and **Backspace** or **Ctrl+Left** erases the last character.

Press **F1** or type `/help` to see the full slash-command list. Press **Esc**, **Enter**, or **F1** to return to your chat. Use **F1** to look up a command while keeping the prompt you are typing.

| Command | Action |
| --- | --- |
| `/new` | Start a separate chat. Its first prompt supplies the initial title. |
| `/chats` or `/chats 2` | List saved chats and their IDs, twelve per page. |
| `/open ID` | Reopen a saved chat and continue it, including after relaunch. |
| `/model` | Show the selected model and a numbered list. Use `/model 2` or `/model gpt-6-luna` to select a model. |
| `/effort` | Show the selected reasoning effort and available options. Use `/effort low`, for example, to change it. |
| `/search QUESTION` | Search the web and show numbered citations in the answer. |
| `/sources` | Select a citation with **Up/Down**, then press **Enter** to open it in your Windows browser. **Left/Right** change pages. **Esc** returns to chat. |
| `/source NUMBER` | Open a citation directly, such as `/source 2` for `[2]`. |
| `/attach` | Choose a Windows file with **Up/Down** and **Enter**. **Left/Right** change pages and **Esc** goes back. |
| `/detach` | Clear the current attachment and working program from the chat. |
| `/savebasic` | Save and attach the current SuperBASIC listing. |
| `/loadbasic` or `/loadbasic file` | Preview and confirm loading a reply's listing or the current attachment. `/loadbasic` can recover the most recent proposal after a later chat message. |
| `/rename TITLE` | Rename the open chat. |
| `/export` | Export the open chat as a plain-text file on Windows. |
| `/delete`, then `/delete yes` | Move the open chat to the archive. |
| `/help` and `/quit` | Open the slash-command list or close the QL Chat job. |

The bridge saves the full transcript in `C:\Source\QLChat\shared-chats`, alongside the mailbox. Exports and archived chats go in its `exports` and `archive` subfolders. Demo chats use `shared-demo-chats`. Use `/chats` after relaunch to select a conversation. The QL shows up to 240 display lines and recalls up to eight prompts from the current session. Reopening a chat also restores its most recent prompt for recall.

The prompt field accepts one line of up to 2,000 printable ASCII characters. The counter shows the draft length, including the `/search ` prefix when used. The bridge resends the latest eight successful turns as context and requests `store: false` for each API call. Stopped and incomplete replies remain marked in the saved transcript. Use one client and one bridge per mailbox. [OpenAI conversation state](https://developers.openai.com/api/docs/guides/conversation-state)

Model and effort selections apply to the next prompt in any chat and survive relaunch. `/model default` restores the Windows default. `/effort auto` uses the selected model's default. Switching to a model that cannot use the selected effort resets it to auto and shows a notice. Your API project determines which models you can use. For reasoning models, the bridge budgets more tokens and allows up to four minutes per reply. Press **Esc** to cancel during reasoning. [OpenAI reasoning effort](https://developers.openai.com/api/docs/guides/reasoning#reasoning-effort)

Search uses the selected model. If it rejects the web tool, try `/model gpt-6-luna`. Search answers appear when the API’s citations are ready. A URL keeps its number throughout the chat, and sources remain available when you reopen or export that chat. Demo mode supplies two sample sources without making an API request. [OpenAI web search guide](https://developers.openai.com/api/docs/guides/tools-web-search)

### Ask about a file

Copy a file to `C:\Source\QLChat\shared-attachments` and type `/attach` on the QL. The picker supports plain-text `.txt`, `.log`, `.bas`, `.ssb`, and `.lst` files and their QL underscore equivalents. It accepts files up to 128 KiB in UTF-8, BOM-marked UTF-16, or Windows-1252. For a larger log, copy the relevant excerpt into a smaller text file.

Select a file and press **Enter**, then type a question normally. The file name appears above the transcript. QL Chat saves a text snapshot with the chat and includes it in ordinary questions to OpenAI until you replace it or use `/detach`. Reopening the chat restores the attachment. Select the file again to refresh the snapshot after an edit. Explicit `/search` requests leave the file contents out of the request.

### Work with the program in SuperBASIC memory

Ask in chat for a program and say where you want it loaded. For example, “Write a SuperBASIC program that prints the first 20 prime numbers and put it in interpreter memory.” QL Chat previews the proposed listing. Press **Y** to back up and replace the program in memory, or **Esc** to cancel. Then ask for a change in the same chat, such as “Make it ask how many primes to print.” The next edit uses the verified listing from the previous load.

If the program in memory differs from that listing, QL Chat stops before loading a proposed edit. Use `/savebasic` to refresh the working program and ask for the edit again. The slash commands also let you manage the program directly.

1. Enter `/savebasic` in QL Chat. It saves a snapshot on the shared drive and attaches the listing to your chat.
2. To load a revision, ask for the complete, numbered SuperBASIC listing in one code block. Enter `/loadbasic` to preview the latest reply or `/loadbasic file` to preview the current attachment.
3. Press **Y** to back up the current listing and replace the program in memory, or **Esc** to cancel. QL Chat shows the backup filename. To restore later, enter `LOAD` with that filename at the SuperBASIC prompt. Run the new program separately when you choose. [SuperBASIC SAVE](https://superbasic-manual.readthedocs.io/en/latest/S/save.html), [SuperBASIC LOAD](https://superbasic-manual.readthedocs.io/en/latest/L/load.html)

These commands work directly from QL Chat with the Q-emuLator launcher's JS ROM and the QPC launcher's SMSQ/E. Leave the main interpreter (Job 0) at an empty command prompt before using either command. QPC briefly brings Job 0 to the foreground while it carries out the transfer and then returns to QL Chat. The workflow transfers printable ASCII listings up to 128 KiB. Backups contain the listing. Loading replaces the program and clears its runtime state. QL Chat accepts ascending line numbers and loads the listing for inspection before you run it. Snapshots, staged listings, and backups stay in the shared Windows folder.

## Edit and regenerate the client

Edit [qlchat.ssb](ql/qlchat.ssb). The included `qlchat_bas` was generated using SSB 2.8.0. To regenerate it with SSB, copy `qlchat.ssb` to `ram1_qlchat_ssb` as ASCII with LF line endings. With the SSB prerequisites loaded, run the translator and copy `ram1_qlchat_bas` back to Windows. Follow the [SSB build and runtime setup](https://github.com/SinclairQL/StructuredSuperBasic).

```basic
SETENV "SSBWORK=ram1_"
SETENV "SSBWORK2=ram1_"
SETENV "SSBSTART=100"
SETENV "SSBINC=10"
EXECUTE_W "ram1_ssb280_exe";"qlchat"
```

The `share$` assignment in the SSB source sets the QL device prefix. To rebuild the desktop client, compile the generated listing with Turbo 5.09. Prepend these directives before line 100 and adjust the report device for your build environment.

```basic
10 TURBO_taskn "QL Chat"
20 TURBO_objfil "ram1_qlchat_exe"
30 TURBO_repfil "ram1_qlchat_report"
40 TURBO_windo 0
50 TURBO_objdat 64
60 TURBO_buffersz 8
70 TURBO_list 0
80 TURBO_model ">"
```

Copy the compiled job to `ql/qlchat_exe` and `shared/qlchat_exe` using a QL file transfer that preserves the executable header. An ordinary Windows copy between folders works once the file has the Q-emuLator header. [Turbo compiler](https://www.sinclairql.net/djw/turbo/index.html)

## Mailbox format

Each request has a 15-digit ID. A `QLCHAT2` request contains four LF-terminated lines with the version, operation, chat ID or `-`, and argument. The QL closes `qcreq<ID>` before creating the empty `qcrdy<ID>` marker. The bridge claims the marker as `qcwork<ID>`.

The bridge publishes ASCII reply files as `qcpart<ID><sequence>`, starting at sequence 1. Each appears after its temporary file is closed and renamed. A `DATA` frame contains incremental display lines. An empty `DATA` frame keeps the client waiting during a long reply. A terminal frame contains its status, chat ID or `-`, a prompt for recall or an empty line, and any remaining display lines. An empty `qcstop<ID>` asks the bridge to cancel that request. The QL removes frames after reading them, and the bridge removes processed request files and markers. The bridge also accepts the original `QLCHAT1` requests and answers those via `qcres<ID>`.

The `search` operation sends a question to the selected model with web search. The `sources` operation takes a page number and returns a `SOURCES` frame whose body begins with the current page and total pages, followed by labeled citations. The `source` operation takes a citation number from the active chat. Windows opens the stored HTTP or HTTPS address using the default browser.

The `files` operation returns a `FILES` picker page in the same format. The `attach` operation selects an entry from the most recent page and returns `ATTACHED` with its filename in the recall field. `detach` clears the attachment. `open-with-file` adds the current filename, or a blank line, before the normal `OPEN` frame body.

A successful ordinary reply with a validated `ql-memory` listing returns `BASIC-PROPOSAL`. The client requests a load preview and waits for confirmation. Before sending the load command, it saves a backup and uses `basic-check-backup` to check it against the chat's working listing. `basic-verify` records the verified read-back for the next edit.

The client allows up to 95 seconds between frames. Closing either side mid-request can leave mailbox files behind. Claimed requests are never resubmitted automatically. Stop both programs before removing leftover mailbox files.

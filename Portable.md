# QL Chat for Windows

The source code and project documentation are on [GitHub at HCumper/QL-Chat](https://github.com/HCumper/QL-Chat).

You need the .NET 8 Runtime (x64), an installed copy of QPC II or Q-emuLator, and an API key from an OpenAI organization with credits. If your ChatGPT plan includes an API credit grant, activate it for your API organization first.

- .NET 8 Runtime: https://dotnet.microsoft.com/download/dotnet/8.0
- OpenAI API credit setup: https://developers.openai.com/api/docs/guides/chatgpt-api-credits
- OpenAI API keys: https://platform.openai.com/api-keys

1. Extract the entire ZIP to a folder of your choice.
2. Double-click **Start QL Chat.cmd**. On the first launch, select `QPC2.exe` or `QemuLator.exe` from your existing installation. Keep QPC's `smsqe.bin` beside `QPC2.exe`, or Q-emuLator's `QL ROMs` folder beside `QemuLator.exe`.
3. Paste your API key and select **Save and start**. If you need a key, use the link in the setup window, create a key named `QL Chat`, and copy it when it is displayed. If QPC shows its configuration dialog, select **OK** to start.

The launcher mounts the shared folder, starts the compiled QL Chat job, and stops the bridge when you close the emulator. The emulator choice, encrypted key, saved chats and attachments are kept under `%LOCALAPPDATA%\QLChat`.

To switch emulators, start the launcher with `-Setup` from Command Prompt. Use `-ReplaceKey` to enter a new API key.

```bat
"Start QL Chat.cmd" -Setup
```

Add `-Demo` to try QL Chat offline. At the QL prompt, `/help` lists the available commands. Press **Ctrl+C** in the emulator to switch between QL Chat and SuperBASIC, or **F4** to repaint QL Chat.

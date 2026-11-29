# ChatGPT Usage Widget

A small always-on-top Windows widget with a compact popover that supports dark and light appearances. It shows Codex's 5-hour and weekly limits with green remaining-usage bars on gray tracks, reset countdowns on hover, and the connected ChatGPT account email.

## Pilot sign-in

1. The pilot ZIP includes the Windows x64 Codex CLI 0.152.1 package. Extract the entire ZIP and keep the `codex-cli` folder beside `ChatGPT Usage Widget.exe`; the widget uses this copy automatically. No separate Codex CLI or Node.js installation is required for the widget, and the bundle does not add a global `codex` command to PATH.
2. Launch `ChatGPT Usage Widget.exe`, open the floating launcher, and choose **Sign in**.
3. The widget opens OpenAI sign-in in Chrome. The page may say **continue to Codex**, because the widget delegates login to the bundled Codex CLI. Choose your ChatGPT account and approve only if you want to connect. The Codex app-server handles the local callback; the widget does not request the hosted success-page handoff to ChatGPT.exe.
4. The account row shows the ChatGPT plan and masks the account email by default. Click the eye button to reveal it; the email is hidden again when you change accounts or reopen the app. This is an on-screen privacy control only—the account email still identifies the connected account internally. Use **Sign out** in that row to disconnect.

Drag the **Usage source** header or the floating ChatGPT icon to move the widget. Click the floating icon to open or close the panel. Click the **⋯** button before the gear to choose **Dark** or **Light** appearance; the check mark shows the active choice, and the preference is saved between launches (Dark by default). The menu no longer has a taskbar option. Click the **gear** to open ChatGPT **Settings → Usage** in your default browser. Click **×**, then choose **Close panel** to hide the panel while keeping the launcher available, or **Exit program** to quit the widget.

The widget starts the bundled Codex CLI's local app-server (or a normally installed CLI when running a development build without the bundle). It uses a separate profile under `%LOCALAPPDATA%\ChatGPTUsageWidget\CodexHome` and configures the Codex CLI to use its keyring credential store. It does not read browser cookies, ask for passwords, or copy tokens from the regular Codex profile. Signing out clears the widget's cached usage snapshot.

The 5-hour and weekly readings refresh on demand with **↻** and automatically every five minutes. The last successful snapshot is stored locally at `%LOCALAPPDATA%\ChatGPTUsageWidget\usage-cache.json`, scoped to the signed-in email.

## Build and tests

Requires the .NET 10 SDK to build. The distributed pilot ZIP includes the Windows x64 Codex CLI package; development builds without that adjacent package need Codex CLI installed or available on PATH. Restore NuGet dependencies if needed, then build or publish:

```powershell
dotnet build "ChatGPT Usage Widget.csproj" -c Release
dotnet publish "ChatGPT Usage Widget.csproj" -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true
dotnet run --no-restore --project "tests/UsageWidget.Tests/UsageWidget.Tests.csproj"
```

The optional `--codex-smoke` test starts the local app-server with a temporary signed-out profile and does not open a browser or sign in:

```powershell
dotnet run --no-restore --project "tests/UsageWidget.Tests/UsageWidget.Tests.csproj" -- --codex-smoke
```

## Limitations and privacy

- This pilot tracks Codex rate-limit windows, not every ChatGPT feature or model's usage.
- The Codex app-server login protocol is experimental and may change with Codex CLI updates.
- Sign-in and usage requests go to OpenAI through the bundled Codex CLI. The widget does not send usage data to a separate analytics service.
- The all-in-one Windows x64 ZIP is large because it contains the complete Codex CLI runtime and helper files. Keep the `codex-cli` folder beside the widget executable.

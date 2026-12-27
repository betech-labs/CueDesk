# CueDesk

**Keep a window in sight while you work. See where each AI step came from before it runs.**

CueDesk is an MIT-licensed Windows app. Pin a read-only preview of a build or a dashboard above your editor, arrange two windows, or prepare a post and first reply. The desktop tools work offline without an account or API key.

[Windows builds](https://github.com/betech-labs/CueDesk/releases) · [中文上手](README.zh-CN.md) · [Try a plan](examples/launch.json) · [Campaign guide · 中文](docs/publishing.md) · [MIT](LICENSE)

![CueDesk showing where an imported plan came from, three review steps and an editable post and reply](docs/preview.png)

### A 30-second demo

Open an app you have permission to preview. In CueDesk, choose **Preview**, select the window and click **Start preview**. Resize the preview or select **Keep on top**. Press **Esc** in the preview to disconnect. Turning off **Desktop** or choosing **Pause all** closes the preview. Starting again takes a new selection.

To try the checklist in the screenshot, choose **Import JSON** and open [examples/preview.json](examples/preview.json). It adds instructions to your scratchpad one step at a time. You control the live preview separately.

Windows draws the preview locally. CueDesk does not record frames, forward clicks or send window titles to a model. Only eligible main windows are listed. Protected, minimized, hidden or unverifiable sources are excluded. If a source becomes unavailable, the preview stops. A plan cannot request a preview.

**Optional tools for a launch** · [Deploy your product with Fugue](https://fugue.pro/) · [Compare models on BestAPI](https://bestapi.fugue.pro/models) · [Measure a campaign with Yesir](https://yesir.fugue.pro/components/leads)

### Quick start

1. On Windows x64, install the [Microsoft .NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if needed. Keep all extracted files together and launch **CueDesk.exe**. Preview builds are unsigned. You can also build from source.
2. Choose **X draft**, then **Add to draft** twice. Replace the placeholder with your link, edit both sections and export Markdown. **Open X** opens the home page in your browser. You decide what to publish. The review queue and session history label each plan as **Offline example**, **Imported JSON** or **AI plan**.
3. Try **Split view**. Select two different windows in restored mode, then run the step. **Undo layout** restores the last pair. Only the main window of each process is listed. Some apps impose minimum sizes.
4. For AI plans, open **API settings**. Enter your own key, select **Load models** and pick a chat model, or type its ID. Click **Save**. Enter a task and choose **Plan with AI**. Check the provider and expected cost before confirming.

### Windows packages

| ZIP | Intended use |
| --- | --- |
| `CueDesk-win-x64.zip` | Default. Requires the .NET 10 Desktop Runtime x64. |
| `CueDesk-portable-win-x64.zip` | Optional. Includes the runtime. Download a rebuilt ZIP to update it. |
| `CueDesk-compat-net9-win-x64.zip` | Local development only. SDK 9 is out of support. |

The Windows workflow uses .NET 10. Select **Run workflow → portable** to build the larger portable ZIP instead. Each package is accompanied by a SHA-256 checksum. There is no separate window picker installation.

### Prepare a draft without opening the workspace

A Windows job can run `CueDesk.exe --prepare examples\draft.json draft-ready.json` and wait for the process to exit. Use a new output path for each revision. The [input example](examples/draft.json) includes a sample URL. Replace it with your own before distribution. The offline check accepts a single post, an optional first reply and notes. It rejects desktop commands and checks link placement. It never opens a URL, signs in or publishes. Exit codes are `0` for ready, `2` for usage, `3` for invalid content, `4` for an existing destination and `5` for storage errors. See the [integration guide](docs/publishing.md) for a PowerShell example.

### Windows controls

The notification area icon shows a full, half or empty circle for two, one or zero enabled controls. Double-click it to show CueDesk. Right-click for the same AI and Desktop switches, Pause all, Self-test and Exit. Switches apply to this session.

Turning AI off cancels planning and disables the model list. Desktop controls built-in launches, tiling and layout restore. Pausing both blocks queued steps while keeping the draft editable. Enable all never replays a step. **Esc** discards pending steps. **Self-test** checks local parsing, Windows key protection with dummy data and the built-in app paths without calling a provider. **History** opens the same diagnostics panel. The panel keeps up to 3,000 local events with timestamps, severity, multi-selection, copy, export and clear. Disable **Auto-scroll** to read earlier events. The test button logs only its own clicks.

### Featured services · promotion

- [BestAPI](https://bestapi.fugue.pro/) is the default model endpoint at `https://bestapi.fugue.pro/v1`. Its team highlights low pricing, a focus on privacy and technical measures to reduce quality degradation associated with relying on one account. These are provider claims. Check [current prices](https://bestapi.fugue.pro/models) and your data requirements. You can choose a different HTTPS provider supporting Chat Completions.
- [Yesir](https://yesir.fugue.pro/) helps plan acquisition campaigns and measure conversions. Use a separate link for each channel. A link records clicks. Signups, activations and purchases require additional event data from your product.
- [Fugue](https://fugue.pro/) hosts apps and web services. Use it to deploy the product you are sharing.

These links are optional. They open only when selected. CueDesk never appends ads to user content.

### Data and permissions

- Offline examples and JSON import need no API key. Plan actions are limited to Calculator, Notepad, Documents, Pictures, tiling two chosen windows and adding local text. There is no shell, remote listener, automatic posting or general-purpose input control.
- A model request sends the selected model ID, planning instructions and your brief to the chosen provider with your key. Model listing sends a separate authenticated GET. Changing the URL clears the key. Runtime redirects are disabled. Review the hostname before entering a key. No paid model is preselected.
- API keys are session-only unless you enable Windows user-bound protection (DPAPI). Endpoint and model preferences live in `%LOCALAPPDATA%\CueDesk\provider.json`. Remove the saved key by clearing the field and saving. Other processes running as you may still access your data.
- Interactive drafts and history stay in memory until export or copy. The `--prepare` command writes a plain JSON file to your chosen destination. Check clipboard synchronization before copying private content. No desktop screenshots or window titles go to the model. Stop cancels pending steps and requests. It cannot retract data already sent or charges already incurred.
- Treat imported plans as untrusted. Import only JSON arrays of 1–8 known actions. Plain text for `note`, `post` and `reply` is limited to 5,000 characters each. Review the plan and any external links. Keep secrets out of prompts.

### Build and verify

Use PowerShell on Windows with .NET 10 SDK. No third-party runtime libraries are required.

```powershell
dotnet run --project Checks -c Release
dotnet run --project Checks -c Release -- --check-compositor  # optional on an interactive Windows desktop
dotnet run --project CueDesk -c Release
./package.ps1
./package.ps1 -Offline        # local package source only
./package.ps1 -SelfContained  # optional, may fetch Microsoft runtime packs
```

Tests exercise the WPF views off-screen, the queue, Windows key protection and a fake HTTP provider. They do not call paid services, publish posts or move your windows. CI builds a framework-dependent x64 ZIP. See [provider settings](examples/provider.json) for a reference. It is not a task file.

The optional compositor check uses disposable windows owned by the test, including a second process and a fixture that turns on Windows capture protection. It tests that protected windows are refused. Run it in an interactive desktop session.

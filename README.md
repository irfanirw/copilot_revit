# RevAI & RevCopilot — AI-Powered Revit 2025 Automation Platform

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Revit 2025](https://img.shields.io/badge/Revit-2025-blue)](https://www.autodesk.com/products/revit/)
[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-purple)](https://dotnet.microsoft.com/)

AI plugins for **Autodesk Revit 2025** that bring AI-powered code generation directly into the Revit environment. Automate BIM tasks using natural language — all without leaving Revit.

> **Looking for RevCode (the C# code editor)?** It now lives in its own repository: **[irfanirw/RevCode](https://github.com/irfanirw/RevCode)**.

---

## ✨ Features

### RevAI — AI Assistant

- **Natural language to code** — describe what you want in plain English and let AI generate the Revit API code
- **Multiple AI providers** — supports GitHub Copilot (M365 SSO), OpenAI ChatGPT, Anthropic Claude, and Ollama (local/offline)
- **Auto-execution** — generated code runs immediately inside Revit
- **Auto-error recovery** — if code fails, RevAI asks the AI to fix it automatically
- **Conversation context** — follow-up prompts understand previous messages
- **Rich chat UI** — styled message bubbles, code blocks, bold text, and copy support

### Shared

- The plugins live under one **"Code & Automations"** ribbon tab (shared with RevCode, if installed)
- Runtime C# compilation via **Roslyn** (Microsoft.CodeAnalysis)
- Thread-safe execution through Revit's `ExternalEvent` mechanism
- Pin-to-top windows for multitasking
- No admin privileges required for installation

---

## 📐 Architecture

```
Tab: "Code & Automations"
└── Panel: "AI Assistant"
    └── Button: "RevAI"   → Chat Window
```

**Execution pipeline:**

```
User Input (chat message)
    ↓
Code String (AI-generated)
    ↓
ExternalEvent → marshals to Revit main thread
    ↓
CodeCompiler.CompileAndExecute()
    ├─ Wraps code with default usings (Autodesk.Revit.DB, System.Linq, …)
    ├─ Compiles to IL via Roslyn
    └─ Invokes GeneratedCommand.Execute(UIApplication)
    ↓
Result String → displayed in Chat
```

---

## 🗂️ Project Structure

```
copilot_revit/
├── RevAI.sln                      # Visual Studio solution (RevAI, RevCopilot)
├── Install-RevAI.ps1              # No-admin installer / uninstaller
├── Install-RevCopilot.ps1         # RevCopilot installer / uninstaller
├── Install-RevAI-Remote.ps1       # Remote installer for RevAI
├── Install-RevCopilot-Remote.ps1  # Remote installer for RevCopilot
├── Install-All-Remote.ps1         # Unified remote install / uninstall flow
├── Uninstall-All-Remote.ps1       # One-liner remote uninstaller (all plugins)
├── LICENSE                        # MIT License
│
└── src/
    ├── RevAI/                     # AI assistant plugin
    │   ├── App.cs                 # Revit IExternalApplication entry point
    │   ├── RevAI.csproj           # .NET 8.0, Roslyn, Azure.Identity
    │   ├── RevAI.addin            # Revit add-in manifest
    │   ├── Commands/              # ShowChatCommand
    │   ├── Core/                  # RevitCodeExecutionHandler
    │   ├── Models/                # ChatMessage, AppConfig
    │   ├── Services/              # AiService (multi-provider), CodeCompiler
    │   ├── UI/                    # ChatWindow (WPF), Converters
    │   └── Resources/             # Icons
    │
    └── RevCopilot/                # Microsoft 365 Copilot plugin
```

---

## 🚀 Getting Started

### ⚡ Quick Install (Remote — no download needed)

Install directly from a **Command Prompt** or **PowerShell** terminal — no manual file download required. No admin privileges needed.

#### Install all plugins (recommended)

**CMD:**
```cmd
powershell -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Install-All-Remote.ps1').Content))"
```
**PowerShell:**
```powershell
& ([scriptblock]::Create((irm 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Install-All-Remote.ps1').Content))
```

> A menu will prompt you to choose: **RevAI**, **RevCopilot**, or **Both**. RevCode is installed from [its own repository](https://github.com/irfanirw/RevCode).

---

#### Install individual plugins

| Plugin | CMD one-liner |
|---|---|
| **RevAI** | `powershell -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Install-RevAI-Remote.ps1').Content))"` |
| **RevCopilot** | `powershell -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Install-RevCopilot-Remote.ps1').Content))"` |

> Each script downloads the package from GitHub, runs the installer, and cleans up automatically.

#### Uninstall (one-liner)

Remove **RevAI** and **RevCopilot** in one step from **Command Prompt**. Nothing besides the script itself is downloaded, and no admin privileges are needed:

```cmd
powershell -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Uninstall-All-Remote.ps1').Content))"
```

To remove only one plugin, add `-Plugin RevAI` or `-Plugin RevCopilot` after the closing `)` of `Create(...)`:

```cmd
powershell -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/irfanirw/copilot_revit/main/Uninstall-All-Remote.ps1').Content)) -Plugin RevAI"
```

> Revit can stay open: new Revit windows stop loading the plugins immediately, and files still in use are deleted the next time you sign in to Windows. Your RevAI settings in `%APPDATA%\RevAI` are kept; delete that folder to remove them too.

#### Installing while Revit is open

You don't need to close Revit to install or update. The installer stages the new version in the background:

- Revit windows that are already open keep the version they loaded.
- Any Revit window you open after the install finishes loads the new version.
- Older versions are deleted automatically once no Revit session is using them (on the next install or update).

---

### Prerequisites (for building from source)

| Requirement | Version |
|---|---|
| [Autodesk Revit](https://www.autodesk.com/products/revit/) | 2025 |
| [.NET SDK](https://dotnet.microsoft.com/download) | 8.0+ |
| [Visual Studio](https://visualstudio.microsoft.com/) (optional) | 2022 17.0+ |

### Build

```bash
dotnet build RevAI.sln -c Release
```

### Install (local)

Run the included PowerShell installer (no admin privileges needed):

```powershell
powershell -ExecutionPolicy Bypass -File Install-RevAI.ps1
powershell -ExecutionPolicy Bypass -File Install-RevCopilot.ps1
```

Each installer copies the built DLLs into a new versioned folder and points the `.addin` manifest at it:

```
%APPDATA%\Autodesk\Revit\Addins\2025\RevAI.addin                       ← manifest
%APPDATA%\Autodesk\Revit\Addins\2025\RevAI\v<version>_<yyyyMMdd-HHmmss>\ ← plugin files
```

Because every install gets its own folder, the installer never has to overwrite DLLs that an open Revit session has locked. Revit can stay open; new Revit windows pick up the new version.

### Uninstall (local)

For the no-download one-liner, see [Uninstall (one-liner)](#uninstall-one-liner). From a local checkout:

```powershell
powershell -ExecutionPolicy Bypass -File Install-RevAI.ps1 -Uninstall
powershell -ExecutionPolicy Bypass -File Install-RevCopilot.ps1 -Uninstall
```

If Revit is open, the manifest is removed straight away (new Revit windows won't load the plugin) and any files still in use are deleted the next time you sign in to Windows.

---

## ⚙️ AI Provider Configuration

After launching Revit and opening the **RevAI** chat window, click the **Settings** gear to configure your preferred AI provider:

| Provider | Auth Method | Notes |
|---|---|---|
| **GitHub Copilot** | M365 SSO (browser sign-in) | Requires an active Copilot subscription |
| **OpenAI ChatGPT** | API key | Uses the OpenAI chat completions API |
| **Anthropic Claude** | API key | Uses the Anthropic messages API |
| **Ollama** | None (local) | Runs entirely offline via a local Ollama server |

Settings are stored per-user at `%APPDATA%\RevAI\settings.json`.

---

## 🎹 Keyboard Shortcuts

| Shortcut | Context | Action |
|---|---|---|
| **Enter** | RevAI chat | Send message |
| **Shift + Enter** | RevAI chat | New line |
| **Ctrl + C / V / A** | RevAI chat | Copy / Paste / Select All |

---

## 🛠️ Troubleshooting

- **`CS0246`/`CS0518` errors mentioning `System` types (e.g. `Predefined type 'System.Object' is not defined`)**
  This happens when the Roslyn compiler can't resolve core .NET runtime assemblies at runtime. `CodeCompiler` falls back to referencing `System.Private.CoreLib.dll` and related assemblies from the current runtime directory when `TRUSTED_PLATFORM_ASSEMBLIES` is unavailable. Rebuild and reinstall the plugin if you see this error on an older build.

---

## 🤝 Contributing

Contributions are welcome! Feel free to open issues or submit pull requests.

1. Fork the repository
2. Create a feature branch (`git checkout -b feature/my-feature`)
3. Commit your changes (`git commit -m "Add my feature"`)
4. Push to the branch (`git push origin feature/my-feature`)
5. Open a Pull Request

---

## 📄 License

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for details.

---

## 👤 Author

**Irfan Irwanuddin**

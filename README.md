<div align="center">

# HTML2EXE Studio

**Turn any HTML file — or full web project — into a native, standalone Windows `.exe` executable.**  
100% client-side. Zero servers. Zero uploads. Powered by embedded **Microsoft WebView2**.

![Platform](https://img.shields.io/badge/Platform-Windows%207%20%7C%208%20%7C%2010%20%7C%2011-2F2521?style=for-the-badge)
![Runtime](https://img.shields.io/badge/Engine-WebView2%20Native-FF6B4A?style=for-the-badge)
![Privacy](https://img.shields.io/badge/Processing-100%25%20Client--Side-7DD956?style=for-the-badge&labelColor=2F2521)
![License](https://img.shields.io/badge/License-MIT-FFD166?style=for-the-badge&labelColor=2F2521)

<br>

<img src="assets/screenshots/hero-desktop.png" alt="HTML2EXE Studio — Hero & Interactive 3D Preview" width="100%">

</div>

---

## Why HTML2EXE Studio?

Most browser-based HTML-to-EXE wrappers simply spawn a separate Edge/Chrome `--app` process. That leaves you with two frustrating compromises: a **generic browser icon** in the Windows taskbar and title bar, and an **intrusive white browser bar** stealing vertical space from your app.

**HTML2EXE Studio solves both natively inside a single self-contained `.html` converter:**

- **Real custom icon everywhere** — Your icon (`.png`, `.jpg`, `.webp`, `.svg`, or `.ico`) is automatically converted into a crisp multi-resolution Windows `.ico` (`16`, `32`, `48`, `256 px`), patched directly into the PE32 `.rsrc` section, and bound via a unique `AppUserModelID` + Win32 `LoadImageW(32512)` so it shows up identically in **File Explorer**, the **Windows Taskbar**, **Alt+Tab**, and the **top-left corner of the window**.
- **True frameless edge-to-edge window** — Native WinForms + WebView2 hosting with `WM_NCCALCSIZE` gives your HTML **100% of the window area** with Windows 11 rounded corners, native drop shadow, edge resizing, drag-to-move (`data-h2e-drag`), `F11` fullscreen, and subtle hover-only controls in the top-right corner.
- **Tinted native title bar mode** — Prefer standard OS window chrome? Switch to *Tinted Bar* to tint the Windows 11 title bar to match your app's background color via DWM (`DWMWA_CAPTION_COLOR`) with your custom icon top-left.
- **100% offline & private** — Both the binary PE32 resource patcher and the compiled Windows launcher stub are embedded right inside `index.html`. Your source files never leave your computer.

---

## Screenshots

### Full Studio Workbench (Desktop)
<img src="assets/screenshots/studio-desktop.png" alt="HTML2EXE Studio — Full Workbench" width="100%">

### Responsive Layout (Mobile)
<div align="center">
  <img src="assets/screenshots/mobile.png" alt="HTML2EXE Studio — Mobile View" width="360">
</div>

---

## Key Features

| Feature | Details |
| :--- | :--- |
| **Flexible Input** | Drag-and-drop a single `.html` file, multiple assets (CSS, JS, images, audio, fonts, WASM), an entire folder, or paste HTML directly. Includes an interactive demo app. |
| **Smart Inspection** | Auto-detects `<title>` and body background color, flags missing local dependencies, and provides a live sandboxed preview before building. |
| **PE32 Icon & Metadata Patcher** | Pure JavaScript `.rsrc` rebuilder in the browser — embeds multi-size `RT_ICON` / `RT_GROUP_ICON`, updates `VS_VERSION_INFO` (Version, Company, Description, Copyright), relocates `.reloc`, and recomputes the PE32 `CheckSum`. |
| **Native WebView2 Hosting** | Compressed Microsoft WebView2 assemblies are embedded inside the stub and loaded in-memory via `AssemblyResolve`, with zero side-by-side DLL clutter next to your generated `.exe`. |
| **Embedded Loopback HTTP Server** | Serves bundled files over `http://127.0.0.1:<port>/` via `TcpListener` (no admin rights or URL ACLs required), enabling ES modules, `fetch()`, WebAssembly, WebGL, Audio, and secure-context APIs. |
| **GZip Payload Compression** | Uses browser `CompressionStream('gzip')` (with automatic fallback) and .NET `GZipStream` decompression to shrink HTML/CSS/JS/WASM payloads by 50–80%. |
| **Integrity Verification** | Every generated `.exe` appends a CRC32-verified manifest trailer (`H2EXE100`) and supports headless self-checks via `app.exe --h2e-verify=report.txt`. |
| **Graceful Fallback** | Automatically falls back to Edge/Chrome `--app=` or the default system browser if WebView2 Runtime isn't installed on older systems. |

---

## Quick Start

1. Download or clone this repository.
2. Open **`index.html`** directly in any modern browser (Chrome, Edge, Firefox, Brave) — no build step or server required.
3. Drop your `.html` file (or project folder), or click **Charger une démo**.
4. Optionally upload a custom app icon and pick **Sans bordure** (frameless) or **Barre teintée** (tinted native title bar).
5. Click **Transformer en .EXE Windows** to generate and download your executable instantly.

> **Note:** The converter UI is currently written in French. The generated `.exe` launchers run any HTML/CSS/JS app in any language with full UTF-8 / emoji support.

---

## Window Dragging & JavaScript API (Frameless Mode)

When targeting *Frameless* mode, your HTML page can control the native Windows window directly:

- Add `data-h2e-drag` (or CSS `-webkit-app-region: drag`) to any header element to make it draggable.
- Double-click a draggable region to toggle maximize/restore.
- Press `F11` to toggle fullscreen, or `Alt+F4` to close.
- Call the injected bridge API from JavaScript:

```js
window.h2eWindow.minimize();
window.h2eWindow.maximize();
window.h2eWindow.fullscreen();
window.h2eWindow.close();
window.h2eWindow.startDrag();
```

---

## Architecture & Project Structure

```text
html2exe-studio/
├── index.html                  # Self-contained ready-to-use converter site (UI + PE patcher + embedded stub)
├── site_template.html          # Source template for the converter web UI
├── pe-builder.js               # Pure JS PE32 .rsrc / icon / VS_VERSION_INFO patcher & payload packager
├── build_site.js               # Node.js bundler assembling index.html
├── assets/
│   └── screenshots/            # Real browser screenshots used in this README
└── stub/
    ├── Html2ExeStub.cs         # C# (.NET Framework 4.x) native WebView2 WinForms launcher & loopback server
    ├── app.manifest            # Windows 7–11 compatibility & PerMonitorV2 DPI awareness manifest
    ├── build_stub.ps1          # PowerShell build script using csc.exe
    ├── default.ico             # Default multi-resolution application icon
    ├── stub.exe                # Pre-compiled launcher stub embedded in index.html
    └── libs/                   # WebView2 SDK assemblies (.NET 4.x) and gzip-compressed payloads
```

### Binary Payload Format

```text
[ Patched PE32 Stub (stub.exe with custom .rsrc icon + VS_VERSION_INFO) ]
[ Raw / GZip-compressed embedded files ]
[ UTF-8 JSON manifest (title, appId, frame, mode, bgColor, file table) ]
[ manifestLength : uint32 LE ]
[ payloadLength  : uint32 LE ]
[ crc32          : uint32 LE ]   (over payload + manifest)
[ magic          : 8 bytes ASCII "H2EXE100" ]
```

---

## Rebuilding from Source

Requirements on Windows:
- **Node.js** (v18+)
- **.NET Framework 4.x `csc.exe`** (pre-installed on Windows)

```powershell
# 1. Rebuild the C# WebView2 launcher stub and default icon
powershell -ExecutionPolicy Bypass -File .\stub\build_stub.ps1

# 2. Assemble the self-contained index.html
node .\build_site.js
```

### Headless Verification

Generated executables include a built-in verification flag that validates payload integrity, CRC32 checksum, icon resource loading, WebView2 runtime availability, and the embedded HTTP server without opening a GUI window:

```powershell
.\my-app.exe --h2e-verify=report.txt
Get-Content .\report.txt
# Example: OK|title=My App|frame=frameless|mode=window|entry=index.html|files=1|port=51767|bytes=307|wv2=OK:159.0.4402.78|iconRes=True
```

---

## Notes & Disclaimers

- **Windows SmartScreen:** Locally generated `.exe` binaries are unsigned (no commercial EV Code Signing certificate). On first launch, Windows Defender SmartScreen may display *"Windows protected your PC"* → click **More info** → **Run anyway**.
- **Third-Party Binaries:** `stub/libs/` contains Microsoft Edge WebView2 SDK assemblies redistributed under the [Microsoft Edge WebView2 License Terms](https://www.nuget.org/packages/Microsoft.Web.WebView2/).
- **License:** Project source code is released under the [MIT License](LICENSE).

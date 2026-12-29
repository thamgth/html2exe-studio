using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("HTML2EXE Application")]
[assembly: AssemblyDescription("Application HTML autonome")]
[assembly: AssemblyProduct("HTML2EXE App")]
[assembly: AssemblyCompany("HTML2EXE Studio")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace Html2ExeLauncher
{
    internal static class NativeMethods
    {
        public const int IMAGE_ICON = 1;
        public const int WM_SETICON = 0x0080;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int WM_NCCALCSIZE = 0x0083;
        public const int ICON_SMALL = 0;
        public const int ICON_BIG = 1;
        public const int SM_CXICON = 11;
        public const int SM_CYICON = 12;
        public const int SM_CXSMICON = 49;
        public const int SM_CYSMICON = 50;
        public const int HTCAPTION = 2;

        public const int DWMWA_USE_IMMUTABLE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_CAPTION_COLOR = 35;
        public const int DWMWA_TEXT_COLOR = 36;
        public const int DWMWCP_ROUND = 2;

        [StructLayout(LayoutKind.Sequential)]
        public struct MARGINS
        {
            public int Left;
            public int Right;
            public int Top;
            public int Bottom;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SetCurrentProcessExplicitAppUserModelID(string AppID);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadImageW(IntPtr hInst, IntPtr lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        public static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        public static IntPtr MakeColorRef(Color c)
        {
            return (IntPtr)(c.R | (c.G << 8) | (c.B << 16));
        }

        public static void ApplyExeIcon(Form form, out IntPtr hSmall, out IntPtr hBig)
        {
            hSmall = IntPtr.Zero;
            hBig = IntPtr.Zero;
            try
            {
                IntPtr hInst = GetModuleHandleW(null);
                int cxSm = Math.Max(16, GetSystemMetrics(SM_CXSMICON));
                int cySm = Math.Max(16, GetSystemMetrics(SM_CYSMICON));
                int cxBig = Math.Max(32, GetSystemMetrics(SM_CXICON));
                int cyBig = Math.Max(32, GetSystemMetrics(SM_CYICON));

                // 32512 is the exact RT_GROUP_ICON ID written by csc.exe and pe-builder.js
                hSmall = LoadImageW(hInst, new IntPtr(32512), IMAGE_ICON, cxSm, cySm, 0);
                hBig = LoadImageW(hInst, new IntPtr(32512), IMAGE_ICON, cxBig, cyBig, 0);

                if (hBig != IntPtr.Zero)
                {
                    form.Icon = Icon.FromHandle(hBig);
                    SendMessage(form.Handle, WM_SETICON, new IntPtr(ICON_BIG), hBig);
                }
                if (hSmall != IntPtr.Zero)
                {
                    SendMessage(form.Handle, WM_SETICON, new IntPtr(ICON_SMALL), hSmall);
                }
                if (hBig == IntPtr.Zero && hSmall == IntPtr.Zero)
                {
                    string exePath = Process.GetCurrentProcess().MainModule.FileName;
                    Icon fallback = Icon.ExtractAssociatedIcon(exePath);
                    if (fallback != null) form.Icon = fallback;
                }
            }
            catch { }
        }

        public static void TryApplyRoundedCorners(IntPtr hwnd)
        {
            try
            {
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch { }
        }

        public static void TryApplyDropShadow(IntPtr hwnd)
        {
            try
            {
                MARGINS m = new MARGINS { Left = 0, Right = 0, Top = 1, Bottom = 0 };
                DwmExtendFrameIntoClientArea(hwnd, ref m);
            }
            catch { }
        }

        public static void TryApplyCaptionTheme(IntPtr hwnd, Color bgColor)
        {
            try
            {
                double lum = (0.299 * bgColor.R + 0.587 * bgColor.G + 0.114 * bgColor.B) / 255.0;
                int darkMode = lum < 0.5 ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMUTABLE_DARK_MODE, ref darkMode, sizeof(int));

                int capColor = bgColor.R | (bgColor.G << 8) | (bgColor.B << 16);
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref capColor, sizeof(int));

                Color textCol = lum < 0.5 ? Color.FromArgb(245, 245, 247) : Color.FromArgb(28, 25, 23);
                int txtColor = textCol.R | (textCol.G << 8) | (textCol.B << 16);
                DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref txtColor, sizeof(int));
            }
            catch { }
        }
    }

    internal static class EmbeddedLibs
    {
        private const string LoaderVersionFolder = "wv2_1.0.2365.46_x64";
        private static readonly object SyncLock = new object();
        private static bool _registered;

        public static void Register()
        {
            lock (SyncLock)
            {
                if (_registered) return;
                _registered = true;
                AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
            }
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            try
            {
                AssemblyName req = new AssemblyName(args.Name);
                string resName = null;
                if (string.Equals(req.Name, "Microsoft.Web.WebView2.Core", StringComparison.OrdinalIgnoreCase))
                    resName = "Microsoft.Web.WebView2.Core.dll.gz";
                else if (string.Equals(req.Name, "Microsoft.Web.WebView2.WinForms", StringComparison.OrdinalIgnoreCase))
                    resName = "Microsoft.Web.WebView2.WinForms.dll.gz";

                if (resName == null) return null;

                byte[] dllBytes = LoadDecompressedResource(resName);
                if (dllBytes == null) return null;
                return Assembly.Load(dllBytes);
            }
            catch
            {
                return null;
            }
        }

        public static string EnsureNativeLoaderFolder()
        {
            if (IntPtr.Size != 8) return null; // Bundled loader is x64
            string[] roots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.GetTempPath()
            };

            byte[] cachedBytes = null;
            for (int i = 0; i < roots.Length; i++)
            {
                try
                {
                    if (string.IsNullOrEmpty(roots[i])) continue;
                    string baseDir = Path.Combine(roots[i], "Html2Exe", "_runtime", LoaderVersionFolder);
                    string loaderPath = Path.Combine(baseDir, "WebView2Loader.dll");
                    if (File.Exists(loaderPath) && new FileInfo(loaderPath).Length > 100000)
                    {
                        return baseDir;
                    }

                    Directory.CreateDirectory(baseDir);
                    if (cachedBytes == null)
                    {
                        cachedBytes = LoadDecompressedResource("WebView2Loader.dll.gz");
                        if (cachedBytes == null) return null;
                    }

                    string tempPath = loaderPath + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp";
                    File.WriteAllBytes(tempPath, cachedBytes);
                    try
                    {
                        if (File.Exists(loaderPath)) File.Delete(loaderPath);
                        File.Move(tempPath, loaderPath);
                    }
                    catch
                    {
                        try { File.Delete(tempPath); } catch { }
                    }
                    if (File.Exists(loaderPath)) return baseDir;
                }
                catch
                {
                    // Try next writable location
                }
            }
            return null;
        }

        private static byte[] LoadDecompressedResource(string name)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream raw = asm.GetManifestResourceStream(name))
            {
                if (raw == null) return null;
                using (GZipStream gz = new GZipStream(raw, CompressionMode.Decompress))
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[16384];
                    int read;
                    while ((read = gz.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, read);
                    }
                    return ms.ToArray();
                }
            }
        }
    }

    internal class EmbeddedFile
    {
        public string Path;
        public string Mime;
        public byte[] Data;
        public bool Gzip;
    }

    internal class AppConfig
    {
        public string Title = "Application HTML";
        public string AppId = "html2exe-app";
        public string Entry = "index.html";
        public int Width = 1200;
        public int Height = 800;
        public string Mode = "window";
        public string Frame = "frameless"; // "frameless" | "native"
        public string Engine = "auto";     // "auto" | "webview2" | "edge" | "chrome" | "default"
        public string BgColor = "#121216";
        public bool HoverControls = true;
        public bool PersistData = false;
        public bool AllowDevTools = true;
        public bool AllowResize = true;
        public bool SingleInstance = false;
        public bool InjectFavicon = true;
        public string IconFile = "";
        public Dictionary<string, EmbeddedFile> Files = new Dictionary<string, EmbeddedFile>(StringComparer.OrdinalIgnoreCase);
        public string EntryKey = "index.html";
    }

    internal static class WebView2Host
    {
        private const string ChromeBridgeScript = @"
(function() {
  if (window.__h2eBridgeInstalled) return;
  window.__h2eBridgeInstalled = true;
  const post = (msg) => {
    try { window.chrome.webview.postMessage(JSON.stringify(msg)); } catch(e) {}
  };

  window.h2eWindow = {
    minimize: () => post({ cmd: 'min' }),
    maximize: () => post({ cmd: 'max' }),
    close: () => post({ cmd: 'close' }),
    fullscreen: () => post({ cmd: 'fullscreen' }),
    startDrag: () => post({ cmd: 'drag' })
  };

  const CFG = window.__H2E_CFG__ || {};
  if (!CFG.frameless) return;

  // Enable drag on [data-h2e-drag] or -webkit-app-region: drag elements
  document.addEventListener('mousedown', (e) => {
    if (e.button !== 0) return;
    const target = e.target;
    if (!target || !target.closest) return;
    if (target.closest('button, a, input, select, textarea, label, [data-h2e-no-drag]')) return;

    const dragEl = target.closest('[data-h2e-drag]');
    let isAppRegion = false;
    if (!dragEl) {
      let cur = target;
      while (cur && cur.nodeType === 1) {
        const st = getComputedStyle(cur);
        if (st.webkitAppRegion === 'no-drag' || st.appRegion === 'no-drag') { isAppRegion = false; break; }
        if (st.webkitAppRegion === 'drag' || st.appRegion === 'drag') { isAppRegion = true; break; }
        cur = cur.parentElement;
      }
    }
    if (dragEl || isAppRegion || (e.shiftKey && e.altKey)) {
      e.preventDefault();
      post({ cmd: 'drag' });
    }
  }, true);

  document.addEventListener('dblclick', (e) => {
    if (e.target && e.target.closest && e.target.closest('[data-h2e-drag]')) {
      if (!e.target.closest('button, a, input, select, textarea')) {
        post({ cmd: 'max' });
      }
    }
  }, true);

  // Edge/corner resize handles for frameless window
  if (CFG.allowResize) {
    const EDGE = 6;
    function getEdge(e) {
      const w = window.innerWidth, h = window.innerHeight;
      const x = e.clientX, y = e.clientY;
      const l = x <= EDGE, r = x >= w - EDGE, t = y <= EDGE, b = y >= h - EDGE;
      if (t && l) return 13; // HTTOPLEFT
      if (t && r) return 14; // HTTOPRIGHT
      if (b && l) return 16; // HTBOTTOMLEFT
      if (b && r) return 17; // HTBOTTOMRIGHT
      if (l) return 10;      // HTLEFT
      if (r) return 11;      // HTRIGHT
      if (t) return 12;      // HTTOP
      if (b) return 15;      // HTBOTTOM
      return 0;
    }
    const cursors = { 10:'ew-resize', 11:'ew-resize', 12:'ns-resize', 15:'ns-resize', 13:'nwse-resize', 17:'nwse-resize', 14:'nesw-resize', 16:'nesw-resize' };
    document.addEventListener('mousemove', (e) => {
      const ht = getEdge(e);
      document.documentElement.style.cursor = ht ? cursors[ht] : '';
    }, true);
    document.addEventListener('mousedown', (e) => {
      if (e.button !== 0) return;
      const ht = getEdge(e);
      if (ht) {
        e.preventDefault();
        e.stopPropagation();
        post({ cmd: 'resize', ht: ht });
      }
    }, true);
  }

  // F11 toggles fullscreen cleanly
  document.addEventListener('keydown', (e) => {
    if (e.key === 'F11') {
      e.preventDefault();
      post({ cmd: 'fullscreen' });
    }
  }, true);

  // Featherweight top-right hover window controls (invisible until hovered!)
  if (CFG.hoverControls) {
    function mountControls() {
      if (document.getElementById('__h2e_win_controls')) return;
      const host = document.createElement('div');
      host.id = '__h2e_win_controls';
      host.setAttribute('data-h2e-no-drag', '1');
      const shadow = host.attachShadow({ mode: 'closed' });
      const style = document.createElement('style');
      style.textContent = `
        :host {
          position: fixed;
          top: 0;
          right: 0;
          z-index: 2147483647;
          width: 170px;
          height: 48px;
          display: flex;
          align-items: flex-start;
          justify-content: flex-end;
          padding: 9px 10px 0 0;
          box-sizing: border-box;
          pointer-events: none;
        }
        .zone {
          pointer-events: auto;
          display: flex;
          align-items: center;
          gap: 5px;
          padding: 4px;
          border-radius: 999px;
          background: rgba(18, 18, 22, 0.72);
          backdrop-filter: blur(12px);
          -webkit-backdrop-filter: blur(12px);
          border: 1px solid rgba(255, 255, 255, 0.16);
          box-shadow: 0 8px 24px rgba(0, 0, 0, 0.28);
          opacity: 0;
          transform: translateY(-4px) scale(0.96);
          transition: opacity 0.18s ease, transform 0.18s ease;
        }
        .hot {
          position: fixed;
          top: 0;
          right: 0;
          width: 160px;
          height: 36px;
          pointer-events: auto;
          background: transparent;
        }
        .hot:hover + .zone, .zone:hover {
          opacity: 1;
          transform: translateY(0) scale(1);
        }
        button {
          all: unset;
          width: 24px;
          height: 24px;
          border-radius: 999px;
          display: grid;
          place-items: center;
          color: #f4f4f5;
          cursor: pointer;
          transition: background 0.14s ease, color 0.14s ease;
        }
        button:hover { background: rgba(255, 255, 255, 0.18); }
        button.drag { cursor: grab; opacity: 0.85; }
        button.drag:active { cursor: grabbing; }
        button.close:hover { background: #ef4444; color: #fff; }
        svg { width: 12px; height: 12px; stroke: currentColor; stroke-width: 2; fill: none; stroke-linecap: round; stroke-linejoin: round; }
      `;
      const hot = document.createElement('div');
      hot.className = 'hot';

      const zone = document.createElement('div');
      zone.className = 'zone';

      const mkBtn = (cls, title, svg, onClick) => {
        const b = document.createElement('button');
        b.className = cls;
        b.title = title;
        b.innerHTML = svg;
        b.addEventListener('click', (ev) => { ev.stopPropagation(); onClick(); });
        return b;
      };

      const dragBtn = mkBtn('drag', 'Déplacer la fenêtre',
        '<svg viewBox=""0 0 24 24""><circle cx=""9"" cy=""7"" r=""1.3"" fill=""currentColor""/><circle cx=""15"" cy=""7"" r=""1.3"" fill=""currentColor""/><circle cx=""9"" cy=""12"" r=""1.3"" fill=""currentColor""/><circle cx=""15"" cy=""12"" r=""1.3"" fill=""currentColor""/><circle cx=""9"" cy=""17"" r=""1.3"" fill=""currentColor""/><circle cx=""15"" cy=""17"" r=""1.3"" fill=""currentColor""/></svg>',
        () => {});
      dragBtn.addEventListener('mousedown', (ev) => { if (ev.button === 0) { ev.preventDefault(); post({ cmd: 'drag' }); } });

      const minBtn = mkBtn('min', 'Réduire',
        '<svg viewBox=""0 0 24 24""><line x1=""5"" y1=""12"" x2=""19"" y2=""12""/></svg>',
        () => post({ cmd: 'min' }));
      const maxBtn = mkBtn('max', 'Agrandir / Restaurer',
        '<svg viewBox=""0 0 24 24""><rect x=""5"" y=""5"" width=""14"" height=""14"" rx=""2""/></svg>',
        () => post({ cmd: 'max' }));
      const closeBtn = mkBtn('close', 'Fermer (Alt+F4)',
        '<svg viewBox=""0 0 24 24""><line x1=""6"" y1=""6"" x2=""18"" y2=""18""/><line x1=""18"" y1=""6"" x2=""6"" y2=""18""/></svg>',
        () => post({ cmd: 'close' }));

      zone.appendChild(dragBtn);
      zone.appendChild(minBtn);
      zone.appendChild(maxBtn);
      zone.appendChild(closeBtn);
      shadow.appendChild(style);
      shadow.appendChild(hot);
      shadow.appendChild(zone);
      document.documentElement.appendChild(host);
    }
    if (document.readyState === 'loading') {
      document.addEventListener('DOMContentLoaded', mountControls, { once: true });
    } else {
      mountControls();
    }
  }
})();
";

        public static string CheckRuntimeStatus()
        {
            try
            {
                string loaderDir = EmbeddedLibs.EnsureNativeLoaderFolder();
                if (string.IsNullOrEmpty(loaderDir)) return "ERR:no-loader-dir";
                CoreWebView2Environment.SetLoaderDllFolderPath(loaderDir);
                string ver = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrEmpty(ver)) return "ERR:no-runtime";
                return "OK:" + ver;
            }
            catch (Exception ex)
            {
                return "ERR:" + ex.GetType().Name + ":" + ex.Message;
            }
        }

        private class ChromelessForm : Form
        {
            private readonly bool _frameless;
            public ChromelessForm(bool frameless)
            {
                _frameless = frameless;
                this.DoubleBuffered = true;
                if (frameless)
                {
                    this.FormBorderStyle = FormBorderStyle.None;
                    this.Padding = new Padding(0);
                }
            }

            public void UpdateMaximizedBounds(Rectangle bounds)
            {
                this.MaximizedBounds = bounds;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    if (_frameless)
                    {
                        // Enable smooth taskbar minimize/restore + shadow while keeping 0px client border
                        cp.Style |= 0x00020000; // WS_MINIMIZEBOX
                        cp.Style |= 0x00010000; // WS_MAXIMIZEBOX
                        cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                    }
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (_frameless && m.Msg == NativeMethods.WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
                {
                    m.Result = IntPtr.Zero;
                    return;
                }
                base.WndProc(ref m);
            }
        }

        public static bool TryRun(AppConfig config, string url, string userDataDir)
        {
            try
            {
                string loaderDir = EmbeddedLibs.EnsureNativeLoaderFolder();
                if (string.IsNullOrEmpty(loaderDir)) return false;
                CoreWebView2Environment.SetLoaderDllFolderPath(loaderDir);
                string ver = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrEmpty(ver)) return false;

                string mode = (config.Mode ?? "window").ToLowerInvariant();
                bool isFullscreen = mode == "fullscreen" || mode == "kiosk";
                bool isMaximized = mode == "maximized";
                bool isFrameless = isFullscreen || !string.Equals(config.Frame, "native", StringComparison.OrdinalIgnoreCase);

                Color bg = ParseColorSafe(config.BgColor, Color.FromArgb(18, 18, 22));

                ChromelessForm form = new ChromelessForm(isFrameless);
                form.Text = config.Title;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.BackColor = bg;
                form.KeyPreview = true;

                int w = config.Width > 200 ? config.Width : 1200;
                int h = config.Height > 150 ? config.Height : 800;

                if (isFrameless)
                {
                    form.Size = new Size(w, h);
                    form.MinimumSize = new Size(320, 220);
                }
                else
                {
                    form.FormBorderStyle = config.AllowResize ? FormBorderStyle.Sizable : FormBorderStyle.FixedSingle;
                    form.MaximizeBox = config.AllowResize;
                    form.ClientSize = new Size(w, h);
                    form.MinimumSize = new Size(340, 240);
                }

                // Force native handle creation so taskbar & caption icons bind immediately
                IntPtr handle = form.Handle;
                IntPtr hSmall = IntPtr.Zero;
                IntPtr hBig = IntPtr.Zero;
                NativeMethods.ApplyExeIcon(form, out hSmall, out hBig);

                if (isFrameless && !isFullscreen)
                {
                    NativeMethods.TryApplyRoundedCorners(handle);
                    NativeMethods.TryApplyDropShadow(handle);
                }
                else if (!isFrameless)
                {
                    NativeMethods.TryApplyCaptionTheme(handle, bg);
                }

                if (isMaximized)
                {
                    form.UpdateMaximizedBounds(Screen.FromHandle(handle).WorkingArea);
                    form.WindowState = FormWindowState.Maximized;
                }
                else if (isFullscreen)
                {
                    form.FormBorderStyle = FormBorderStyle.None;
                    form.Bounds = Screen.FromHandle(handle).Bounds;
                    form.TopMost = (mode == "kiosk");
                }

                WebView2 webView = new WebView2();
                webView.Dock = DockStyle.Fill;
                webView.DefaultBackgroundColor = bg;
                form.Controls.Add(webView);

                bool isFsActive = isFullscreen;
                Rectangle restoreBounds = form.Bounds;
                FormBorderStyle restoreStyle = form.FormBorderStyle;

                Action toggleFullscreen = delegate
                {
                    if (!isFsActive)
                    {
                        restoreBounds = form.Bounds;
                        restoreStyle = form.FormBorderStyle;
                        form.WindowState = FormWindowState.Normal;
                        form.FormBorderStyle = FormBorderStyle.None;
                        form.Bounds = Screen.FromHandle(form.Handle).Bounds;
                        isFsActive = true;
                    }
                    else
                    {
                        form.FormBorderStyle = restoreStyle;
                        form.Bounds = restoreBounds;
                        isFsActive = false;
                    }
                };

                Action toggleMaximize = delegate
                {
                    if (isFsActive) return;
                    if (form.WindowState == FormWindowState.Maximized)
                    {
                        form.WindowState = FormWindowState.Normal;
                    }
                    else
                    {
                        form.UpdateMaximizedBounds(Screen.FromHandle(form.Handle).WorkingArea);
                        form.WindowState = FormWindowState.Maximized;
                    }
                };

                form.KeyDown += delegate (object s, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.F11)
                    {
                        toggleFullscreen();
                        e.Handled = true;
                    }
                };

                form.Load += async delegate
                {
                    try
                    {
                        Directory.CreateDirectory(userDataDir);
                        CoreWebView2EnvironmentOptions opts = new CoreWebView2EnvironmentOptions(
                            "--disable-features=msSmartScreenProtection,Translate --no-first-run");
                        CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userDataDir, opts);
                        await webView.EnsureCoreWebView2Async(env);

                        CoreWebView2 core = webView.CoreWebView2;
                        core.Settings.AreDevToolsEnabled = config.AllowDevTools;
                        core.Settings.AreDefaultContextMenusEnabled = config.AllowDevTools;
                        core.Settings.IsStatusBarEnabled = false;
                        core.Settings.IsZoomControlEnabled = true;

                        core.DocumentTitleChanged += delegate
                        {
                            if (!string.IsNullOrEmpty(core.DocumentTitle))
                            {
                                form.Text = core.DocumentTitle;
                            }
                        };

                        core.WindowCloseRequested += delegate { form.Close(); };

                        core.NewWindowRequested += delegate (object sender2, CoreWebView2NewWindowRequestedEventArgs e2)
                        {
                            try
                            {
                                if (!string.IsNullOrEmpty(e2.Uri) &&
                                    !e2.Uri.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase))
                                {
                                    e2.Handled = true;
                                    ProcessStartInfo psi = new ProcessStartInfo(e2.Uri);
                                    psi.UseShellExecute = true;
                                    Process.Start(psi);
                                }
                            }
                            catch { }
                        };

                        core.WebMessageReceived += delegate (object sender2, CoreWebView2WebMessageReceivedEventArgs e2)
                        {
                            try
                            {
                                string raw = e2.TryGetWebMessageAsString();
                                if (string.IsNullOrEmpty(raw)) return;
                                Dictionary<string, object> msg = MiniJson.Parse(raw) as Dictionary<string, object>;
                                if (msg == null || !msg.ContainsKey("cmd")) return;
                                string cmd = Convert.ToString(msg["cmd"]);
                                if (cmd == "close") form.Close();
                                else if (cmd == "min") form.WindowState = FormWindowState.Minimized;
                                else if (cmd == "max") toggleMaximize();
                                else if (cmd == "fullscreen") toggleFullscreen();
                                else if (cmd == "drag")
                                {
                                    NativeMethods.ReleaseCapture();
                                    NativeMethods.SendMessage(form.Handle, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero);
                                }
                                else if (cmd == "resize" && config.AllowResize && !isFsActive && form.WindowState == FormWindowState.Normal)
                                {
                                    int ht = 0;
                                    object htObj;
                                    if (msg.TryGetValue("ht", out htObj)) ht = Convert.ToInt32(htObj);
                                    if (ht >= 10 && ht <= 17)
                                    {
                                        NativeMethods.ReleaseCapture();
                                        NativeMethods.SendMessage(form.Handle, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(ht), IntPtr.Zero);
                                    }
                                }
                            }
                            catch { }
                        };

                        string cfgJson = "window.__H2E_CFG__=" +
                            "{frameless:" + (isFrameless ? "true" : "false") +
                            ",allowResize:" + (config.AllowResize ? "true" : "false") +
                            ",hoverControls:" + (isFrameless && config.HoverControls && mode != "kiosk" ? "true" : "false") +
                            "};";

                        await core.AddScriptToExecuteOnDocumentCreatedAsync(cfgJson + "\n" + ChromeBridgeScript);
                        core.Navigate(url);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(
                            "Erreur d'initialisation WebView2 :\n\n" + ex.Message,
                            config.Title,
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                        form.Close();
                    }
                };

                form.FormClosed += delegate
                {
                    try { webView.Dispose(); } catch { }
                    if (hSmall != IntPtr.Zero) NativeMethods.DestroyIcon(hSmall);
                    if (hBig != IntPtr.Zero) NativeMethods.DestroyIcon(hBig);
                };

                Application.Run(form);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static Color ParseColorSafe(string hex, Color fallback)
        {
            try
            {
                if (string.IsNullOrEmpty(hex)) return fallback;
                return ColorTranslator.FromHtml(hex.Trim());
            }
            catch
            {
                return fallback;
            }
        }
    }

    internal static class Program
    {
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("H2EXE100");
        private static readonly uint[] CrcTable = BuildCrcTable();

        [STAThread]
        private static void Main(string[] args)
        {
            EmbeddedLibs.Register();
            try { NativeMethods.SetProcessDPIAware(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                AppConfig config = LoadPayload(exePath);

                if (config == null)
                {
                    if (args != null && args.Length > 0 && args[0].StartsWith("--h2e-verify", StringComparison.OrdinalIgnoreCase))
                    {
                        Environment.ExitCode = 2;
                        return;
                    }
                    MessageBox.Show(
                        "Ce fichier est un modèle exécutable HTML2EXE sans application intégrée.\n\n" +
                        "Utilisez le site HTML2EXE Studio pour y intégrer votre fichier HTML.",
                        "HTML2EXE Studio",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                // Bind unique AppUserModelID so Windows Taskbar displays THIS .exe's custom icon!
                try
                {
                    NativeMethods.SetCurrentProcessExplicitAppUserModelID("Html2Exe." + SanitizeId(config.AppId));
                }
                catch { }

                if (args != null && args.Length > 0 && args[0].StartsWith("--h2e-verify", StringComparison.OrdinalIgnoreCase))
                {
                    RunSelfVerify(config, args[0]);
                    return;
                }

                Mutex singleMutex = null;
                bool ownsMutex = true;
                if (config.SingleInstance)
                {
                    string safeMutexId = SanitizeId(config.AppId);
                    singleMutex = new Mutex(true, "Local\\Html2Exe_" + safeMutexId, out ownsMutex);
                    if (!ownsMutex)
                    {
                        MessageBox.Show(
                            "« " + config.Title + " » est déjà en cours d'exécution.",
                            config.Title,
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        return;
                    }
                }

                try
                {
                    RunApplication(config, exePath);
                }
                finally
                {
                    if (singleMutex != null)
                    {
                        if (ownsMutex) { try { singleMutex.ReleaseMutex(); } catch { } }
                        singleMutex.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Impossible de démarrer l'application :\n\n" + ex.Message,
                    "Erreur HTML2EXE",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string CheckWebView2Safe()
        {
            try { return WebView2Host.CheckRuntimeStatus(); }
            catch (Exception ex) { return "ERR:" + ex.GetType().Name + ":" + ex.Message; }
        }

        private static bool RunWebView2Safe(AppConfig config, string url, string profileDir)
        {
            try { return WebView2Host.TryRun(config, url, profileDir); }
            catch { return false; }
        }

        private static void RunSelfVerify(AppConfig config, string arg)
        {
            LocalWebServer server = new LocalWebServer(config, 0);
            server.Start();
            try
            {
                string reportPath = null;
                int eq = arg.IndexOf('=');
                if (eq > 0 && eq + 1 < arg.Length) reportPath = arg.Substring(eq + 1).Trim('"');

                IntPtr hInst = NativeMethods.GetModuleHandleW(null);
                IntPtr hSm = NativeMethods.LoadImageW(hInst, new IntPtr(32512), NativeMethods.IMAGE_ICON, 16, 16, 0);
                IntPtr hLg = NativeMethods.LoadImageW(hInst, new IntPtr(32512), NativeMethods.IMAGE_ICON, 32, 32, 0);
                bool iconOk = (hSm != IntPtr.Zero && hLg != IntPtr.Zero);
                if (hSm != IntPtr.Zero) NativeMethods.DestroyIcon(hSm);
                if (hLg != IntPtr.Zero) NativeMethods.DestroyIcon(hLg);

                string wv2Status = CheckWebView2Safe();

                string url = "http://127.0.0.1:" + server.Port + "/";
                int bodyLen;
                using (WebClient wc = new WebClient())
                {
                    wc.Proxy = null;
                    byte[] data = wc.DownloadData(url);
                    bodyLen = data.Length;
                }

                string statusText = "OK|title=" + config.Title +
                    "|frame=" + config.Frame +
                    "|mode=" + config.Mode +
                    "|entry=" + config.EntryKey +
                    "|files=" + config.Files.Count +
                    "|port=" + server.Port +
                    "|bytes=" + bodyLen +
                    "|wv2=" + wv2Status +
                    "|iconRes=" + iconOk;

                if (!string.IsNullOrEmpty(reportPath)) File.WriteAllText(reportPath, statusText, Encoding.UTF8);
                Environment.ExitCode = bodyLen > 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                int eq = arg.IndexOf('=');
                if (eq > 0 && eq + 1 < arg.Length)
                {
                    try { File.WriteAllText(arg.Substring(eq + 1).Trim('"'), "ERR|" + ex.Message, Encoding.UTF8); } catch { }
                }
                Environment.ExitCode = 1;
            }
            finally
            {
                server.Stop();
            }
        }

        private static void RunApplication(AppConfig config, string exePath)
        {
            int preferredPort = config.PersistData ? ComputeStablePort(config.AppId) : 0;
            LocalWebServer server = new LocalWebServer(config, preferredPort);
            server.Start();

            string url = "http://127.0.0.1:" + server.Port + "/";
            string safeId = SanitizeId(config.AppId);
            string profileDir;
            bool deleteProfileOnExit;

            if (config.PersistData)
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                profileDir = Path.Combine(localAppData, "Html2Exe", safeId, "profile");
                deleteProfileOnExit = false;
            }
            else
            {
                profileDir = Path.Combine(Path.GetTempPath(), "Html2Exe", safeId + "_" + Guid.NewGuid().ToString("N").Substring(0, 10));
                deleteProfileOnExit = true;
            }

            try
            {
                string engine = (config.Engine ?? "auto").ToLowerInvariant();
                if (engine == "auto" || engine == "webview2")
                {
                    if (RunWebView2Safe(config, url, profileDir))
                    {
                        return;
                    }
                }

                // Fallback to Chromium --app= mode or default browser
                string browserPath = engine == "default" ? null : FindChromiumBrowser(engine);
                if (!string.IsNullOrEmpty(browserPath))
                {
                    Directory.CreateDirectory(profileDir);
                    StringBuilder arguments = new StringBuilder();
                    arguments.Append("--app=\"").Append(url).Append("\" ");
                    arguments.Append("--user-data-dir=\"").Append(profileDir).Append("\" ");
                    arguments.Append("--no-first-run --no-default-browser-check --disable-sync --disable-background-mode ");
                    arguments.Append("--disable-features=msEdgeSidebarV2,Translate,MediaRouter --new-window ");

                    string mode = (config.Mode ?? "window").ToLowerInvariant();
                    if (mode == "maximized") arguments.Append("--start-maximized ");
                    else if (mode == "fullscreen") arguments.Append("--start-fullscreen ");
                    else if (mode == "kiosk") arguments.Append("--kiosk \"").Append(url).Append("\" ");
                    else arguments.Append("--window-size=").Append(Math.Max(320, config.Width)).Append(",").Append(Math.Max(220, config.Height)).Append(" ");

                    ProcessStartInfo psi = new ProcessStartInfo(browserPath, arguments.ToString().Trim());
                    psi.UseShellExecute = false;
                    DateTime launchedAt = DateTime.UtcNow;
                    using (Process proc = Process.Start(psi))
                    {
                        if (proc != null) proc.WaitForExit();
                    }

                    double elapsedMs = (DateTime.UtcNow - launchedAt).TotalMilliseconds;
                    if (elapsedMs < 1500)
                    {
                        DateTime deadline = DateTime.UtcNow.AddSeconds(2.5);
                        while (DateTime.UtcNow < deadline && !server.HasAnyActivity) Thread.Sleep(150);
                        if (server.HasAnyActivity) ShowFallbackControlWindow(config, url, exePath, false);
                    }
                }
                else
                {
                    ProcessStartInfo psi = new ProcessStartInfo(url);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    ShowFallbackControlWindow(config, url, exePath, true);
                }
            }
            finally
            {
                server.Stop();
                if (deleteProfileOnExit) CleanupDirectory(profileDir);
            }
        }

        private static void ShowFallbackControlWindow(AppConfig config, string url, string exePath, bool isDefaultBrowser)
        {
            Form form = new Form();
            form.Text = config.Title;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = false;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.ClientSize = new Size(380, 138);
            form.BackColor = Color.FromArgb(24, 24, 30);
            form.ForeColor = Color.White;
            form.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            IntPtr hSm, hLg;
            NativeMethods.ApplyExeIcon(form, out hSm, out hLg);

            Label titleLabel = new Label { Text = config.Title, Font = new Font("Segoe UI", 11.5f, FontStyle.Bold), ForeColor = Color.White, Location = new Point(20, 16), Size = new Size(340, 26) };
            Label statusLabel = new Label
            {
                Text = isDefaultBrowser ? "Application ouverte dans votre navigateur par défaut." : "Serveur local actif. Fermez cette fenêtre pour quitter.",
                ForeColor = Color.FromArgb(180, 184, 198),
                Location = new Point(20, 46),
                Size = new Size(340, 24)
            };
            Button openBtn = new Button
            {
                Text = "Rouvrir la page",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(52, 58, 92),
                ForeColor = Color.White,
                Location = new Point(20, 84),
                Size = new Size(160, 34)
            };
            openBtn.Click += delegate { try { ProcessStartInfo p = new ProcessStartInfo(url); p.UseShellExecute = true; Process.Start(p); } catch { } };
            Button closeBtn = new Button
            {
                Text = "Quitter",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(170, 50, 50),
                ForeColor = Color.White,
                Location = new Point(200, 84),
                Size = new Size(160, 34)
            };
            closeBtn.Click += delegate { form.Close(); };

            form.Controls.Add(titleLabel);
            form.Controls.Add(statusLabel);
            form.Controls.Add(openBtn);
            form.Controls.Add(closeBtn);
            form.FormClosed += delegate
            {
                if (hSm != IntPtr.Zero) NativeMethods.DestroyIcon(hSm);
                if (hLg != IntPtr.Zero) NativeMethods.DestroyIcon(hLg);
            };
            Application.Run(form);
        }

        private static string FindChromiumBrowser(string preference)
        {
            List<string> candidates = new List<string>();
            if (preference == "chrome") { AddChromeCandidates(candidates); AddEdgeCandidates(candidates); }
            else { AddEdgeCandidates(candidates); AddChromeCandidates(candidates); }
            AddRegistryAppPath(candidates, "brave.exe");
            foreach (string path in candidates)
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
            }
            return null;
        }

        private static void AddEdgeCandidates(List<string> list)
        {
            AddRegistryAppPath(list, "msedge.exe");
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(pf86)) list.Add(Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"));
            if (!string.IsNullOrEmpty(pf)) list.Add(Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"));
        }

        private static void AddChromeCandidates(List<string> list)
        {
            AddRegistryAppPath(list, "chrome.exe");
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(pf)) list.Add(Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"));
            if (!string.IsNullOrEmpty(pf86)) list.Add(Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"));
            if (!string.IsNullOrEmpty(local)) list.Add(Path.Combine(local, @"Google\Chrome\Application\chrome.exe"));
        }

        private static void AddRegistryAppPath(List<string> list, string exeName)
        {
            string subKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exeName;
            try { using (RegistryKey key = Registry.LocalMachine.OpenSubKey(subKey)) { if (key != null) { string v = key.GetValue(null) as string; if (!string.IsNullOrEmpty(v)) list.Add(v.Trim('"')); } } } catch { }
            try { using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subKey)) { if (key != null) { string v = key.GetValue(null) as string; if (!string.IsNullOrEmpty(v)) list.Add(v.Trim('"')); } } } catch { }
        }

        private static void CleanupDirectory(string path)
        {
            for (int i = 0; i < 6; i++)
            {
                try { if (Directory.Exists(path)) Directory.Delete(path, true); return; }
                catch { Thread.Sleep(220); }
            }
        }

        private static int ComputeStablePort(string appId)
        {
            uint hash = 2166136261u;
            string s = appId ?? "html2exe";
            for (int i = 0; i < s.Length; i++) { hash ^= s[i]; hash *= 16777619u; }
            return 49200 + (int)(hash % 15000u);
        }

        private static string SanitizeId(string input)
        {
            if (string.IsNullOrEmpty(input)) return "app";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < input.Length && sb.Length < 48; i++)
            {
                char c = input[i];
                sb.Append(((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_') ? c : '_');
            }
            return sb.Length > 0 ? sb.ToString() : "app";
        }

        private static AppConfig LoadPayload(string exePath)
        {
            using (FileStream fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (fs.Length < 20) return null;
                fs.Seek(-20, SeekOrigin.End);
                byte[] trailer = new byte[20];
                ReadExact(fs, trailer, 0, 20);
                for (int i = 0; i < Magic.Length; i++) if (trailer[12 + i] != Magic[i]) return null;

                uint manifestLen = BitConverter.ToUInt32(trailer, 0);
                uint payloadLen = BitConverter.ToUInt32(trailer, 4);
                uint expectedCrc = BitConverter.ToUInt32(trailer, 8);
                long totalDataLen = (long)manifestLen + (long)payloadLen;
                if (totalDataLen <= 0 || totalDataLen + 20 > fs.Length) throw new InvalidDataException("Données intégrées corrompues (taille invalide).");

                fs.Seek(fs.Length - 20 - totalDataLen, SeekOrigin.Begin);
                byte[] payloadBytes = new byte[payloadLen];
                ReadExact(fs, payloadBytes, 0, (int)payloadLen);
                byte[] manifestBytes = new byte[manifestLen];
                ReadExact(fs, manifestBytes, 0, (int)manifestLen);

                uint crc = UpdateCrc(0xFFFFFFFFu, payloadBytes, 0, payloadBytes.Length);
                crc = UpdateCrc(crc, manifestBytes, 0, manifestBytes.Length);
                crc ^= 0xFFFFFFFFu;
                if (crc != expectedCrc) throw new InvalidDataException("Échec CRC32 : le fichier est peut-être corrompu.");

                Dictionary<string, object> root = MiniJson.Parse(Encoding.UTF8.GetString(manifestBytes)) as Dictionary<string, object>;
                if (root == null) throw new InvalidDataException("Manifeste JSON invalide.");

                AppConfig cfg = new AppConfig();
                cfg.Title = GetString(root, "title", cfg.Title);
                cfg.AppId = GetString(root, "appId", cfg.AppId);
                cfg.Entry = NormalizeWebPath(GetString(root, "entry", "index.html"));
                cfg.Width = GetInt(root, "width", 1200);
                cfg.Height = GetInt(root, "height", 800);
                cfg.Mode = GetString(root, "mode", "window");
                cfg.Frame = GetString(root, "frame", "frameless");
                cfg.Engine = GetString(root, "engine", "auto");
                cfg.BgColor = GetString(root, "bgColor", "#121216");
                cfg.HoverControls = GetBool(root, "hoverControls", true);
                cfg.PersistData = GetBool(root, "persistData", false);
                cfg.AllowDevTools = GetBool(root, "allowDevTools", true);
                cfg.AllowResize = GetBool(root, "allowResize", true);
                cfg.SingleInstance = GetBool(root, "singleInstance", false);
                cfg.InjectFavicon = GetBool(root, "injectFavicon", true);
                cfg.IconFile = NormalizeWebPath(GetString(root, "iconFile", ""));
                cfg.EntryKey = cfg.Entry;

                List<object> filesList = root.ContainsKey("files") ? root["files"] as List<object> : null;
                if (filesList != null)
                {
                    foreach (object item in filesList)
                    {
                        Dictionary<string, object> fd = item as Dictionary<string, object>;
                        if (fd == null) continue;
                        string path = NormalizeWebPath(GetString(fd, "path", ""));
                        int offset = GetInt(fd, "offset", -1);
                        int length = GetInt(fd, "length", -1);
                        bool isGzip = GetBool(fd, "gzip", false);
                        string mime = GetString(fd, "mime", GuessMime(path));
                        if (string.IsNullOrEmpty(path) || offset < 0 || length < 0 || (long)offset + length > payloadBytes.Length) continue;

                        byte[] raw = new byte[length];
                        Buffer.BlockCopy(payloadBytes, offset, raw, 0, length);
                        if (isGzip) raw = DecompressGzip(raw);
                        cfg.Files[path] = new EmbeddedFile { Path = path, Mime = mime, Data = raw, Gzip = isGzip };
                    }
                }

                if (!cfg.Files.ContainsKey(cfg.EntryKey))
                {
                    foreach (string k in cfg.Files.Keys)
                    {
                        if (k.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || k.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
                        { cfg.EntryKey = k; break; }
                    }
                }

                if (cfg.Files.ContainsKey(cfg.EntryKey))
                {
                    EmbeddedFile entryFile = cfg.Files[cfg.EntryKey];
                    if (entryFile.Mime.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
                    {
                        string html = Encoding.UTF8.GetString(entryFile.Data);
                        bool changed = false;

                        if (cfg.InjectFavicon && !string.IsNullOrEmpty(cfg.IconFile) && cfg.Files.ContainsKey(cfg.IconFile))
                        {
                            if (html.IndexOf("rel=\"icon\"", StringComparison.OrdinalIgnoreCase) < 0 &&
                                html.IndexOf("rel='icon'", StringComparison.OrdinalIgnoreCase) < 0 &&
                                html.IndexOf("shortcut icon", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                html = InjectBeforeHeadClose(html, "<link rel=\"icon\" href=\"/" + cfg.IconFile + "\">");
                                changed = true;
                            }
                        }

                        if (html.IndexOf("<title", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            html = InjectBeforeHeadClose(html, "<title>" + HtmlEscape(cfg.Title) + "</title>");
                            changed = true;
                        }

                        if (changed) entryFile.Data = Encoding.UTF8.GetBytes(html);
                    }
                }
                return cfg;
            }
        }

        private static string InjectBeforeHeadClose(string html, string snippet)
        {
            int idx = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) return html.Insert(idx, snippet);
            int bodyIdx = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
            if (bodyIdx >= 0) return html.Insert(bodyIdx, "<head>" + snippet + "</head>");
            return snippet + html;
        }

        private static string HtmlEscape(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static byte[] DecompressGzip(byte[] input)
        {
            using (MemoryStream msIn = new MemoryStream(input))
            using (GZipStream gz = new GZipStream(msIn, CompressionMode.Decompress))
            using (MemoryStream msOut = new MemoryStream())
            {
                byte[] buffer = new byte[16384];
                int read;
                while ((read = gz.Read(buffer, 0, buffer.Length)) > 0) msOut.Write(buffer, 0, read);
                return msOut.ToArray();
            }
        }

        private static void ReadExact(Stream s, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int r = s.Read(buffer, offset + total, count - total);
                if (r <= 0) throw new EndOfStreamException("Fin de fichier inattendue.");
                total += r;
            }
        }

        private static string NormalizeWebPath(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string p = raw.Replace('\\', '/').Trim();
            while (p.StartsWith("./")) p = p.Substring(2);
            while (p.StartsWith("/")) p = p.Substring(1);
            if (p.Contains(".."))
            {
                string[] parts = p.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                List<string> safe = new List<string>();
                for (int i = 0; i < parts.Length; i++) if (parts[i] != "." && parts[i] != "..") safe.Add(parts[i]);
                p = string.Join("/", safe.ToArray());
            }
            return p;
        }

        private static string GuessMime(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".html": case ".htm": return "text/html; charset=utf-8";
                case ".css": return "text/css; charset=utf-8";
                case ".js": case ".mjs": return "application/javascript; charset=utf-8";
                case ".json": return "application/json; charset=utf-8";
                case ".svg": return "image/svg+xml";
                case ".png": return "image/png";
                case ".jpg": case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".webp": return "image/webp";
                case ".ico": return "image/x-icon";
                case ".wasm": return "application/wasm";
                case ".woff": return "font/woff";
                case ".woff2": return "font/woff2";
                case ".ttf": return "font/ttf";
                case ".otf": return "font/otf";
                case ".mp3": return "audio/mpeg";
                case ".wav": return "audio/wav";
                case ".ogg": return "audio/ogg";
                case ".mp4": return "video/mp4";
                case ".webm": return "video/webm";
                case ".txt": return "text/plain; charset=utf-8";
                case ".xml": return "application/xml; charset=utf-8";
                case ".pdf": return "application/pdf";
                default: return "application/octet-stream";
            }
        }

        private static string GetString(Dictionary<string, object> d, string k, string fb) { object v; return (d.TryGetValue(k, out v) && v != null) ? v.ToString() : fb; }
        private static int GetInt(Dictionary<string, object> d, string k, int fb)
        {
            object v; if (!d.TryGetValue(k, out v) || v == null) return fb;
            if (v is double) return (int)(double)v;
            if (v is int) return (int)v;
            int p; return int.TryParse(v.ToString(), out p) ? p : fb;
        }
        private static bool GetBool(Dictionary<string, object> d, string k, bool fb)
        {
            object v; if (!d.TryGetValue(k, out v) || v == null) return fb;
            if (v is bool) return (bool)v;
            bool p; return bool.TryParse(v.ToString(), out p) ? p : fb;
        }

        private static uint[] BuildCrcTable()
        {
            uint[] table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int j = 0; j < 8; j++) c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                table[i] = c;
            }
            return table;
        }

        private static uint UpdateCrc(uint crc, byte[] data, int offset, int length)
        {
            for (int i = 0; i < length; i++) crc = CrcTable[(crc ^ data[offset + i]) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        private class LocalWebServer
        {
            private readonly AppConfig _config;
            private readonly int _preferredPort;
            private TcpListener _listener;
            private Thread _acceptThread;
            private volatile bool _running;
            private int _activityCount;

            public int Port { get; private set; }
            public bool HasAnyActivity { get { return Interlocked.CompareExchange(ref _activityCount, 0, 0) > 0; } }

            public LocalWebServer(AppConfig config, int preferredPort) { _config = config; _preferredPort = preferredPort; }

            public void Start()
            {
                if (_preferredPort > 0)
                {
                    for (int offset = 0; offset < 10; offset++)
                    {
                        try { _listener = new TcpListener(IPAddress.Loopback, _preferredPort + offset); _listener.Start(32); Port = ((IPEndPoint)_listener.LocalEndpoint).Port; break; }
                        catch { _listener = null; }
                    }
                }
                if (_listener == null) { _listener = new TcpListener(IPAddress.Loopback, 0); _listener.Start(32); Port = ((IPEndPoint)_listener.LocalEndpoint).Port; }
                _running = true;
                _acceptThread = new Thread(AcceptLoop) { IsBackground = true };
                _acceptThread.Start();
            }

            public void Stop() { _running = false; try { if (_listener != null) _listener.Stop(); } catch { } }

            private void AcceptLoop()
            {
                while (_running)
                {
                    try { TcpClient client = _listener.AcceptTcpClient(); ThreadPool.QueueUserWorkItem(HandleClient, client); }
                    catch { if (!_running) break; }
                }
            }

            private void HandleClient(object state)
            {
                using (TcpClient client = (TcpClient)state)
                {
                    try
                    {
                        client.ReceiveTimeout = 5000;
                        client.SendTimeout = 10000;
                        using (NetworkStream stream = client.GetStream())
                        {
                            string requestLine = ReadLine(stream);
                            if (string.IsNullOrEmpty(requestLine)) return;
                            string headerLine;
                            while (!string.IsNullOrEmpty(headerLine = ReadLine(stream))) { }

                            Interlocked.Increment(ref _activityCount);
                            string[] parts = requestLine.Split(' ');
                            if (parts.Length < 2) { SendSimpleResponse(stream, "400 Bad Request", "text/plain", new byte[0], false); return; }

                            string method = parts[0].ToUpperInvariant();
                            string rawTarget = parts[1];
                            int qIdx = rawTarget.IndexOf('?'); if (qIdx >= 0) rawTarget = rawTarget.Substring(0, qIdx);
                            int hIdx = rawTarget.IndexOf('#'); if (hIdx >= 0) rawTarget = rawTarget.Substring(0, hIdx);
                            string norm = NormalizeWebPath(Uri.UnescapeDataString(rawTarget));

                            if (method == "OPTIONS")
                            {
                                byte[] opt = Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nAllow: GET, HEAD, OPTIONS\r\nConnection: close\r\n\r\n");
                                stream.Write(opt, 0, opt.Length); return;
                            }
                            bool isHead = method == "HEAD";
                            if (method != "GET" && method != "HEAD") { SendSimpleResponse(stream, "405 Method Not Allowed", "text/plain", new byte[0], isHead); return; }

                            EmbeddedFile file = null;
                            if (string.IsNullOrEmpty(norm)) _config.Files.TryGetValue(_config.EntryKey, out file);
                            else if (!_config.Files.TryGetValue(norm, out file))
                            {
                                if (string.Equals(norm, "favicon.ico", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (!string.IsNullOrEmpty(_config.IconFile)) _config.Files.TryGetValue(_config.IconFile, out file);
                                    if (file == null) { SendSimpleResponse(stream, "204 No Content", "image/x-icon", new byte[0], true); return; }
                                }
                                else { _config.Files.TryGetValue(norm + "/index.html", out file); }
                            }

                            if (file == null) { SendSimpleResponse(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("404 - Fichier introuvable : " + norm), isHead); return; }
                            SendSimpleResponse(stream, "200 OK", file.Mime, file.Data, isHead);
                        }
                    }
                    catch { }
                }
            }

            private static string ReadLine(Stream stream)
            {
                StringBuilder sb = new StringBuilder();
                int b;
                while (sb.Length < 8192 && (b = stream.ReadByte()) != -1) { if (b == '\r') continue; if (b == '\n') break; sb.Append((char)b); }
                return sb.ToString();
            }

            private static void SendSimpleResponse(Stream stream, string status, string contentType, byte[] body, bool isHead)
            {
                string header = "HTTP/1.1 " + status + "\r\nContent-Type: " + contentType + "\r\nContent-Length: " + body.Length +
                    "\r\nCache-Control: no-store, no-cache, must-revalidate\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(header);
                stream.Write(hb, 0, hb.Length);
                if (!isHead && body.Length > 0) stream.Write(body, 0, body.Length);
                stream.Flush();
            }
        }
    }

    internal static class MiniJson
    {
        public static object Parse(string json) { if (json == null) return null; int i = 0; SkipWs(json, ref i); return ParseVal(json, ref i); }
        private static object ParseVal(string s, ref int i)
        {
            SkipWs(s, ref i); if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ParseObj(s, ref i);
            if (c == '[') return ParseArr(s, ref i);
            if (c == '"') return ParseStr(s, ref i);
            if (c == 't' && Match(s, ref i, "true")) return true;
            if (c == 'f' && Match(s, ref i, "false")) return false;
            if (c == 'n' && Match(s, ref i, "null")) return null;
            return ParseNum(s, ref i);
        }
        private static Dictionary<string, object> ParseObj(string s, ref int i)
        {
            Dictionary<string, object> obj = new Dictionary<string, object>(StringComparer.Ordinal);
            i++; SkipWs(s, ref i); if (i < s.Length && s[i] == '}') { i++; return obj; }
            while (i < s.Length)
            {
                SkipWs(s, ref i); if (s[i] != '"') throw new FormatException("JSON key expected");
                string key = ParseStr(s, ref i); SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("':' expected");
                i++; obj[key] = ParseVal(s, ref i); SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; break; }
                throw new FormatException("',' or '}' expected");
            }
            return obj;
        }
        private static List<object> ParseArr(string s, ref int i)
        {
            List<object> list = new List<object>();
            i++; SkipWs(s, ref i); if (i < s.Length && s[i] == ']') { i++; return list; }
            while (i < s.Length)
            {
                list.Add(ParseVal(s, ref i)); SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; break; }
                throw new FormatException("',' or ']' expected");
            }
            return list;
        }
        private static string ParseStr(string s, ref int i)
        {
            StringBuilder sb = new StringBuilder(); i++;
            while (i < s.Length)
            {
                char c = s[i++]; if (c == '"') return sb.ToString();
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u': if (i + 4 <= s.Length) { sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; } break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            throw new FormatException("Unterminated string");
        }
        private static double ParseNum(string s, ref int i) { int st = i; while (i < s.Length && "0123456789+-.eE".IndexOf(s[i]) >= 0) i++; return double.Parse(s.Substring(st, i - st), System.Globalization.CultureInfo.InvariantCulture); }
        private static bool Match(string s, ref int i, string lit) { if (i + lit.Length <= s.Length && string.CompareOrdinal(s, i, lit, 0, lit.Length) == 0) { i += lit.Length; return true; } return false; }
        private static void SkipWs(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
    }
}

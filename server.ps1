param(
    [int]$Port = 28765,
    [switch]$OpenBrowser
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Url  = "http://127.0.0.1:$Port/"

try {
    $Host.UI.RawUI.WindowTitle = "《废都物语》高清重制版 - 本地游戏服务（游玩期间请勿关闭）"
} catch {}

function Open-RuinaBrowser {
    param([string]$TargetUrl)
    $edge = @(
        "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
        "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
    ) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1

    if ($edge) {
        Start-Process -FilePath $edge -ArgumentList "--app=$TargetUrl --window-size=1360,840"
        return $true
    } else {
        Start-Process $TargetUrl
        return $false
    }
}

function Test-RuinaAlreadyRunning {
    param([int]$CheckPort)
    try {
        $req = [System.Net.HttpWebRequest]::Create("http://127.0.0.1:$CheckPort/index.html")
        $req.Method = "GET"
        $req.Proxy = $null
        $req.Timeout = 1500
        $req.ReadWriteTimeout = 1500
        $resp = $req.GetResponse()
        try {
            $sr = New-Object System.IO.StreamReader($resp.GetResponseStream(), [System.Text.Encoding]::UTF8)
            try {
                $body = $sr.ReadToEnd()
                if ($body -and ($body.IndexOf("Ruina", [System.StringComparison]::OrdinalIgnoreCase) -ge 0 -or $body.Contains("废都物语"))) {
                    return "RUINA"
                }
                return "OTHER"
            } finally { $sr.Dispose() }
        } finally { $resp.Close() }
    } catch {
        # Check if TCP port is listening by a non-HTTP process
        try {
            $tcp = New-Object System.Net.Sockets.TcpClient
            $ar = $tcp.BeginConnect([System.Net.IPAddress]::Loopback, $CheckPort, $null, $null)
            $ok = $ar.AsyncWaitHandle.WaitOne(400, $false)
            if ($ok -and $tcp.Connected) {
                $tcp.EndConnect($ar)
                $tcp.Close()
                return "OTHER"
            }
            $tcp.Close()
        } catch {}
        return "FREE"
    }
}

$portState = Test-RuinaAlreadyRunning -CheckPort $Port
if ($portState -eq "RUINA") {
    Write-Host ""
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host "  检测到《废都物语》高清重制版服务已在运行中！" -ForegroundColor Green
    Write-Host "  正在为您重新打开游戏窗口：$Url" -ForegroundColor Yellow
    Write-Host "============================================================" -ForegroundColor Cyan
    if ($OpenBrowser) {
        [void](Open-RuinaBrowser -TargetUrl $Url)
    }
    Start-Sleep -Seconds 2
    exit 0
}
elseif ($portState -eq "OTHER") {
    Write-Host ""
    Write-Host "============================================================" -ForegroundColor Red
    Write-Host "  【启动失败】本地端口 $Port 正被其他程序占用。" -ForegroundColor Red
    Write-Host "  请关闭占用该端口的程序后再重新双击「开始游戏.bat」。" -ForegroundColor Yellow
    Write-Host "  （为保证您的浏览器存档不丢失，游戏固定使用端口 $Port。）" -ForegroundColor Gray
    Write-Host "============================================================" -ForegroundColor Red
    Read-Host "按回车键关闭窗口"
    exit 1
}

$Code = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class RuinaWindowGuard {
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    private const int VK_LBUTTON = 0x01;
    private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    private static volatile bool _guardRunning;

    public static void Start(int minDipW, int minDipH) {
        if (_guardRunning) return;
        _guardRunning = true;
        try { SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); }
        catch {
            try { SetProcessDPIAware(); } catch { }
        }
        var th = new Thread(() => Loop(minDipW, minDipH));
        th.IsBackground = true;
        th.Start();
    }

    public static void Stop() {
        _guardRunning = false;
    }

    private static void Loop(int minDipW, int minDipH) {
        var titleBuf = new StringBuilder(256);
        var clsBuf = new StringBuilder(128);
        while (_guardRunning) {
            try {
                bool mouseDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
                if (!mouseDown) {
                    EnumWindows((hWnd, lParam) => {
                        if (!IsWindowVisible(hWnd) || IsIconic(hWnd) || IsZoomed(hWnd)) return true;
                        titleBuf.Length = 0;
                        if (GetWindowText(hWnd, titleBuf, titleBuf.Capacity) <= 0) return true;
                        string title = titleBuf.ToString();
                        if (title.IndexOf("\u5e9f\u90fd\u7269\u8bed", StringComparison.Ordinal) < 0 ||
                            title.IndexOf("Ruina", StringComparison.OrdinalIgnoreCase) < 0) return true;

                        clsBuf.Length = 0;
                        GetClassName(hWnd, clsBuf, clsBuf.Capacity);
                        string cls = clsBuf.ToString();
                        if (!cls.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase)) return true;

                        RECT rc;
                        if (!GetWindowRect(hWnd, out rc)) return true;
                        int w = rc.Right - rc.Left;
                        int h = rc.Bottom - rc.Top;
                        if (w <= 0 || h <= 0) return true;

                        uint dpi = 96;
                        try {
                            uint d = GetDpiForWindow(hWnd);
                            if (d >= 72 && d <= 480) dpi = d;
                        } catch { }
                        double scale = dpi / 96.0;

                        int reqW = (int)Math.Round(minDipW * scale);
                        int reqH = (int)Math.Round(minDipH * scale);

                        MONITORINFO mi = new MONITORINFO();
                        mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                        IntPtr hMon = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
                        bool hasMon = hMon != IntPtr.Zero && GetMonitorInfo(hMon, ref mi);
                        if (hasMon) {
                            int workW = Math.Max(320, mi.rcWork.Right - mi.rcWork.Left);
                            int workH = Math.Max(320, mi.rcWork.Bottom - mi.rcWork.Top);
                            reqW = Math.Min(reqW, workW);
                            reqH = Math.Min(reqH, workH);
                        }

                        if (w < reqW || h < reqH) {
                            int newW = Math.Max(w, reqW);
                            int newH = Math.Max(h, reqH);
                            int newX = rc.Left;
                            int newY = rc.Top;
                            if (hasMon) {
                                if (newX + newW > mi.rcWork.Right) newX = Math.Max(mi.rcWork.Left, mi.rcWork.Right - newW);
                                if (newY + newH > mi.rcWork.Bottom) newY = Math.Max(mi.rcWork.Top, mi.rcWork.Bottom - newH);
                            }
                            SetWindowPos(hWnd, IntPtr.Zero, newX, newY, newW, newH, SWP_NOZORDER | SWP_NOACTIVATE);
                        }
                        return true;
                    }, IntPtr.Zero);
                }
            } catch { }
            Thread.Sleep(100);
        }
    }
}

public class RuinaStaticServer {
    private readonly string _root;
    private readonly string _rootPrefix;
    private readonly int _port;
    private TcpListener _listener;
    private volatile bool _running;

    private static readonly Dictionary<string, string> Mime = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
        { ".html", "text/html; charset=utf-8" },
        { ".css",  "text/css; charset=utf-8" },
        { ".js",   "application/javascript; charset=utf-8" },
        { ".json", "application/json; charset=utf-8" },
        { ".png",  "image/png" },
        { ".jpg",  "image/jpeg" },
        { ".jpeg", "image/jpeg" },
        { ".ogg",  "audio/ogg" },
        { ".wav",  "audio/wav" },
        { ".ico",  "image/x-icon" },
        { ".woff", "font/woff" },
        { ".woff2", "font/woff2" },
        { ".ttf",  "font/ttf" },
        { ".otf",  "font/otf" }
    };

    private static readonly HashSet<string> CacheableStaticExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        ".png", ".jpg", ".jpeg", ".ogg", ".wav", ".ico", ".woff", ".woff2", ".ttf", ".otf"
    };

    public RuinaStaticServer(string root, int port) {
        _root = Path.GetFullPath(root);
        _rootPrefix = _root.EndsWith(Path.DirectorySeparatorChar.ToString())
            ? _root
            : (_root + Path.DirectorySeparatorChar);
        _port = port;
    }

    public void Bind() {
        if (_listener != null) return;
        _listener = new TcpListener(IPAddress.Loopback, _port);
        _listener.Start();
        _running = true;
    }

    public void Start() {
        if (_listener == null) Bind();
        while (_running) {
            TcpClient client = null;
            try { client = _listener.AcceptTcpClient(); }
            catch { break; }
            ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
        }
    }

    public void Stop() {
        _running = false;
        try { _listener.Stop(); } catch {}
    }

    private static int ParseSingleByteRange(string rangeHeader, long fileLen, out long start, out long end) {
        start = 0;
        end = fileLen > 0 ? (fileLen - 1) : 0;
        if (string.IsNullOrWhiteSpace(rangeHeader)) return 0;
        string trimmed = rangeHeader.Trim();
        if (!trimmed.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return 0;
        string spec = trimmed.Substring(6).Trim();
        if (string.IsNullOrEmpty(spec) || spec.IndexOf(',') >= 0) return 0;
        int dash = spec.IndexOf('-');
        if (dash < 0) return 0;

        string sPart = spec.Substring(0, dash).Trim();
        string ePart = spec.Substring(dash + 1).Trim();

        if (sPart.Length == 0) {
            long suffix;
            if (!long.TryParse(ePart, NumberStyles.None, CultureInfo.InvariantCulture, out suffix)) return 0;
            if (suffix <= 0 || fileLen <= 0) return -1;
            start = suffix >= fileLen ? 0 : (fileLen - suffix);
            end = fileLen - 1;
            return 1;
        }

        long s;
        if (!long.TryParse(sPart, NumberStyles.None, CultureInfo.InvariantCulture, out s)) return 0;
        if (fileLen <= 0 || s >= fileLen) return -1;

        if (ePart.Length == 0) {
            start = s;
            end = fileLen - 1;
            return 1;
        }

        long e;
        if (!long.TryParse(ePart, NumberStyles.None, CultureInfo.InvariantCulture, out e)) return 0;
        if (e < s) return -1;
        start = s;
        end = e >= fileLen ? (fileLen - 1) : e;
        return 1;
    }

    private static bool MatchesIfNoneMatch(string headerVal, string etag) {
        if (string.IsNullOrWhiteSpace(headerVal)) return false;
        string trimmed = headerVal.Trim();
        if (trimmed == "*") return true;
        string[] tags = trimmed.Split(',');
        for (int i = 0; i < tags.Length; i++) {
            string t = tags[i].Trim();
            if (t.StartsWith("W/", StringComparison.Ordinal)) t = t.Substring(2).Trim();
            if (string.Equals(t, etag, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private void HandleClient(TcpClient client) {
        using (client)
        using (var ns = client.GetStream()) {
            try {
                ns.ReadTimeout = 5000;
                ns.WriteTimeout = 15000;
                HandleRequest(ns, ns);
            } catch { }
        }
    }

    public void HandleRequest(Stream reqStream, Stream respStream) {
        var reader = new StreamReader(reqStream, Encoding.ASCII, false, 2048, true);
        string reqLine = reader.ReadLine();
        if (string.IsNullOrEmpty(reqLine)) return;

        string rangeHeader = null;
        string ifNoneMatch = null;
        string ifModifiedSince = null;
        string line;
        int headerCount = 0;
        while (!string.IsNullOrEmpty(line = reader.ReadLine())) {
            if (++headerCount > 64) break;
            int colon = line.IndexOf(':');
            if (colon <= 0) continue;
            string hName = line.Substring(0, colon).Trim();
            string hVal = line.Substring(colon + 1).Trim();
            if (hName.Equals("Range", StringComparison.OrdinalIgnoreCase)) rangeHeader = hVal;
            else if (hName.Equals("If-None-Match", StringComparison.OrdinalIgnoreCase)) ifNoneMatch = hVal;
            else if (hName.Equals("If-Modified-Since", StringComparison.OrdinalIgnoreCase)) ifModifiedSince = hVal;
        }

        string[] parts = reqLine.Split(' ');
        if (parts.Length < 2) return;
        string method = parts[0].ToUpperInvariant();
        if (method != "GET" && method != "HEAD") {
            WriteError(respStream, 405, "Method Not Allowed", "Method Not Allowed", "Allow: GET, HEAD\r\n", false);
            return;
        }
        bool isHead = (method == "HEAD");

        string rawUrl = parts[1];
        int qIdx = rawUrl.IndexOf('?');
        if (qIdx >= 0) rawUrl = rawUrl.Substring(0, qIdx);

        string rel = Uri.UnescapeDataString(rawUrl).TrimStart('/');
        if (string.IsNullOrWhiteSpace(rel)) rel = "index.html";
        if (rel.Contains("..")) { WriteError(respStream, 403, "Forbidden", "Forbidden", null, isHead); return; }

        string full = Path.GetFullPath(Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(_rootPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) {
            WriteError(respStream, 404, "Not Found", "Not Found: " + rel, null, isHead);
            return;
        }

        var fi = new FileInfo(full);
        long fileLen = fi.Length;
        DateTime lastWriteUtc = fi.LastWriteTimeUtc;
        DateTime lastWriteSec = new DateTime(lastWriteUtc.Ticks - (lastWriteUtc.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);
        string etag = "\"" + fileLen.ToString("x") + "-" + lastWriteUtc.Ticks.ToString("x") + "\"";
        string lastMod = lastWriteSec.ToString("R", CultureInfo.InvariantCulture);

        string ext = Path.GetExtension(full);
        string ct = Mime.ContainsKey(ext) ? Mime[ext] : "application/octet-stream";
        string cacheControl = CacheableStaticExts.Contains(ext) ? "public, max-age=86400" : "no-cache";

        if (string.IsNullOrWhiteSpace(rangeHeader)) {
            bool notModified = false;
            if (!string.IsNullOrWhiteSpace(ifNoneMatch)) {
                notModified = MatchesIfNoneMatch(ifNoneMatch, etag);
            } else if (!string.IsNullOrWhiteSpace(ifModifiedSince)) {
                DateTime ims;
                if (DateTime.TryParse(ifModifiedSince, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out ims)) {
                    if (lastWriteSec <= ims) notModified = true;
                }
            }
            if (notModified) {
                string h304 = "HTTP/1.1 304 Not Modified\r\n" +
                    "ETag: " + etag + "\r\n" +
                    "Last-Modified: " + lastMod + "\r\n" +
                    "Cache-Control: " + cacheControl + "\r\n" +
                    "Connection: close\r\n\r\n";
                byte[] b304 = Encoding.ASCII.GetBytes(h304);
                respStream.Write(b304, 0, b304.Length);
                return;
            }
        }

        long start;
        long end;
        int rangeState = ParseSingleByteRange(rangeHeader, fileLen, out start, out end);
        if (rangeState < 0) {
            WriteError(respStream, 416, "Range Not Satisfiable", "Range Not Satisfiable",
                "Content-Range: bytes */" + fileLen + "\r\nAccept-Ranges: bytes\r\n", isHead);
            return;
        }

        bool isPartial = (rangeState > 0);
        long contentLen = isPartial ? (end - start + 1) : fileLen;
        string statusLine = isPartial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n";
        var sb = new StringBuilder(256);
        sb.Append(statusLine);
        sb.Append("Content-Type: ").Append(ct).Append("\r\n");
        sb.Append("Content-Length: ").Append(contentLen).Append("\r\n");
        sb.Append("Accept-Ranges: bytes\r\n");
        if (isPartial) {
            sb.Append("Content-Range: bytes ").Append(start).Append('-').Append(end).Append('/').Append(fileLen).Append("\r\n");
        }
        sb.Append("ETag: ").Append(etag).Append("\r\n");
        sb.Append("Last-Modified: ").Append(lastMod).Append("\r\n");
        sb.Append("Cache-Control: ").Append(cacheControl).Append("\r\n");
        sb.Append("Connection: close\r\n\r\n");

        byte[] hdrBytes = Encoding.ASCII.GetBytes(sb.ToString());
        respStream.Write(hdrBytes, 0, hdrBytes.Length);
        if (isHead || contentLen <= 0) return;

        using (var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536)) {
            if (isPartial && start > 0) fs.Seek(start, SeekOrigin.Begin);
            byte[] buf = new byte[65536];
            long remaining = contentLen;
            while (remaining > 0) {
                int toRead = remaining > buf.Length ? buf.Length : (int)remaining;
                int read = fs.Read(buf, 0, toRead);
                if (read <= 0) break;
                respStream.Write(buf, 0, read);
                remaining -= read;
            }
        }
    }

    private static void WriteError(Stream respStream, int code, string reason, string msg, string extraHeaders, bool headOnly) {
        byte[] body = Encoding.UTF8.GetBytes(msg);
        string header = "HTTP/1.1 " + code + " " + reason + "\r\n" +
            "Content-Type: text/plain; charset=utf-8\r\n" +
            "Content-Length: " + body.Length + "\r\n" +
            (extraHeaders ?? "") +
            "Connection: close\r\n\r\n";
        byte[] h = Encoding.ASCII.GetBytes(header);
        respStream.Write(h, 0, h.Length);
        if (!headOnly && body.Length > 0) respStream.Write(body, 0, body.Length);
    }
}
"@

Add-Type -TypeDefinition $Code

$srv = New-Object RuinaStaticServer($Root, $Port)
$srv.Bind()

Write-Host ""
Write-Host "============================================================" -ForegroundColor Yellow
Write-Host "  《废都物语》高清重制版服务已启动！" -ForegroundColor Green
Write-Host "  游戏地址：$Url" -ForegroundColor Cyan
Write-Host "  游玩期间请不要关闭本窗口（可最小化），玩完后直接关闭即可。" -ForegroundColor White
Write-Host "============================================================" -ForegroundColor Yellow
Write-Host ""

if ($OpenBrowser) {
    $usedEdge = Open-RuinaBrowser -TargetUrl $Url
    if ($usedEdge) {
        [RuinaWindowGuard]::Start(760, 660)
    }
}

try {
    $srv.Start()
} finally {
    try { [RuinaWindowGuard]::Stop() } catch {}
    try { $srv.Stop() } catch {}
}
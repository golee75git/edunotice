using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// ---------------------------------------------------------------------------
// 설정 (settings.json). approval-settings-host가 "minutes"/"enabled"만 읽으므로
// 두 키는 형식을 그대로 유지하고, 나머지 키는 뒤에 덧붙인다.
// ---------------------------------------------------------------------------
// GitHub 릴리스의 버전만 읽는다. 결재 건수는 보내지 않는다.
static class AppUpdate
{
    public const string Current = "1.0.7";
    public static string Latest = "";
    public static string Url = "https://github.com/golee75git/edunotice/releases/latest";
    public static string Status = "\uD655\uC778 \uC804";
    public static bool Newer;
    public static bool Busy;
    public static string SetupPath = "";

    public static int Compare(string left, string right)
    {
        string[] a = left.Split('.');
        string[] b = right.Split('.');
        int n = Math.Max(a.Length, b.Length);
        for (int i = 0; i < n; i++)
        {
            int x = 0, y = 0;
            if (i < a.Length) int.TryParse(a[i], out x);
            if (i < b.Length) int.TryParse(b[i], out y);
            if (x != y) return x > y ? 1 : -1;
        }
        return 0;
    }

    public static void Check(Action done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(
                    "https://api.github.com/repos/golee75git/edunotice/releases/latest");
                req.UserAgent = "ApprovalNotify";
                req.Timeout = 8000;
                string json;
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (StreamReader reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                    json = reader.ReadToEnd();
                Match tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([0-9.]+)\"");
                Match exe = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"(https:[^\"]+\\.exe)\"");
                if (tag.Success)
                {
                    Latest = tag.Groups[1].Value;
                    Newer = Compare(Latest, Current) > 0;
                    if (exe.Success) Url = exe.Groups[1].Value.Replace("\\/", "/");
                    if (!Busy) Status = Newer ? "\uC0C8 \uBC84\uC804 " + Latest : "\uCD5C\uC2E0 " + Current;
                }
                else if (!Busy) Status = "\uD655\uC778\uD558\uC9C0 \uBABB\uD568";
            }
            catch
            {
                if (!Busy)
                {
                    Newer = false;
                    Status = "\uD655\uC778\uD558\uC9C0 \uBABB\uD568";
                }
            }
            if (done != null) done();
        });
    }

    public static bool Allowed(string url)
    {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps) return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;
        string path = uri.AbsolutePath;
        return path.StartsWith("/golee75git/edunotice/releases/download/", StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    public static void Fetch(Action done)
    {
        if (Busy)
        {
            if (done != null) done();
            return;
        }
        Busy = true;
        SetupPath = "";
        Status = "\uBC1B\uB294 \uC911";
        ThreadPool.QueueUserWorkItem(delegate
        {
            string part = "";
            try
            {
                if (!Newer || !Allowed(Url)) throw new InvalidOperationException();
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ApprovalNotify");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "ApprovalNotifySetup-" + Latest + ".exe");
                part = path + ".part";
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Url);
                req.UserAgent = "ApprovalNotify";
                req.Timeout = 60000;
                req.ReadWriteTimeout = 60000;
                req.AllowAutoRedirect = true;
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (Stream input = res.GetResponseStream())
                using (FileStream output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[8192];
                    int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0) output.Write(buf, 0, n);
                }
                FileInfo info = new FileInfo(part);
                if (!info.Exists || info.Length < 64) throw new InvalidOperationException();
                using (FileStream check = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (check.ReadByte() != 'M' || check.ReadByte() != 'Z') throw new InvalidOperationException();
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(part, path);
                part = "";
                SetupPath = path;
                Status = "\uC124\uCE58 \uCC3D";
            }
            catch
            {
                SetupPath = "";
                Status = "\uBC1B\uC9C0 \uBABB\uD568";
                try { if (part.Length > 0 && File.Exists(part)) File.Delete(part); }
                catch { }
            }
            Busy = false;
            if (done != null) done();
        });
    }
}

static class Cfg
{
    public static int Skin = 0;        // 0 기본, 1 한지, 2 청자, 3 오로라, 4 시그널, 5 칠판
    public static int Minutes = 3;     // 3, 5, 10
    public static int Duration = 30;   // 10, 30, 60, 0(계속)
    public static string Pos = "br";   // br 오른쪽 아래, tr 오른쪽 위
    public static bool Stamp = true;   // 제목 옆 갱신 시각
    public static bool Zero = true;    // 0건이어도 자동 알림 표시

    static string FilePath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ApprovalNotify",
            "settings.json");
    }

    static int Int(string text, string key, int fallback)
    {
        Match m = Regex.Match(text, "\"" + key + "\"\\s*:\\s*(\\d+)");
        int v;
        if (m.Success && int.TryParse(m.Groups[1].Value, out v)) return v;
        return fallback;
    }

    public static void Load()
    {
        try
        {
            string path = FilePath();
            if (!File.Exists(path)) return;
            string text = File.ReadAllText(path, Encoding.UTF8).Replace(" ", "");
            int m = Int(text, "minutes", 3);
            Minutes = (m == 5 || m == 10) ? m : 3;
            int s = Int(text, "skin", 0);
            Skin = (s >= 0 && s <= 5) ? s : 0;
            int d = Int(text, "duration", 30);
            Duration = (d == 10 || d == 30 || d == 60 || d == 0) ? d : 30;
            Pos = text.IndexOf("\"position\":\"tr\"", StringComparison.Ordinal) >= 0 ? "tr" : "br";
            Stamp = text.IndexOf("\"stamp\":false", StringComparison.Ordinal) < 0;
            Zero = text.IndexOf("\"zero\":false", StringComparison.Ordinal) < 0;
        }
        catch
        {
        }
    }

    public static void Save(bool enabled)
    {
        try
        {
            string path = FilePath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string json = "{\"minutes\":" + Minutes +
                ",\"enabled\":" + (enabled ? "true" : "false") +
                ",\"skin\":" + Skin +
                ",\"duration\":" + Duration +
                ",\"position\":\"" + Pos + "\"" +
                ",\"stamp\":" + (Stamp ? "true" : "false") +
                ",\"zero\":" + (Zero ? "true" : "false") + "}";
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }
        catch
        {
        }
    }
}

// ---------------------------------------------------------------------------
// 스킨별 공통 색 (설정 화면, 버튼, 트레이 메뉴 제목)
// ---------------------------------------------------------------------------
sealed class Pal
{
    public Color Fg, Muted, Accent, OnAccent, Chip, Line, MenuBg, MenuFg;
    public int R, Pad, Top, Radius, GearX, CloseX, BtnY, SwW, SwGap;

    public static Color H(string hex) { return H(hex, 255); }

    public static Color H(string hex, int alpha)
    {
        int v = Convert.ToInt32(hex.TrimStart('#'), 16);
        return Color.FromArgb(alpha, (v >> 16) & 255, (v >> 8) & 255, v & 255);
    }

    static Pal[] all;

    public static Pal Get(int skin)
    {
        if (all == null) all = Build();
        return all[(skin >= 0 && skin < all.Length) ? skin : 0];
    }

    static Pal Make(string fg, Color muted, string accent, string on, Color chip, Color line, int r,
        int pad, int top, int radius, int gearX, int closeX, int btnY, int swW, int swGap, Color menuBg, Color menuFg)
    {
        Pal p = new Pal();
        p.Fg = H(fg); p.Muted = muted; p.Accent = H(accent); p.OnAccent = H(on); p.Chip = chip; p.Line = line;
        p.R = r; p.Pad = pad; p.Top = top; p.Radius = radius;
        p.GearX = gearX; p.CloseX = closeX; p.BtnY = btnY; p.SwW = swW; p.SwGap = swGap;
        p.MenuBg = menuBg; p.MenuFg = menuFg;
        return p;
    }

    static Pal[] Build()
    {
        return new Pal[]
        {
            Make("F4F1EA", H("8E98AD"), "E8A030", "121C30", H("1C2840"), Color.FromArgb(20, 255, 255, 255), 6,
                22, 12, 8, 276, 304, 8, 44, 5, H("121C30"), Color.White),
            Make("2A2520", H("7B6D5A"), "B8322A", "FFF8EE", Color.FromArgb(20, 90, 70, 40), Color.FromArgb(46, 90, 70, 40), 4,
                16, 12, 6, 276, 304, 6, 47, 6, H("F1E8D6"), H("B8322A")),
            Make("17392F", H("4E7A6C"), "2F6B5A", "EEF6F1", Color.FromArgb(115, 255, 255, 255), Color.FromArgb(46, 30, 70, 60), 11,
                22, 16, 18, 272, 300, 11, 44, 5, H("C6D9CE"), H("17392F")),
            Make("EEF0FF", Color.FromArgb(153, 238, 240, 255), "8B72FF", "FFFFFF", Color.FromArgb(20, 255, 255, 255), Color.FromArgb(26, 255, 255, 255), 11,
                16, 12, 16, 276, 304, 8, 47, 6, H("1A1533"), H("EEF0FF")),
            Make("111111", H("666666"), "111111", "FFFFFF", H("ECECE6"), H("DADAD4"), 2,
                16, 12, 4, 280, 308, 3, 47, 6, H("111111"), Color.White),
            Make("F2F4EC", Color.FromArgb(158, 242, 244, 236), "F7E9A8", "2E4B3B", Color.FromArgb(20, 255, 255, 255), Color.FromArgb(31, 255, 255, 255), 4,
                20, 14, 6, 272, 300, 10, 44, 5, H("2E4B3B"), H("F7E9A8")),
        };
    }
}

// ---------------------------------------------------------------------------
// 글꼴과 그리기 도우미
// ---------------------------------------------------------------------------
static class Gfx
{
    public const string MG = "Malgun Gothic";
    public const string BAT = "Batang|Malgun Gothic";
    public const string SEG = "Segoe UI|Malgun Gothic";
    public const string SEMI = "Segoe UI Semibold|Segoe UI|Malgun Gothic";
    public const string BAHN = "Bahnschrift SemiBold|Bahnschrift|Segoe UI Semibold|Malgun Gothic";
    public const string BAHNR = "Bahnschrift|Segoe UI|Malgun Gothic";
    public const string PRINT = "Segoe Print|Segoe UI|Malgun Gothic";

    static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
    static readonly Dictionary<string, bool> families = new Dictionary<string, bool>();
    public static readonly StringFormat TF;
    public static readonly StringFormat Center;
    public static readonly bool Mdl2;

    static Gfx()
    {
        TF = (StringFormat)StringFormat.GenericTypographic.Clone();
        TF.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
        Center = (StringFormat)StringFormat.GenericTypographic.Clone();
        Center.FormatFlags |= StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
        Center.Alignment = StringAlignment.Center;
        Center.LineAlignment = StringAlignment.Center;
        Mdl2 = Has("Segoe MDL2 Assets");
    }

    static bool Has(string name)
    {
        bool ok;
        if (families.TryGetValue(name, out ok)) return ok;
        try
        {
            using (FontFamily f = new FontFamily(name)) ok = true;
        }
        catch
        {
            ok = false;
        }
        families[name] = ok;
        return ok;
    }

    public static Font F(string names, float px) { return F(names, px, FontStyle.Regular); }

    public static Font F(string names, float px, FontStyle style)
    {
        string key = names + "|" + px + "|" + (int)style;
        Font font;
        if (fonts.TryGetValue(key, out font)) return font;
        foreach (string name in names.Split('|'))
        {
            if (!Has(name)) continue;
            try
            {
                font = new Font(name, px, style, GraphicsUnit.Pixel);
                break;
            }
            catch
            {
            }
        }
        if (font == null) font = new Font(FontFamily.GenericSansSerif, px, style, GraphicsUnit.Pixel);
        fonts[key] = font;
        return font;
    }

    static float Ascent(Font f)
    {
        FontFamily ff = f.FontFamily;
        return f.Size * ff.GetCellAscent(f.Style) / ff.GetEmHeight(f.Style);
    }

    public static float W(Graphics g, string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        return g.MeasureString(s, f, PointF.Empty, TF).Width;
    }

    // 기준선(baseline) 위치에 그린다. 끝 x를 돌려준다.
    public static float Text(Graphics g, string s, Font f, Brush b, float x, float baseline)
    {
        g.DrawString(s, f, b, x, baseline - Ascent(f), TF);
        return x + W(g, s, f);
    }

    public static float Text(Graphics g, string s, Font f, Color c, float x, float baseline)
    {
        using (SolidBrush b = new SolidBrush(c)) return Text(g, s, f, b, x, baseline);
    }

    // 세로 가운데(cy)에 맞춰 그린다.
    public static float Mid(Graphics g, string s, Font f, Color c, float x, float cy)
    {
        return Text(g, s, f, c, x, cy + f.Size * 0.37f);
    }

    static bool IsHangul(char c)
    {
        return (c >= '\uAC00' && c <= '\uD7A3') || (c >= '\u3131' && c <= '\u318E');
    }

    // 한글은 한글 글꼴, 숫자·영문은 latin 글꼴로 나눠 그린다(손글씨 글꼴에 한글이 없어서).
    public static float Runs(Graphics g, string s, Font latin, Font hangul, Color c, float x, float baseline, bool draw)
    {
        int i = 0;
        while (i < s.Length)
        {
            bool h = IsHangul(s[i]);
            int j = i;
            while (j < s.Length && IsHangul(s[j]) == h) j++;
            string part = s.Substring(i, j - i);
            Font f = h ? hangul : latin;
            if (draw) x = Text(g, part, f, c, x, baseline);
            else x += W(g, part, f);
            i = j;
        }
        return x;
    }

    public static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        GraphicsPath path = new GraphicsPath();
        r = Math.Min(r, Math.Min(w, h) / 2f);
        if (r <= 0.1f)
        {
            path.AddRectangle(new RectangleF(x, y, w, h));
            return path;
        }
        float d = r * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static GraphicsPath Round(RectangleF r, float radius) { return Round(r.X, r.Y, r.Width, r.Height, radius); }

    // 모서리마다 반지름이 다른 사각형 (왼쪽 위, 오른쪽 위, 오른쪽 아래, 왼쪽 아래)
    public static GraphicsPath Corners(float x, float y, float w, float h, float tl, float tr, float br, float bl)
    {
        GraphicsPath path = new GraphicsPath();
        if (tl > 0) path.AddArc(x, y, tl * 2, tl * 2, 180, 90); else path.AddLine(x, y, x, y);
        if (tr > 0) path.AddArc(x + w - tr * 2, y, tr * 2, tr * 2, 270, 90); else path.AddLine(x + w, y, x + w, y);
        if (br > 0) path.AddArc(x + w - br * 2, y + h - br * 2, br * 2, br * 2, 0, 90); else path.AddLine(x + w, y + h, x + w, y + h);
        if (bl > 0) path.AddArc(x, y + h - bl * 2, bl * 2, bl * 2, 90, 90); else path.AddLine(x, y + h, x, y + h);
        path.CloseFigure();
        return path;
    }

    public static void FillCorners(Graphics g, Color c, float x, float y, float w, float h, float tl, float tr, float br, float bl)
    {
        using (SolidBrush b = new SolidBrush(c))
        using (GraphicsPath p = Corners(x, y, w, h, tl, tr, br, bl)) g.FillPath(b, p);
    }

    // 글자 사이를 벌려 그린다. 끝 x를 돌려준다.
    // 첫 낱말(첫 빈칸 앞)만 벌리고, 그 뒤(버전 표시 등)는 그대로 그린다.
    public static float Spaced(Graphics g, string s, Font f, Brush b, float x, float cy, float gap, bool draw)
    {
        int cut = s.IndexOf(' ');
        string head = cut < 0 ? s : s.Substring(0, cut);
        string rest = cut < 0 ? "" : s.Substring(cut);
        for (int i = 0; i < head.Length; i++)
        {
            string t = head[i].ToString();
            if (draw) Text(g, t, f, b, x, cy + f.Size * 0.37f);
            x += W(g, t, f) + (i < head.Length - 1 ? gap : 0);
        }
        if (rest.Length > 0)
        {
            if (draw) Text(g, rest, f, b, x, cy + f.Size * 0.37f);
            x += W(g, rest, f);
        }
        return x;
    }

    public static void Fill(Graphics g, Color c, RectangleF r, float radius)
    {
        using (SolidBrush b = new SolidBrush(c))
        using (GraphicsPath p = Round(r, radius)) g.FillPath(b, p);
    }

    public static void Fill(Graphics g, Brush b, RectangleF r, float radius)
    {
        using (GraphicsPath p = Round(r, radius)) g.FillPath(b, p);
    }

    public static void Rect(Graphics g, Color c, float x, float y, float w, float h)
    {
        using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h);
    }

    public static void Stroke(Graphics g, Color c, float width, RectangleF r, float radius)
    {
        using (Pen pen = new Pen(c, width))
        using (GraphicsPath p = Round(r, radius)) g.DrawPath(pen, p);
    }

    public static void Glow(Graphics g, float cx, float cy, float rx, float ry, Color c)
    {
        using (GraphicsPath p = new GraphicsPath())
        {
            p.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
            using (PathGradientBrush b = new PathGradientBrush(p))
            {
                b.CenterColor = c;
                b.SurroundColors = new Color[] { Color.FromArgb(0, c) };
                g.FillPath(b, p);
            }
        }
    }
}

// ---------------------------------------------------------------------------
// 알림창: 픽셀 단위 투명 창(UpdateLayeredWindow)에 직접 그린다.
// ---------------------------------------------------------------------------
sealed class Toast : Form
{
    const int CW = 340;
    const int HMain = 168;
    const int HSet = 322;
    const int M = 18;             // 그림자 여백
    const string EduUrl = "https://klef.gwe.go.kr/keris_ui/main.do";
    const string NeisUrl = "https://gwe.eduptl.kr/bpm_man_mn00_001.do";

    struct Hit
    {
        public Rectangle R;
        public string Id;
    }

    readonly int a, p, n;
    readonly string stamp;
    readonly List<Hit> hits = new List<Hit>();
    readonly Stopwatch life = new Stopwatch();
    readonly Stopwatch anim = new Stopwatch();
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
    bool setting;
    readonly bool notice;
    int hoverIndex = -1;
    Point mouse = new Point(-1000, -1000);
    int alpha;
    int slide = 10;
    long lastLifePaint;
    int H { get { return setting ? HSet : (notice ? HMain + 26 : HMain); } }

    public void OpenSettings()
    {
        setting = true;
        life.Stop();
        if (!AppUpdate.Busy && (AppUpdate.Status == "\uC124\uCE58 \uCC3D" || AppUpdate.Status == "\uBC1B\uB294 \uC911"))
            AppUpdate.Status = AppUpdate.Newer ? "\uC0C8 \uBC84\uC804 " + AppUpdate.Latest : "\uCD5C\uC2E0 " + AppUpdate.Current;
        Render();
        AppUpdate.Check(RefreshAfterUpdate);
    }

    public void RefreshAfterUpdate()
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(RefreshAfterUpdate));
            return;
        }
        Render();
    }

    public void AfterSetupDownload()
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(AfterSetupDownload));
            return;
        }
        Render();
        if (string.IsNullOrEmpty(AppUpdate.SetupPath)) return;
        try
        {
            ProcessStartInfo start = new ProcessStartInfo(AppUpdate.SetupPath);
            start.UseShellExecute = true;
            Process setup = Process.Start(start);
            if (setup == null) return;
            setup.EnableRaisingEvents = true;
            setup.Exited += delegate
            {
                AppUpdate.SetupPath = "";
                AppUpdate.Check(RefreshAfterUpdate);
            };
        }
        catch
        {
            AppUpdate.Status = "\uBC1B\uC9C0 \uBABB\uD568";
            Render();
        }
    }

    public Toast(int approval, int progress, int neis, bool notice)
    {
        a = approval;
        p = progress;
        n = neis;
        this.notice = notice;
        stamp = DateTime.Now.ToString("HH:mm") + " \uAC31\uC2E0";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Location = new Point(-3000, -3000);
        Size = new Size(10, 10);
        tick.Interval = 30;
        tick.Tick += delegate { OnTick(); };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x00080000;   // WS_EX_LAYERED
            cp.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW
            cp.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
            cp.ExStyle |= 0x00000008;   // WS_EX_TOPMOST
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        anim.Start();
        life.Start();
        Render();
        tick.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        tick.Stop();
        tick.Dispose();
        base.OnFormClosed(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    void OnTick()
    {
        bool dirty = false;
        if (alpha < 255)
        {
            double t = anim.ElapsedMilliseconds / 220.0;
            if (t >= 1)
            {
                alpha = 255;
                slide = 0;
            }
            else
            {
                double ease = 1 - Math.Pow(1 - t, 3);
                alpha = (int)(255 * ease);
                slide = (int)Math.Round(10 * (1 - ease));
            }
            dirty = true;
        }
        if (!setting && Cfg.Duration > 0)
        {
            long remain = Cfg.Duration * 1000L - life.ElapsedMilliseconds;
            if (remain <= 0)
            {
                Close();
                return;
            }
            if (life.ElapsedMilliseconds - lastLifePaint >= 100) dirty = true;
        }
        if (dirty) Render();
    }

    // ----- 마우스 -----
    int HitAt(Point pt)
    {
        for (int i = hits.Count - 1; i >= 0; i--)
            if (hits[i].R.Contains(pt)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        mouse = new Point(e.X - M, e.Y - M);
        int h = HitAt(mouse);
        if (h == hoverIndex) return;
        hoverIndex = h;
        Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        Render();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        mouse = new Point(-1000, -1000);
        if (hoverIndex == -1) return;
        hoverIndex = -1;
        Render();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int h = HitAt(new Point(e.X - M, e.Y - M));
        if (h >= 0) Do(hits[h].Id);
    }

    void Do(string id)
    {
        if (id == "close") { Close(); return; }
        if (id == "edu") { Open(EduUrl); return; }
        if (id == "neis") { Open(NeisUrl); return; }
        if (id == "gear" || id == "back")
        {
            setting = id == "gear" ? !setting : false;
            if (setting) life.Stop();
            else life.Restart();
            lastLifePaint = 0;
        }
        else if (id.StartsWith("skin:"))
        {
            Cfg.Skin = int.Parse(id.Substring(5));
            Program.SkinChanged();
        }
        else if (id.StartsWith("dur:")) Cfg.Duration = int.Parse(id.Substring(4));
        else if (id.StartsWith("min:"))
        {
            Cfg.Minutes = int.Parse(id.Substring(4));
            Program.MinutesChanged();
        }
        else if (id.StartsWith("pos:")) Cfg.Pos = id.Substring(4);
        else if (id == "stamp") Cfg.Stamp = !Cfg.Stamp;
        else if (id == "zero") Cfg.Zero = !Cfg.Zero;
        else if (id == "update")
        {
            if (AppUpdate.Busy) return;
            if (AppUpdate.Newer)
            {
                hoverIndex = -1;
                Render();
                AppUpdate.Fetch(AfterSetupDownload);
                return;
            }
            AppUpdate.Status = "\uD655\uC778 \uC911";
            hoverIndex = -1;
            Render();
            AppUpdate.Check(RefreshAfterUpdate);
            return;
        }
        else if (id == "notice")
        {
            if (!AppUpdate.Busy) AppUpdate.Fetch(AfterSetupDownload);
            return;
        }
        Cfg.Save(true);
        hoverIndex = -1;
        Render();
        hoverIndex = HitAt(mouse);
    }

    static void Open(string url)
    {
        try
        {
            Process.Start(url);
        }
        catch
        {
        }
    }

    // ----- 그리기 -----
    bool Hot(RectangleF r) { return r.Contains(mouse); }

    void AddHit(RectangleF r, string id)
    {
        Hit h = new Hit();
        h.R = Rectangle.Round(r);
        h.Id = id;
        hits.Add(h);
    }

    static void Setup(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.CompositingQuality = CompositingQuality.HighQuality;
    }

    void Render()
    {
        if (IsDisposed) return;
        int h = H;
        using (Bitmap frame = Compose())
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int x = area.Right - 16 - CW - M;
            int y = Cfg.Pos == "tr" ? area.Top + 16 - M - slide : area.Bottom - 16 - h - M + slide;
            Native.Push(this, frame, x, y, alpha);
        }
    }

    Bitmap Compose()
    {
        int h = H;
        Pal pal = Pal.Get(Cfg.Skin);
        hits.Clear();
        lastLifePaint = life.ElapsedMilliseconds;
        Bitmap frame = new Bitmap(CW + M * 2, h + M * 2, PixelFormat.Format32bppArgb);
        using (Bitmap card = new Bitmap(CW, h, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(card))
            {
                Setup(g);
                DrawCard(g, h, pal);
            }
            using (Graphics g = Graphics.FromImage(frame))
            {
                Setup(g);
                for (int k = 10; k >= 1; k--)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(7, 0, 0, 0)))
                    using (GraphicsPath s = Gfx.Round(M - k, M - k + 4, CW + k * 2, h + k * 2, pal.Radius + k))
                        g.FillPath(b, s);
                }
                using (TextureBrush tb = new TextureBrush(card))
                using (GraphicsPath shape = Gfx.Round(M, M, CW, h, pal.Radius))
                {
                    tb.TranslateTransform(M, M);
                    g.FillPath(tb, shape);
                }
            }
        }
        return frame;
    }

    // 개발용: 모든 스킨을 PNG로 저장한다 (ApprovalNotifyTray.exe --render 폴더).
    public static void Snapshot(string dir)
    {
        Directory.CreateDirectory(dir);
        int keep = Cfg.Skin;
        for (int s = 0; s < 6; s++)
        {
            Cfg.Skin = s;
            for (int v = 0; v < 2; v++)
            {
                Toast t = new Toast(3, 12, 5, false);
                t.setting = v == 1;
                t.life.Start();
                Thread.Sleep(5);
                using (Bitmap b = t.Compose())
                    b.Save(Path.Combine(dir, "skin" + s + (v == 1 ? "-settings" : "") + ".png"), ImageFormat.Png);
                t.Dispose();
            }
            Toast z = new Toast(0, 0, 0, false);
            using (Bitmap b = z.Compose()) b.Save(Path.Combine(dir, "skin" + s + "-zero.png"), ImageFormat.Png);
            z.Dispose();
        }
        Cfg.Skin = keep;
    }

    void DrawCard(Graphics g, int h, Pal pal)
    {
        int skin = Cfg.Skin;
        switch (skin)
        {
            case 1: Bg1(g, h); break;
            case 2: Bg2(g, h); break;
            case 3: Bg3(g, h); break;
            case 4: Bg4(g, h); break;
            case 5: Bg5(g, h); break;
            default: Bg0(g, h); break;
        }
        if (setting) DrawSettings(g, pal);
        else
        {
            switch (skin)
            {
                case 1: Main1(g, pal); break;
                case 2: Main2(g, pal); break;
                case 3: Main3(g, pal); break;
                case 4: Main4(g, pal, h); break;
                case 5: Main5(g, pal); break;
                default: Main0(g, pal); break;
            }
        }
        if (skin == 5) Tray5(g, h);
        if (!setting && notice) DrawNotice(g, h, pal);
        if (!setting && Cfg.Duration > 0) LifeBar(g, h, pal);
        Buttons(g, pal);
    }

    void LifeBar(Graphics g, int h, Pal pal)
    {
        float ratio = 1f - life.ElapsedMilliseconds / (Cfg.Duration * 1000f);
        if (ratio < 0) ratio = 0;
        switch (Cfg.Skin)
        {
            case 2: Gfx.Rect(g, Color.FromArgb(200, pal.Accent), 20, h - 9, (CW - 40) * ratio, 2); break;
            case 3:
                if (ratio > 0.01f)
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, h - 2, CW, 2), Pal.H("7C5CFF"), Pal.H("22C7B5"), 0f))
                        g.FillRectangle(b, 0, h - 2, CW * ratio, 2);
                break;
            case 4: Gfx.Rect(g, Pal.H("E5321F"), 0, h - 3, CW * ratio, 3); break;
            case 5: Gfx.Rect(g, Color.FromArgb(200, pal.Accent), 8, h - 20, (CW - 16) * ratio, 2); break;
            default: Gfx.Rect(g, Color.FromArgb(204, pal.Accent), 0, h - 2, CW * ratio, 2); break;
        }
    }

    void Buttons(Graphics g, Pal pal)
    {
        int skin = Cfg.Skin;
        float by = (!setting && skin == 2) ? 8 : pal.BtnY;
        RectangleF gr = new RectangleF(pal.GearX, by, 28, 28);
        RectangleF cr = new RectangleF(pal.CloseX, by, 28, 28);
        bool gh = Hot(gr), ch = Hot(cr);
        // 청자·시그널은 알림 화면에서 제목 띠가 어두우므로 버튼을 밝게 그린다.
        bool band = !setting && (skin == 2 || skin == 4);
        Color idle = band ? (skin == 2 ? Color.FromArgb(217, 241, 248, 243) : Pal.H("FAFAF7")) : (skin == 4 ? pal.Fg : (skin == 1 ? Pal.H("6B5D4B") : pal.Muted));
        Color hoverFg = band ? Color.White : pal.Fg;
        Color chip = band ? Color.FromArgb(38, 255, 255, 255) : pal.Chip;
        if (gh || setting) Gfx.Fill(g, chip, gr, 6);
        if (ch) Gfx.Fill(g, chip, cr, 6);
        Color gc = setting ? (skin == 3 ? Pal.H("A898FF") : (skin == 4 ? Pal.H("E5321F") : pal.Accent)) : (gh ? hoverFg : idle);
        Color cc = ch ? hoverFg : idle;
        using (SolidBrush gb = new SolidBrush(gc))
        using (SolidBrush cb = new SolidBrush(cc))
        {
            if (Gfx.Mdl2)
            {
                g.DrawString("\uE713", Gfx.F("Segoe MDL2 Assets", 13), gb, new RectangleF(gr.X, gr.Y + 1, gr.Width, gr.Height), Gfx.Center);
                g.DrawString("\uE711", Gfx.F("Segoe MDL2 Assets", 10), cb, new RectangleF(cr.X, cr.Y + 1, cr.Width, cr.Height), Gfx.Center);
            }
            else
            {
                g.DrawString("\u2699", Gfx.F("Segoe UI Symbol", 14), gb, gr, Gfx.Center);
                g.DrawString("\u00D7", Gfx.F(Gfx.SEG, 16), cb, cr, Gfx.Center);
            }
        }
        AddHit(gr, "gear");
        AddHit(cr, "close");
    }

    void Stamp(Graphics g, Pal pal, float x, float cy)
    {
        if (Cfg.Stamp) Gfx.Mid(g, stamp, Gfx.F(Gfx.SEG, 10.5f), pal.Muted, x + 8, cy);
    }

    // ===== 0. 기본 =====
    static void Bg0(Graphics g, int h)
    {
        g.Clear(Pal.H("121C30"));
        Gfx.Rect(g, Pal.H("E8A030"), 0, 0, 6, h);
    }

    // 제목: 결재 서류철의 색인 탭처럼 내용 판에서 솟아오른다.
    // 내용: 서류 두 장으로 나누고 오른쪽 끝에 색인 꼬리표(에듀파인 호박색, 나이스 하늘색).
    void Main0(Graphics g, Pal pal)
    {
        Color gold = Pal.H("E8C48C"), amber = Pal.H("E8A030"), sky = Pal.H("7FB2E5");
        Font tf = Gfx.F(Gfx.MG, 11.5f, FontStyle.Bold);
        string title = "\uACB0\uC7AC\uC54C\uB9BC 1.0.7";
        float tw = 12 + 6 + 7 + Gfx.W(g, title, tf) + 14;
        Gfx.FillCorners(g, Pal.H("1C2840"), 18, 8, tw, 27, 9, 9, 0, 0);
        using (SolidBrush halo = new SolidBrush(Color.FromArgb(46, 232, 160, 48))) g.FillEllipse(halo, 27, 18, 12, 12);
        using (SolidBrush dot = new SolidBrush(amber)) g.FillEllipse(dot, 30, 21, 6, 6);
        Gfx.Mid(g, title, tf, gold, 43, 24);
        if (Cfg.Stamp) Gfx.Mid(g, stamp, Gfx.F(Gfx.SEG, 10.5f), pal.Muted, 18 + tw + 10, 22);

        Sheet0(g, new RectangleF(18, 34, 304, 56), "edu", "K-\uC5D0\uB4C0\uD30C\uC778",
            "\uACB0\uC7AC(\uAE34\uAE09) " + a + "\uAC74  \u00B7  \uC9C4\uD589 " + p + "\uAC74", true, gold, amber);
        Sheet0(g, new RectangleF(18, 94, 304, 56), "neis", "\uB098\uC774\uC2A4", n + "\uAC74", false, Pal.H("A9CBEE"), sky);
    }

    void Sheet0(Graphics g, RectangleF r, string id, string name, string detail, bool first, Color nameColor, Color tag)
    {
        Color fill = Hot(r) ? Pal.H("26365A") : (first ? Pal.H("1C2840") : Pal.H("223150"));
        Gfx.FillCorners(g, fill, r.X, r.Y, r.Width, r.Height, first ? 0 : 9, 9, 9, 9);
        Gfx.FillCorners(g, tag, r.Right, r.Y + 12, 7, 24, 0, 5, 5, 0);
        Gfx.Mid(g, name, Gfx.F(Gfx.MG, 11), nameColor, r.X + 12, r.Y + 17);
        Gfx.Mid(g, detail, Gfx.F(Gfx.MG, 14), Pal.H("F4F1EA"), r.X + 12, r.Y + 38);
        AddHit(r, id);
    }

    // ===== 1. 한지 · 인장 =====
    static void Bg1(Graphics g, int h)
    {
        Rectangle all = new Rectangle(0, 0, CW, h);
        using (LinearGradientBrush b = new LinearGradientBrush(all, Pal.H("F8F3E8"), Pal.H("EFE6D4"), 80f))
            g.FillRectangle(b, all);
        Random rnd = new Random(7);
        for (int i = 0; i < 260; i++)
        {
            float x = rnd.Next(CW), y = rnd.Next(h), s = 1 + (float)rnd.NextDouble() * 2.2f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(10 + rnd.Next(14), 150, 120, 80)))
                g.FillEllipse(b, x, y, s, s);
        }
        for (int i = 0; i < 18; i++)
        {
            float x = rnd.Next(CW), y = rnd.Next(h);
            using (Pen pen = new Pen(Color.FromArgb(12, 120, 95, 60), 0.8f))
                g.DrawBezier(pen, x, y, x + rnd.Next(-20, 20), y + rnd.Next(-8, 8),
                    x + rnd.Next(-30, 30), y + rnd.Next(-10, 10), x + rnd.Next(-40, 40), y + rnd.Next(-6, 6));
        }
        Gfx.Stroke(g, Color.FromArgb(46, 90, 70, 40), 1, new RectangleF(0.5f, 0.5f, CW - 1, h - 1), 6);
    }

    // 제목: 옛 책 테두리의 문무선(굵은 선·가는 선 한 쌍)으로 가르고, 제목 앞에 작은 붉은 낙관.
    // 내용: 괘선 서식처럼 이름칸을 옅게 물들이고 붉은 세로 괘선, 두 줄 사이 괘선 가운데 꽃매듭.
    void Main1(Graphics g, Pal pal)
    {
        Color rule = Pal.H("8C3B2F");
        RectangleF band = new RectangleF(0, 0, CW, 40);
        using (LinearGradientBrush b = new LinearGradientBrush(band, Color.FromArgb(23, 120, 90, 50), Color.FromArgb(10, 120, 90, 50), 90f))
            g.FillRectangle(b, band);
        Gfx.Rect(g, rule, 0, 40, CW, 2);
        Gfx.Rect(g, Color.FromArgb(178, rule), 0, 46, CW, 1);

        GraphicsState st = g.Save();
        g.TranslateTransform(25, 20);
        g.RotateTransform(-4);
        Gfx.Fill(g, Pal.H("B8322A"), new RectangleF(-9, -9, 18, 18), 3);
        Gfx.Stroke(g, Color.FromArgb(89, 255, 240, 220), 1.5f, new RectangleF(-7.5f, -7.5f, 15, 15), 2);
        using (SolidBrush w = new SolidBrush(Pal.H("FFF6EA")))
            g.DrawString("\uACB0", Gfx.F(Gfx.BAT, 11, FontStyle.Bold), w, new RectangleF(-9, -8, 18, 18), Gfx.Center);
        g.Restore(st);
        float x = Gfx.Mid(g, "\uACB0 \uC7AC \uC54C \uB9BC 1.0.7", Gfx.F(Gfx.BAT, 12), Pal.H("3E3226"), 42, 20);
        if (Cfg.Stamp) Gfx.Mid(g, stamp, Gfx.F(Gfx.SEG, 10.5f), pal.Muted, x + 10, 20);

        RectangleF r1 = new RectangleF(14, 50, 312, 52), r2 = new RectangleF(14, 104, 312, 52);
        Row1(g, r1, "edu", "K-\uC5D0\uB4C0\uD30C\uC778", Color.FromArgb(18, 140, 59, 47), Pal.H("2A2520"));
        Row1(g, r2, "neis", "\uB098\uC774\uC2A4", Color.FromArgb(18, 70, 90, 120), Pal.H("34405A"));
        Gfx.Rect(g, Color.FromArgb(115, rule), 14, 104, 312, 1);
        GraphicsState ds = g.Save();
        g.TranslateTransform(114, 104.5f);
        g.RotateTransform(45);
        using (SolidBrush b = new SolidBrush(Pal.H("F5EEDF"))) g.FillRectangle(b, -3.5f, -3.5f, 7, 7);
        using (Pen pen = new Pen(rule, 1)) g.DrawRectangle(pen, -3.5f, -3.5f, 7, 7);
        g.Restore(ds);

        Font small = Gfx.F(Gfx.MG, 12);
        Color dim = Pal.H("6B5D4B"), ink = Pal.H("2A2520");
        Gfx.Mid(g, "\uAE34\uAE09 \uACB0\uC7AC", small, dim, 128, 67);
        float px = Gfx.Mid(g, "\uC9C4\uD589 ", small, dim, 128, 85);
        px = Gfx.Mid(g, p.ToString(), Gfx.F(Gfx.MG, 12, FontStyle.Bold), ink, px, 85);
        Gfx.Mid(g, "\uAC74", small, dim, px, 85);
        Seal(g, 298, 76, a, false, -7);
        Gfx.Mid(g, "\uACB0\uC7AC \uB300\uAE30", small, Pal.H("34405A"), 128, 130);
        Seal(g, 298, 130, n, true, 5);
    }

    void Row1(Graphics g, RectangleF r, string id, string name, Color cell, Color ink)
    {
        if (Hot(r)) Gfx.Fill(g, Color.FromArgb(15, 178, 58, 46), r, 0);
        Gfx.Rect(g, cell, r.X, r.Y, 100, r.Height);
        Gfx.Rect(g, Color.FromArgb(140, 140, 59, 47), r.X + 100, r.Y, 1, r.Height);
        Font nf = Gfx.F(Gfx.BAT, 15, FontStyle.Bold);
        Gfx.Mid(g, name, nf, ink, r.X + (100 - Gfx.W(g, name, nf)) / 2, r.Y + r.Height / 2);
        AddHit(r, id);
    }

    static void Seal(Graphics g, float cx, float cy, int value, bool round, float rot)
    {
        GraphicsState state = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(rot);
        bool on = value > 0;
        Color line = on ? Pal.H("B8322A") : Pal.H("C3B8A6");
        Color ink = on ? Pal.H("B8322A") : Pal.H("B0A48F");
        using (GraphicsPath outer = new GraphicsPath())
        using (GraphicsPath inner = new GraphicsPath())
        {
            if (round)
            {
                outer.AddEllipse(-20, -20, 40, 40);
                inner.AddEllipse(-16.5f, -16.5f, 33, 33);
            }
            else
            {
                outer.AddPath(Gfx.Round(-20, -20, 40, 40, 7), false);
                inner.AddPath(Gfx.Round(-16.5f, -16.5f, 33, 33, 5), false);
            }
            if (on)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(16, 184, 50, 42))) g.FillPath(b, outer);
                using (Pen pen = new Pen(Color.FromArgb(34, 184, 50, 42), 2)) g.DrawPath(pen, inner);
            }
            using (Pen pen = new Pen(line, 2.5f)) g.DrawPath(pen, outer);
        }
        string t = value.ToString();
        Font f = Gfx.F(Gfx.BAT, t.Length >= 4 ? 11 : (t.Length == 3 ? 13 : 17), FontStyle.Bold);
        using (SolidBrush b = new SolidBrush(ink))
            g.DrawString(t, f, b, new RectangleF(-20, -19, 40, 40), Gfx.Center);
        g.Restore(state);
    }

    // ===== 2. 청자 =====
    static void Bg2(Graphics g, int h)
    {
        Rectangle all = new Rectangle(0, 0, CW, h);
        using (LinearGradientBrush b = new LinearGradientBrush(all, Pal.H("E7F0EA"), Pal.H("B5CDBF"), 55f))
        {
            ColorBlend blend = new ColorBlend();
            blend.Colors = new Color[] { Pal.H("E7F0EA"), Pal.H("C6D9CE"), Pal.H("B5CDBF") };
            blend.Positions = new float[] { 0f, 0.7f, 1f };
            b.InterpolationColors = blend;
            g.FillRectangle(b, all);
        }
        Gfx.Glow(g, 60, 0, 200, 70, Color.FromArgb(70, 255, 255, 255));
        Gfx.Stroke(g, Color.FromArgb(56, 30, 70, 60), 1, new RectangleF(6.5f, 6.5f, CW - 13, h - 13), 13);
        Gfx.Stroke(g, Color.FromArgb(64, 255, 255, 255), 2, new RectangleF(9, 9, CW - 18, h - 18), 11);
        Gfx.Stroke(g, Color.FromArgb(30, 30, 70, 60), 1, new RectangleF(10.5f, 10.5f, CW - 21, h - 21), 10);
    }

    // 제목: 짙은 유약 띠에 제목, 그 아래 흰 흙을 박아 넣은 구슬 줄(연주문).
    // 내용: 오목한 유약 타일 두 장(에듀파인 비색, 나이스 분청 빛), 이름 앞 상감 원(◯ / ◎).
    void Main2(Graphics g, Pal pal)
    {
        RectangleF band = new RectangleF(7, 7, CW - 14, 30);
        using (GraphicsPath bp = Gfx.Corners(band.X, band.Y, band.Width, band.Height, 12, 12, 0, 0))
        using (LinearGradientBrush b = new LinearGradientBrush(band, Pal.H("5E8E7E"), Pal.H("4C7C6C"), 90f))
            g.FillPath(b, bp);
        Gfx.Rect(g, Color.FromArgb(64, 255, 255, 255), 19, 7, CW - 38, 1);
        using (SolidBrush ring = new SolidBrush(Color.FromArgb(89, 30, 70, 60)))
        using (SolidBrush pearl = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
        {
            int count = (int)((CW - 34) / 11f);
            float start = (CW - (count - 1) * 11f) / 2f;
            for (int i = 0; i < count; i++)
            {
                float cx = start + i * 11f;
                g.FillEllipse(ring, cx - 2.6f, 44 - 2.6f, 5.2f, 5.2f);
                g.FillEllipse(pearl, cx - 1.6f, 44 - 1.6f, 3.2f, 3.2f);
            }
        }
        Color light = Pal.H("F1F8F3");
        using (Pen pen = new Pen(light, 1.5f)) g.DrawEllipse(pen, 24, 17.5f, 9, 9);
        float x = Gfx.Mid(g, "\uACB0\uC7AC\uC54C\uB9BC 1.0.7", Gfx.F(Gfx.MG, 11.5f, FontStyle.Bold), light, 40, 22);
        if (Cfg.Stamp) Gfx.Mid(g, stamp, Gfx.F(Gfx.SEG, 10.5f), Color.FromArgb(178, 241, 248, 243), x + 8, 22);

        RectangleF r1 = new RectangleF(18, 50, 304, 48), r2 = new RectangleF(18, 104, 304, 48);
        Tile2(g, r1, Color.FromArgb(71, 255, 255, 255));
        Tile2(g, r2, Color.FromArgb(107, 205, 214, 222));
        Font nm = Gfx.F(Gfx.MG, 12.5f);
        Color jade = Pal.H("3F6B5E"), blue = Pal.H("4E6C80");
        using (Pen pen = new Pen(jade, 1.5f)) g.DrawEllipse(pen, 30, 69, 10, 10);
        Gfx.Mid(g, "K-\uC5D0\uB4C0\uD30C\uC778", nm, jade, 47, 74);
        Nums2(g, 310, 74, new int[] { a, p }, new string[] { "\uAE34\uAE09", "\uC9C4\uD589" }, new bool[] { a > 0, false }, Pal.H("17392F"));
        AddHit(r1, "edu");
        using (Pen pen = new Pen(blue, 1.5f)) g.DrawEllipse(pen, 30, 123, 10, 10);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(153, 255, 255, 255))) g.FillEllipse(b, 31.5f, 124.5f, 7, 7);
        using (SolidBrush b = new SolidBrush(blue)) g.FillEllipse(b, 33.2f, 126.2f, 3.6f, 3.6f);
        Gfx.Mid(g, "\uB098\uC774\uC2A4", nm, Pal.H("44627A"), 47, 128);
        Nums2(g, 310, 128, new int[] { n }, new string[] { "\uAC74" }, new bool[] { false }, Pal.H("24445C"));
        AddHit(r2, "neis");
    }

    void Tile2(Graphics g, RectangleF r, Color fill)
    {
        Gfx.Fill(g, Hot(r) ? Color.FromArgb(Math.Min(255, fill.A + 50), fill) : fill, r, 10);
        using (GraphicsPath path = Gfx.Round(r, 10))
        {
            Region keep = g.Clip;
            g.SetClip(path);
            using (Pen shade = new Pen(Color.FromArgb(46, 20, 60, 50), 2)) g.DrawPath(shade, path);
            Gfx.Rect(g, Color.FromArgb(128, 255, 255, 255), r.X + 10, r.Bottom - 1, r.Width - 20, 1);
            g.Clip = keep;
        }
    }

    static void Nums2(Graphics g, float right, float cy, int[] values, string[] labels, bool[] hot, Color ink)
    {
        Font nf = Gfx.F(Gfx.SEMI, 26), sf = Gfx.F(Gfx.MG, 11);
        float total = 0;
        for (int i = 0; i < values.Length; i++)
            total += Gfx.W(g, values[i].ToString(), nf) + 3 + Gfx.W(g, labels[i], sf) + (i > 0 ? 18 : 0);
        float x = right - total, baseline = cy + 9.5f;
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0) x += 18;
            x = Gfx.Text(g, values[i].ToString(), nf, hot[i] ? Pal.H("A1452F") : ink, x, baseline);
            x = Gfx.Text(g, labels[i], sf, Pal.H("4E7A6C"), x + 3, baseline);
        }
    }

    // ===== 3. 오로라 글래스 =====
    static void Bg3(Graphics g, int h)
    {
        g.Clear(Pal.H("0C0F1D"));
        Gfx.Glow(g, 34, 0, 220, 140, Color.FromArgb(115, 124, 92, 255));
        Gfx.Glow(g, CW, h, 180, 125, Color.FromArgb(85, 0, 212, 190));
        Gfx.Glow(g, 289, 17, 140, 100, Color.FromArgb(52, 255, 110, 150));
        Gfx.Stroke(g, Color.FromArgb(22, 255, 255, 255), 1, new RectangleF(0.5f, 0.5f, CW - 1, h - 1), 16);
    }

    // 제목: 더 밝은 유리 띠, 양끝이 사라지는 오로라 빛줄기가 경계선.
    // 내용: 왼쪽 끝에서 에듀파인은 보라, 나이스는 청록 빛이 번진다.
    void Main3(Graphics g, Pal pal)
    {
        RectangleF band = new RectangleF(0, 0, CW, 38);
        using (LinearGradientBrush b = new LinearGradientBrush(band, Color.FromArgb(23, 255, 255, 255), Color.FromArgb(8, 255, 255, 255), 90f))
            g.FillRectangle(b, band);
        AuroraLine(g, 37, 8, 22);
        AuroraLine(g, 37.5f, 3, 60);
        AuroraLine(g, 37.25f, 1.5f, 255);

        Gfx.Glow(g, 22, 19, 9, 9, Color.FromArgb(200, 124, 92, 255));
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(18, 15, 8, 8), Pal.H("7C5CFF"), Pal.H("22C7B5"), 45f))
            g.FillEllipse(b, 18, 15, 8, 8);
        Font tf = Gfx.F(Gfx.MG, 12, FontStyle.Bold);
        string title = "\uACB0\uC7AC\uC54C\uB9BC 1.0.7";
        float tw = Gfx.Spaced(g, title, tf, null, 0, 0, 3, false);
        float x;
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(33, 8, tw + 2, 24), Pal.H("C9BEFF"), Pal.H("8DF0E0"), 0f))
            x = Gfx.Spaced(g, title, tf, b, 34, 19, 3, true);
        if (Cfg.Stamp)
        {
            Font sf = Gfx.F(Gfx.SEG, 10.5f);
            RectangleF pill = new RectangleF(x + 9, 11, Gfx.W(g, stamp, sf) + 14, 17);
            Gfx.Fill(g, Color.FromArgb(20, 255, 255, 255), pill, 8.5f);
            Gfx.Mid(g, stamp, sf, Color.FromArgb(178, 238, 240, 255), pill.X + 7, 19.5f);
        }

        RectangleF r1 = new RectangleF(14, 48, 312, 52), r2 = new RectangleF(14, 104, 312, 52);
        Glass(g, r1, Color.FromArgb(124, 92, 255), Pal.H("B4A4FF"), Pal.H("7C5CFF"));
        Glass(g, r2, Color.FromArgb(34, 199, 181), Pal.H("8DF0E0"), Pal.H("22C7B5"));
        Font nm = Gfx.F(Gfx.MG, 12);
        Color dim = Color.FromArgb(191, 238, 240, 255);

        Gfx.Mid(g, "K-\uC5D0\uB4C0\uD30C\uC778", nm, dim, 28, 74);
        Font pf = Gfx.F(Gfx.MG, 12), pn = Gfx.F(Gfx.SEMI, 15);
        float pw = 10 + Gfx.W(g, "\uAE34\uAE09", pf) + 4 + Gfx.W(g, a.ToString(), pn) + 10;
        RectangleF pill2 = new RectangleF(112, 63, pw, 22);
        Color pt;
        if (a > 0)
        {
            for (int k = 5; k >= 1; k--)
                Gfx.Fill(g, Color.FromArgb(14, 255, 110, 138), RectangleF.Inflate(pill2, k, k), 11 + k);
            using (LinearGradientBrush b = new LinearGradientBrush(pill2, Pal.H("FF6E8A"), Pal.H("FF9A5C"), 0f))
                Gfx.Fill(g, b, pill2, 11);
            pt = Color.White;
        }
        else
        {
            Gfx.Fill(g, Color.FromArgb(20, 255, 255, 255), pill2, 11);
            pt = Pal.H("D9DCF5");
        }
        float px = Gfx.Mid(g, "\uAE34\uAE09", pf, pt, pill2.X + 10, 74);
        Gfx.Text(g, a.ToString(), pn, pt, px + 4, 74 + 5.5f);
        Big3(g, 312, 74, p, "\uC9C4\uD589", Pal.H("9F8BFF"), Pal.H("5BE7D2"));
        AddHit(r1, "edu");

        Gfx.Mid(g, "\uB098\uC774\uC2A4", nm, dim, 28, 130);
        Big3(g, 312, 130, n, "\uAC74", Pal.H("8DF0E0"), Pal.H("5BE7D2"));
        AddHit(r2, "neis");
    }

    // 양끝이 투명하게 사라지는 보라→청록 빛줄기
    static void AuroraLine(Graphics g, float cy, float height, int alpha)
    {
        RectangleF r = new RectangleF(14, cy - height / 2f, CW - 28, height);
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.Transparent, Color.Transparent, 0f))
        {
            ColorBlend blend = new ColorBlend();
            blend.Colors = new Color[] { Color.FromArgb(0, 159, 139, 255), Color.FromArgb(alpha, 159, 139, 255), Color.FromArgb(alpha, 91, 231, 210), Color.FromArgb(0, 91, 231, 210) };
            blend.Positions = new float[] { 0f, 0.25f, 0.7f, 1f };
            b.InterpolationColors = blend;
            if (height > 2) Gfx.Fill(g, b, r, height / 2f);
            else g.FillRectangle(b, r);
        }
    }

    void Glass(Graphics g, RectangleF r, Color tint, Color barTop, Color barBottom)
    {
        using (GraphicsPath path = Gfx.Round(r, 12))
        {
            Region keep = g.Clip;
            g.SetClip(path);
            Gfx.Rect(g, Color.FromArgb(Hot(r) ? 33 : 13, 255, 255, 255), r.X, r.Y, r.Width, r.Height);
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width * 0.45f + 2, r.Height), Color.FromArgb(41, tint), Color.FromArgb(0, tint), 0f))
                g.FillRectangle(b, r.X, r.Y, r.Width * 0.45f, r.Height);
            Gfx.Glow(g, r.X + 1, r.Y + r.Height / 2, 14, 22, Color.FromArgb(150, tint));
            RectangleF bar = new RectangleF(r.X, r.Y + 10, 3, r.Height - 20);
            using (GraphicsPath bp = Gfx.Corners(bar.X, bar.Y, bar.Width, bar.Height, 0, 1.5f, 1.5f, 0))
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(bar.X, bar.Y - 1, bar.Width, bar.Height + 2), barTop, barBottom, 90f))
                g.FillPath(b, bp);
            g.Clip = keep;
        }
        Gfx.Stroke(g, Color.FromArgb(26, 255, 255, 255), 1, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), 12);
    }

    static void Big3(Graphics g, float right, float cy, int value, string label, Color from, Color to)
    {
        Font nf = Gfx.F(Gfx.SEMI, 26), sf = Gfx.F(Gfx.MG, 11);
        string t = value.ToString();
        float nw = Gfx.W(g, t, nf), sw = Gfx.W(g, label, sf);
        float x = right - nw - 3 - sw, baseline = cy + 9.5f;
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(x - 1, cy - 16, nw + 2, 32), from, to, 0f))
            Gfx.Text(g, t, nf, b, x, baseline);
        Gfx.Text(g, label, sf, Color.FromArgb(153, 238, 240, 255), x + nw + 3, baseline);
    }

    // ===== 4. 시그널 =====
    static void Bg4(Graphics g, int h)
    {
        g.Clear(Pal.H("FAFAF7"));
        Gfx.Stroke(g, Color.FromArgb(24, 0, 0, 0), 1, new RectangleF(0.5f, 0.5f, CW - 1, h - 1), 4);
    }

    // 제목: 역전 전광판처럼 검은 띠에 흰 제목과 빨간 신호등, 아래 빨간 철도 줄무늬.
    // 내용: 노선도 묶음 괄호가 에듀파인 두 칸과 나이스 한 칸을 묶는다. 나이스 칸은 옅은 회색 바탕.
    void Main4(Graphics g, Pal pal, int h)
    {
        Color black = Pal.H("111111"), red = Pal.H("E5321F");
        Gfx.Rect(g, black, 0, 0, CW, 34);
        Gfx.Rect(g, black, 0, 34, CW, 4);
        Gfx.Rect(g, red, 0, 34, CW * 0.3f, 4);
        if (a > 0)
        {
            Gfx.Glow(g, 20.5f, 17.5f, 11, 11, Color.FromArgb(170, 229, 50, 31));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(64, 229, 50, 31))) g.FillEllipse(b, 13, 10, 15, 15);
        }
        using (SolidBrush b = new SolidBrush(a > 0 ? red : Pal.H("5A5A55"))) g.FillEllipse(b, 16, 13, 9, 9);
        float x;
        using (SolidBrush b = new SolidBrush(Pal.H("FAFAF7")))
            x = Gfx.Spaced(g, "\uACB0\uC7AC\uC54C\uB9BC 1.0.7", Gfx.F(Gfx.MG, 12, FontStyle.Bold), b, 33, 17, 1.5f, true);
        if (Cfg.Stamp) Gfx.Mid(g, stamp, Gfx.F(Gfx.BAHNR, 10.5f), Color.FromArgb(140, 250, 250, 247), x + 8, 17);

        float top = 38, bottom = h - 24;
        float[] xs = { 0, 111, 228 };
        float[] ws = { 111, 111, 112 };
        int[] values = { a, p, n };
        string[] labels = { "\uAE34\uAE09 \uACB0\uC7AC", "\uC9C4\uD589", "\uB098\uC774\uC2A4 \uACB0\uC7AC" };
        Gfx.Rect(g, Pal.H("F0EFE8"), 228, top, CW - 228, bottom - top);
        for (int i = 0; i < 3; i++)
        {
            RectangleF cell = new RectangleF(xs[i], top, ws[i], bottom - top);
            RectangleF hit = new RectangleF(xs[i], top, ws[i], h - top);
            if (Hot(hit)) Gfx.Rect(g, i == 2 ? Pal.H("E8E7DF") : Pal.H("F0F0EA"), cell.X, cell.Y, cell.Width, cell.Height);
            AddHit(hit, i < 2 ? "edu" : "neis");
        }
        Gfx.Rect(g, Pal.H("DADAD4"), 111, top, 1, bottom - top);
        for (int i = 0; i < 3; i++)
        {
            float lx = xs[i] + 14;
            Gfx.Mid(g, labels[i], Gfx.F(Gfx.MG, 11), Pal.H("555555"), lx, top + 17);
            int v = values[i];
            Color c = v == 0 ? Pal.H("C9C9C2") : (i == 0 ? red : black);
            string t = v.ToString();
            Gfx.Text(g, t, Gfx.F(Gfx.BAHN, t.Length >= 4 ? 36 : 52), c, lx - 2, top + 80);
        }
        Bracket4(g, 12, 210, bottom, "K-EDUFINE", black, Pal.H("444444"));
        Bracket4(g, 240, 328, bottom, "NEIS", red, red);
    }

    static void Bracket4(Graphics g, float x1, float x2, float y, string label, Color line, Color text)
    {
        Gfx.Rect(g, line, x1, y, x2 - x1, 1.5f);
        Gfx.Rect(g, line, x1, y - 6, 1.5f, 6);
        Gfx.Rect(g, line, x2 - 1.5f, y - 6, 1.5f, 6);
        Font f = Gfx.F(Gfx.BAHNR, 9.5f);
        float w = Gfx.Spaced(g, label, f, null, 0, 0, 2, false);
        using (SolidBrush b = new SolidBrush(text))
            Gfx.Spaced(g, label, f, b, (x1 + x2 - w) / 2, y + 11, 2, true);
    }

    // ===== 5. 칠판 =====
    static void Bg5(Graphics g, int h)
    {
        g.Clear(Pal.H("2E4B3B"));
        Gfx.Glow(g, 102, h * 0.2f, 272, h * 0.6f, Color.FromArgb(18, 255, 255, 255));
        Random rnd = new Random(11);
        for (int i = 0; i < 26; i++)
        {
            float x = rnd.Next(CW), y = rnd.Next(h);
            using (Pen pen = new Pen(Color.FromArgb(4, 255, 255, 255), 1 + (float)rnd.NextDouble() * 3))
                g.DrawLine(pen, x, y, x + 30 + rnd.Next(60), y - 8 - rnd.Next(20));
        }
        for (int k = 0; k < 9; k++)
        {
            using (Pen pen = new Pen(Color.FromArgb(40 - k * 4, 0, 0, 0), 1))
                g.DrawRectangle(pen, 6 + k, 6 + k, CW - 13 - k * 2, h - 13 - k * 2);
        }
        using (Pen pen = new Pen(Pal.H("7A5132"), 5)) g.DrawRectangle(pen, 2.5f, 2.5f, CW - 5, h - 5);
        using (Pen pen = new Pen(Pal.H("5E3D25"), 1)) g.DrawRectangle(pen, 5.5f, 5.5f, CW - 11, h - 11);
    }

    static void Tray5(Graphics g, int h)
    {
        RectangleF tray = new RectangleF(6, h - 18, CW - 12, 12);
        using (LinearGradientBrush b = new LinearGradientBrush(tray, Pal.H("8C5E3B"), Pal.H("6B4429"), 90f))
            g.FillRectangle(b, tray);
        Gfx.Fill(g, Pal.H("F4F1E8"), new RectangleF(46, h - 21, 30, 5), 2.5f);
        Gfx.Fill(g, Pal.H("F3B5B5"), new RectangleF(88, h - 21, 18, 5), 2.5f);
    }

    // 제목: 분필로 그린 네모 칸에 제목, 손으로 그은 물결 분필선으로 나눈다.
    // 내용: 교실 칠판의 자석 이름표(에듀파인 노랑·빨간 자석, 나이스 하늘·파란 자석).
    void Main5(Graphics g, Pal pal)
    {
        Color chalk = Color.FromArgb(235, 242, 244, 236);
        Font tf = Gfx.F(Gfx.MG, 13);
        string title = "\uC624\uB298\uC758 \uACB0\uC7AC 1.0.7";
        float tw = Gfx.W(g, title, tf);
        RectangleF box = new RectangleF(16, 10, tw + 20, 24);
        GraphicsState st = g.Save();
        g.TranslateTransform(box.X + box.Width / 2, box.Y + box.Height / 2);
        g.RotateTransform(-1.5f);
        RectangleF lb = new RectangleF(-box.Width / 2, -box.Height / 2, box.Width, box.Height);
        Gfx.Stroke(g, Color.FromArgb(46, 242, 244, 236), 1.5f, new RectangleF(lb.X + 1, lb.Y + 1, lb.Width, lb.Height), 6);
        Gfx.Stroke(g, Color.FromArgb(191, 242, 244, 236), 1.5f, lb, 6);
        Gfx.Mid(g, title, tf, chalk, lb.X + 10, 0);
        g.Restore(st);

        DateTime now = DateTime.Now;
        string dow = "\uC77C\uC6D4\uD654\uC218\uBAA9\uAE08\uD1A0".Substring((int)now.DayOfWeek, 1);
        Font dl = Gfx.F(Gfx.PRINT, 11), dh = Gfx.F(Gfx.MG, 11), sf = Gfx.F(Gfx.SEG, 10.5f);
        float stampW = Cfg.Stamp ? 8 + Gfx.W(g, stamp, sf) : 0;
        float minX = box.Right + 10;
        // 제목 칸과 겹치면 요일, 그다음 날짜를 뺀다.
        string[] dates = { now.Month + "\uC6D4 " + now.Day + "\uC77C (" + dow + ")", now.Month + "\uC6D4 " + now.Day + "\uC77C", "" };
        string date = "";
        foreach (string d in dates)
        {
            if (268 - (Gfx.Runs(g, d, dl, dh, chalk, 0, 0, false) + stampW) >= minX) { date = d; break; }
        }
        float total = Gfx.Runs(g, date, dl, dh, chalk, 0, 0, false) + stampW;
        float x = Gfx.Runs(g, date, dl, dh, Color.FromArgb(140, 242, 244, 236), Math.Max(minX, 268 - total), 26, true);
        if (date.Length == 0) x -= 8;
        Stamp(g, pal, x, 22);

        // 손으로 그은 물결 분필선 (미리보기의 SVG 곡선과 같은 점)
        PointF[] pts =
        {
            new PointF(2, 5), new PointF(30, 1), new PointF(52, 8), new PointF(82, 4),
            new PointF(112, 0), new PointF(140, 2), new PointF(168, 5),
            new PointF(196, 8), new PointF(228, 8), new PointF(258, 4),
            new PointF(288, 0), new PointF(296, 3), new PointF(310, 5)
        };
        for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(pts[i].X * (CW - 28) / 312f + 14, pts[i].Y + 39);
        using (Pen pen = new Pen(Color.FromArgb(178, 242, 244, 236), 1.6f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.DashPattern = new float[] { 26 / 1.6f, 3 / 1.6f, 40 / 1.6f, 2 / 1.6f, 60 / 1.6f, 3 / 1.6f };
            g.DrawBeziers(pen, pts);
        }

        RectangleF r1 = new RectangleF(16, 52, 308, 44), r2 = new RectangleF(16, 98, 308, 44);
        if (Hot(r1)) Gfx.Fill(g, Color.FromArgb(15, 255, 255, 255), r1, 4);
        if (Hot(r2)) Gfx.Fill(g, Color.FromArgb(15, 255, 255, 255), r2, 4);
        Font L = Gfx.F(Gfx.PRINT, 14), Hn = Gfx.F(Gfx.MG, 14);

        Plate5(g, 24, 74, "K-\uC5D0\uB4C0\uD30C\uC778", Pal.H("F4E39A"), -1.8f, Pal.H("FF8A7A"), Pal.H("C23A2A"));
        float b1 = 79;
        x = Gfx.Runs(g, "\uAE34\uAE09 ", L, Hn, chalk, 124, b1, true);
        string urgent = a + "\uAC74";
        if (a > 0)
        {
            float w = Gfx.Runs(g, urgent, L, Hn, chalk, 0, 0, false);
            Gfx.Rect(g, Color.FromArgb(140, 255, 140, 140), x - 2, b1, w + 4, 3);
            x = Gfx.Runs(g, urgent, L, Hn, Pal.H("FFB3A8"), x, b1, true);
        }
        else x = Gfx.Runs(g, urgent, L, Hn, chalk, x, b1, true);
        x = Gfx.Runs(g, "  /  ", L, Hn, Color.FromArgb(115, 242, 244, 236), x, b1, true);
        Gfx.Runs(g, "\uC9C4\uD589 " + p + "\uAC74", L, Hn, chalk, x, b1, true);
        AddHit(r1, "edu");

        Plate5(g, 24, 120, "\uB098\uC774\uC2A4", Pal.H("CBE4F1"), 1.2f, Pal.H("8AB4FF"), Pal.H("2F5BD3"));
        Gfx.Runs(g, n + "\uAC74", L, Hn, chalk, 124, 125, true);
        AddHit(r2, "neis");
    }

    // 칠판에 붙이는 종이 이름표와 둥근 자석
    static void Plate5(Graphics g, float x, float cy, string name, Color paper, float rot, Color magLight, Color magDark)
    {
        const float w = 86, h = 22;
        GraphicsState st = g.Save();
        g.TranslateTransform(x + w / 2, cy);
        g.RotateTransform(rot);
        Gfx.Fill(g, Color.FromArgb(71, 0, 0, 0), new RectangleF(-w / 2 + 1, -h / 2 + 2, w, h), 2);
        Gfx.Fill(g, paper, new RectangleF(-w / 2, -h / 2, w, h), 2);
        RectangleF mag = new RectangleF(-w / 2 + 5, -3.5f, 7, 7);
        Gfx.Fill(g, Color.FromArgb(89, 0, 0, 0), new RectangleF(mag.X, mag.Y + 1, 7, 7), 3.5f);
        using (GraphicsPath mp = new GraphicsPath())
        {
            mp.AddEllipse(mag);
            using (PathGradientBrush b = new PathGradientBrush(mp))
            {
                b.CenterPoint = new PointF(mag.X + 2.5f, mag.Y + 2.5f);
                b.CenterColor = magLight;
                b.SurroundColors = new Color[] { magDark };
                g.FillPath(b, mp);
            }
        }
        Font f = Gfx.F(Gfx.MG, 11.5f, FontStyle.Bold);
        float tw = Gfx.W(g, name, f);
        Gfx.Mid(g, name, f, Pal.H("2E3A2F"), -w / 2 + 10 + (w - 10 - tw) / 2, 0);
        g.Restore(st);
    }

    void DrawNotice(Graphics g, int h, Pal pal)
    {
        float y = skinBottom(h);
        RectangleF r = new RectangleF(pal.Pad, y, CW - pal.Pad * 2, 20);
        Gfx.Fill(g, Color.FromArgb(36, pal.Accent), r, 8);
        string text = "\uC0C8 \uBC84\uC804 " + AppUpdate.Latest + "  \u00B7  \uB20C\uB7EC\uC11C \uBC1B\uAE30";
        Gfx.Mid(g, text, Gfx.F(Gfx.MG, 10.5f), pal.Fg, r.X + 10, y + 10);
        AddHit(r, "notice");
    }

    float skinBottom(int h)
    {
        return Cfg.Skin == 5 ? h - 44 : h - 24;
    }

    // ===== 설정 화면 =====
    void DrawSettings(Graphics g, Pal pal)
    {
        int skin = Cfg.Skin, pad = pal.Pad, top = pal.Top;
        if (skin == 4) Gfx.Rect(g, Pal.H("111111"), 0, 34, CW, 2);

        float hy = skin == 4 ? 17 : top + 14;
        RectangleF back = new RectangleF(pad - 6, hy - 12, 24, 24);
        bool bh = Hot(back);
        if (bh) Gfx.Fill(g, pal.Chip, back, 6);
        using (SolidBrush b = new SolidBrush(bh ? pal.Fg : pal.Muted))
        {
            if (Gfx.Mdl2) g.DrawString("\uE76B", Gfx.F("Segoe MDL2 Assets", 10), b, new RectangleF(back.X, back.Y + 1, 24, 24), Gfx.Center);
            else g.DrawString("\u2039", Gfx.F(Gfx.SEG, 16), b, back, Gfx.Center);
        }
        AddHit(back, "back");
        Font hf = skin == 1 ? Gfx.F(Gfx.BAT, 12.5f, FontStyle.Bold) : Gfx.F(Gfx.MG, skin == 5 ? 13 : 12.5f, skin == 5 ? FontStyle.Regular : FontStyle.Bold);
        Gfx.Mid(g, skin == 1 ? "\uC54C\uB9BC  \uC124\uC815" : "\uC54C\uB9BC \uC124\uC815", hf, pal.Fg, pad + 24, hy);

        // 스킨 견본
        string[] names = { "\uAE30\uBCF8", "\uD55C\uC9C0", "\uCCAD\uC790", "\uC624\uB85C\uB77C", "\uC2DC\uADF8\uB110", "\uCE60\uD310" };
        int y0 = top + 38;
        for (int i = 0; i < 6; i++)
        {
            float sx = pad + i * (pal.SwW + pal.SwGap);
            RectangleF r = new RectangleF(sx, y0, pal.SwW, 28);
            bool on = i == skin;
            if (!on && Hot(new RectangleF(sx, y0, pal.SwW, 46)))
                Gfx.Stroke(g, Color.FromArgb(90, pal.Fg), 1.5f, RectangleF.Inflate(r, 3, 3), 9);
            Swatch(g, i, r);
            if (on) Gfx.Stroke(g, skin == 3 ? Pal.H("A898FF") : pal.Accent, 2, RectangleF.Inflate(r, 3, 3), 9);
            Font lf = Gfx.F(Gfx.MG, 10, on ? FontStyle.Bold : FontStyle.Regular);
            float lw = Gfx.W(g, names[i], lf);
            Gfx.Mid(g, names[i], lf, on ? pal.Fg : pal.Muted, sx + (pal.SwW - lw) / 2, y0 + 40);
            AddHit(new RectangleF(sx - 2, y0 - 3, pal.SwW + 4, 52), "skin:" + i);
        }
        Gfx.Rect(g, pal.Line, pad, y0 + 54, CW - pad * 2, 1);

        int r0 = y0 + 60;
        Options(g, pal, "\uD45C\uC2DC \uC2DC\uAC04", r0 + 15,
            new string[] { "10\uCD08", "30\uCD08", "1\uBD84", "\uACC4\uC18D" },
            new string[] { "dur:10", "dur:30", "dur:60", "dur:0" },
            "dur:" + Cfg.Duration);
        Options(g, pal, "\uD655\uC778 \uC8FC\uAE30", r0 + 45,
            new string[] { "3\uBD84", "5\uBD84", "10\uBD84" },
            new string[] { "min:3", "min:5", "min:10" },
            "min:" + Cfg.Minutes);
        Options(g, pal, "\uD45C\uC2DC \uC704\uCE58", r0 + 75,
            new string[] { "\uC624\uB978\uCABD \uC544\uB798", "\uC624\uB978\uCABD \uC704" },
            new string[] { "pos:br", "pos:tr" },
            "pos:" + Cfg.Pos);
        Toggle(g, pal, "\uAC31\uC2E0 \uC2DC\uAC01", r0 + 105, "stamp", Cfg.Stamp, "\uC81C\uBAA9 \uC606\uC5D0 \uAC31\uC2E0 \uC2DC\uAC01 \uD45C\uC2DC");
        Toggle(g, pal, "0\uAC74 \uC54C\uB9BC", r0 + 135, "zero", Cfg.Zero, "\uACB0\uC7AC\uAC00 \uC5C6\uC5B4\uB3C4 \uC54C\uB9BC\uCC3D \uD45C\uC2DC");

        float uy = r0 + 168;
        Gfx.Mid(g, "\uC5C5\uB370\uC774\uD2B8", Gfx.F(Gfx.MG, 12), pal.Muted, pal.Pad, uy);
        Color updateFg = AppUpdate.Newer ? pal.Accent : pal.Fg;
        Gfx.Mid(g, AppUpdate.Status, Gfx.F(Gfx.MG, 11, AppUpdate.Newer ? FontStyle.Bold : FontStyle.Regular), updateFg, pal.Pad + 86, uy);
        string action = AppUpdate.Busy ? "\uBC1B\uB294 \uC911" : (AppUpdate.Newer ? "\uBC1B\uAE30" : "\uD655\uC778");
        Font uf = Gfx.F(Gfx.MG, 11.5f, FontStyle.Bold);
        RectangleF ub = new RectangleF(CW - pal.Pad - Gfx.W(g, action, uf) - 18, uy - 11, Gfx.W(g, action, uf) + 18, 22);
        AccentFill(g, pal, ub, Math.Min(pal.R, 11));
        Gfx.Mid(g, action, uf, pal.OnAccent, ub.X + 9, uy);
        AddHit(ub, "update");
    }

    void Options(Graphics g, Pal pal, string label, float cy, string[] texts, string[] ids, string current)
    {
        Gfx.Mid(g, label, Gfx.F(Gfx.MG, 12), pal.Muted, pal.Pad, cy);
        float x = pal.Pad + 86;
        for (int i = 0; i < texts.Length; i++)
        {
            bool on = ids[i] == current;
            Font f = Gfx.F(Gfx.MG, 11.5f, on ? FontStyle.Bold : FontStyle.Regular);
            RectangleF r = new RectangleF(x, cy - 11, Gfx.W(g, texts[i], f) + 18, 22);
            float radius = Math.Min(pal.R, 11);
            if (on) AccentFill(g, pal, r, radius);
            else
            {
                Gfx.Fill(g, pal.Chip, r, radius);
                if (Hot(r)) Gfx.Fill(g, Color.FromArgb(22, pal.Fg), r, radius);
            }
            Gfx.Mid(g, texts[i], f, on ? pal.OnAccent : pal.Fg, r.X + 9, cy);
            AddHit(r, ids[i]);
            x = r.Right + 4;
        }
    }

    void AccentFill(Graphics g, Pal pal, RectangleF r, float radius)
    {
        if (Cfg.Skin == 3)
        {
            for (int k = 4; k >= 1; k--)
                Gfx.Fill(g, Color.FromArgb(14, 124, 92, 255), RectangleF.Inflate(r, k, k), radius + k);
            using (LinearGradientBrush b = new LinearGradientBrush(r, Pal.H("7C5CFF"), Pal.H("22C7B5"), 0f))
                Gfx.Fill(g, b, r, radius);
        }
        else Gfx.Fill(g, pal.Accent, r, radius);
    }

    void Toggle(Graphics g, Pal pal, string label, float cy, string id, bool on, string hint)
    {
        Gfx.Mid(g, label, Gfx.F(Gfx.MG, 12), pal.Muted, pal.Pad, cy);
        RectangleF t = new RectangleF(pal.Pad + 86, cy - 9, 32, 18);
        if (on)
        {
            if (Cfg.Skin == 4) Gfx.Fill(g, Pal.H("E5321F"), t, 9);
            else AccentFill(g, pal, t, 9);
            using (SolidBrush b = new SolidBrush(pal.OnAccent)) g.FillEllipse(b, t.X + 16, t.Y + 2, 14, 14);
        }
        else
        {
            Gfx.Fill(g, pal.Chip, t, 9);
            Gfx.Stroke(g, pal.Line, 1, new RectangleF(t.X + 0.5f, t.Y + 0.5f, t.Width - 1, t.Height - 1), 8.5f);
            using (SolidBrush b = new SolidBrush(pal.Muted)) g.FillEllipse(b, t.X + 2, t.Y + 2, 14, 14);
        }
        Font hf = Gfx.F(Gfx.MG, 10.5f);
        float end = Gfx.Mid(g, hint, hf, pal.Muted, t.Right + 10, cy);
        AddHit(new RectangleF(t.X - 2, cy - 12, end - t.X + 4, 24), id);
    }

    static void Swatch(Graphics g, int i, RectangleF r)
    {
        GraphicsState state = g.Save();
        using (GraphicsPath path = Gfx.Round(r, 7))
        {
            g.SetClip(path);
            switch (i)
            {
                case 1:
                    using (LinearGradientBrush b = new LinearGradientBrush(r, Pal.H("F8F3E8"), Pal.H("E9DEC8"), 80f)) g.FillRectangle(b, r);
                    break;
                case 2:
                    using (LinearGradientBrush b = new LinearGradientBrush(r, Pal.H("E7F0EA"), Pal.H("B5CDBF"), 45f)) g.FillRectangle(b, r);
                    break;
                case 3:
                    Gfx.Rect(g, Pal.H("0C0F1D"), r.X, r.Y, r.Width, r.Height);
                    Gfx.Glow(g, r.X, r.Y, r.Width * 0.9f, r.Height * 1.2f, Color.FromArgb(220, 124, 92, 255));
                    Gfx.Glow(g, r.Right, r.Bottom, r.Width * 0.8f, r.Height * 1.1f, Color.FromArgb(200, 0, 212, 190));
                    break;
                case 4:
                    Gfx.Rect(g, Pal.H("FAFAF7"), r.X, r.Y, r.Width, r.Height);
                    Gfx.Rect(g, Pal.H("111111"), r.X, r.Y, r.Width, 7);
                    break;
                case 5:
                    Gfx.Rect(g, Pal.H("2E4B3B"), r.X, r.Y, r.Width, r.Height);
                    using (Pen pen = new Pen(Pal.H("7A5132"), 3)) g.DrawPath(pen, path);
                    break;
                default:
                    Gfx.Rect(g, Pal.H("121C30"), r.X, r.Y, r.Width, r.Height);
                    Gfx.Rect(g, Pal.H("E8A030"), r.X, r.Y, 3, r.Height);
                    break;
            }
            g.Restore(state);
            using (Pen pen = new Pen(Color.FromArgb(40, 0, 0, 0), 1)) g.DrawPath(pen, path);
        }
        string[] dots = { "E8A030", "B8322A", "2F6B5A", "FF6E8A", "E5321F", "F7E9A8" };
        using (SolidBrush b = new SolidBrush(Pal.H(dots[i]))) g.FillEllipse(b, r.Right - 13, r.Bottom - 13, 8, 8);
    }
}

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);

    public static void Push(Form form, Bitmap bmp, int x, int y, int alpha)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            old = SelectObject(mem, hBmp);
            POINT dst = new POINT(x, y), src = new POINT(0, 0);
            SIZE size = new SIZE(bmp.Width, bmp.Height);
            BLENDFUNCTION blend = new BLENDFUNCTION();
            blend.BlendOp = 0;
            blend.BlendFlags = 0;
            blend.SourceConstantAlpha = (byte)Math.Max(0, Math.Min(255, alpha));
            blend.AlphaFormat = 1;
            UpdateLayeredWindow(form.Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(mem, old);
            if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}

// ---------------------------------------------------------------------------
// 트레이 메뉴
// ---------------------------------------------------------------------------
sealed class TitleMenuItem : ToolStripMenuItem
{
    public TitleMenuItem() : base("\uACB0\uC7AC\uC54C\uB9AC\uBBF8")
    {
        ForeColor = Pal.Get(Cfg.Skin).MenuFg;
    }

    public override bool CanSelect
    {
        get { return false; }
    }
}

sealed class MenuRenderer : ToolStripProfessionalRenderer
{
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item is TitleMenuItem)
        {
            using (SolidBrush b = new SolidBrush(Pal.Get(Cfg.Skin).MenuBg))
                e.Graphics.FillRectangle(b, 0, 0, e.Item.Width, e.Item.Height);
            return;
        }
        base.OnRenderMenuItemBackground(e);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (e.Item is TitleMenuItem) e.TextColor = Pal.Get(Cfg.Skin).MenuFg;
        base.OnRenderItemText(e);
    }
}

sealed class Program
{
    static Mutex mutex;
    static NotifyIcon notifyIcon;
    static Form preview;
    static HttpListener listener;
    static int wantAt = int.MinValue;
    static int showSerial;
    static int seenSerial;
    static int showTick;
    static int waiting;
    static bool noticeShown;
    static string showText = "";
    static System.Windows.Forms.Timer waitTimer;
    static System.Windows.Forms.Timer autoTimer;
    static TitleMenuItem titleItem;

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--render")
        {
            Cfg.Load();
            Toast.Snapshot(args[1]);
            return;
        }
        bool created;
        mutex = new Mutex(true, "ApprovalNotifyTray", out created);
        if (!created) return;

        Cfg.Load();
        Cfg.Save(true);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        titleItem = new TitleMenuItem();
        titleItem.Click += delegate { FetchOnce(); };
        ToolStripMenuItem showItem = new ToolStripMenuItem("\uC54C\uB9BC\uD655\uC778");
        showItem.Click += delegate { ShowPreview(); };
        ToolStripMenuItem setItem = new ToolStripMenuItem("\uC124\uC815");
        setItem.Click += delegate { ShowSettings(); };
        ToolStripMenuItem exitItem = new ToolStripMenuItem("\uC885\uB8CC");
        exitItem.Click += delegate { ExitTray(); };

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Renderer = new MenuRenderer();
        menu.Items.Add(titleItem);
        menu.Items.Add(showItem);
        menu.Items.Add(setItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        notifyIcon = new NotifyIcon();
        notifyIcon.Icon = LoadIcon();
        notifyIcon.Visible = true;
        notifyIcon.Text = Tip();
        notifyIcon.ContextMenuStrip = menu;
        notifyIcon.MouseUp += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            MethodInfo method = typeof(NotifyIcon).GetMethod(
                "ShowContextMenu",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method != null) method.Invoke(notifyIcon, null);
        };

        AppUpdate.Check(RefreshPreview);

        StartListener();
        autoTimer = new System.Windows.Forms.Timer();
        autoTimer.Interval = 200;
        autoTimer.Tick += delegate
        {
            if (waiting != 0 || showSerial == seenSerial) return;
            if (unchecked(Environment.TickCount - showTick) < 600) return;
            seenSerial = showSerial;
            ShowText(showText, true);
        };
        autoTimer.Start();
        Application.Run();
        StopListener();
        notifyIcon.Visible = false;
        notifyIcon.Dispose();
    }

    public static void RefreshPreview()
    {
        Toast form = preview as Toast;
        if (form != null) form.RefreshAfterUpdate();
    }

    public static void MinutesChanged()
    {
        if (notifyIcon != null) notifyIcon.Text = Tip();
    }

    public static void SkinChanged()
    {
        if (titleItem == null) return;
        titleItem.ForeColor = Pal.Get(Cfg.Skin).MenuFg;
        titleItem.Invalidate();
    }

    static void ShowPreview()
    {
        string text = "\uD45C\uC2DC\uD560 \uACB0\uC7AC \uAC74\uC218\uAC00 \uC5C6\uC2B5\uB2C8\uB2E4.";
        try
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ApprovalNotify",
                "last-message.txt");
            if (File.Exists(path))
            {
                string saved = File.ReadAllText(path, Encoding.UTF8).Trim();
                if (saved.Length > 0) text = saved;
            }
        }
        catch
        {
        }
        ShowText(text, false);
    }

    static void ShowSettings()
    {
        ShowPreview();
        Toast form = preview as Toast;
        if (form != null) form.OpenSettings();
    }

    static void FetchOnce()
    {
        wantAt = Environment.TickCount;
        waiting = 1;
        int seen = showSerial;
        if (waitTimer != null)
        {
            waitTimer.Stop();
            waitTimer.Dispose();
        }
        int ticks = 0;
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        waitTimer = timer;
        timer.Interval = 200;
        timer.Tick += delegate
        {
            ticks++;
            int quiet = unchecked(Environment.TickCount - showTick);
            if (showSerial != seen && quiet >= 600)
            {
                timer.Stop();
                seenSerial = showSerial;
                waiting = 0;
                ShowText(showText, false);
                return;
            }
            if (ticks < 15) return;
            timer.Stop();
            seenSerial = showSerial;
            waiting = 0;
            if (showSerial != seen) ShowText(showText, false);
            else ShowText("\uD45C\uC2DC\uD560 \uACB0\uC7AC \uAC74\uC218\uAC00 \uC5C6\uC2B5\uB2C8\uB2E4.", false);
        };
        timer.Start();
    }

    static bool WantRead()
    {
        int elapsed = unchecked(Environment.TickCount - wantAt);
        return elapsed >= 0 && elapsed < 2500;
    }

    static void StartListener()
    {
        try
        {
            listener = new HttpListener();
            listener.Prefixes.Add("http://127.0.0.1:47332/");
            listener.Start();
            ThreadPool.QueueUserWorkItem(delegate { Listen(); });
        }
        catch
        {
            listener = null;
        }
    }

    static void StopListener()
    {
        try
        {
            if (listener != null) listener.Stop();
        }
        catch
        {
        }
    }

    const string ExtensionOrigin = "chrome-extension://dkdlpejfiooffmfmdpfnikhlklkllngd";

    // 확장 프로그램이 보낸 요청만 받는다.
    // - Origin은 브라우저가 붙이며 웹페이지가 바꿀 수 없다. 확장 프로그램의 Origin이면 받고,
    //   다른 사이트의 Origin이면 거부한다.
    // - Origin이 없는 요청(이미지 태그 등)은 X-Approval-Notify 헤더가 있어야 받는다.
    //   웹페이지는 사전 확인(OPTIONS) 없이 이 헤더를 붙일 수 없고, OPTIONS는 거부한다.
    static bool FromExtension(HttpListenerRequest req)
    {
        if (req.HttpMethod == "OPTIONS") return false;
        string origin = req.Headers["Origin"];
        if (!string.IsNullOrEmpty(origin))
            return string.Equals(origin.TrimEnd('/'), ExtensionOrigin, StringComparison.OrdinalIgnoreCase);
        return req.Headers["X-Approval-Notify"] == "1";
    }

    static void Listen()
    {
        while (listener != null && listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = listener.GetContext();
            }
            catch
            {
                break;
            }
            try
            {
                string path = ctx.Request.Url.AbsolutePath;
                if (!FromExtension(ctx.Request))
                {
                    ctx.Response.StatusCode = 403;
                }
                else if (path == "/refresh")
                {
                    byte[] bytes = Encoding.ASCII.GetBytes(WantRead() ? "1" : "0");
                    ctx.Response.ContentType = "text/plain";
                    ctx.Response.ContentLength64 = bytes.Length;
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                }
                else if (path == "/show" && ctx.Request.HttpMethod == "POST")
                {
                    string text = "";
                    using (StreamReader reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                    {
                        char[] buf = new char[2000];
                        int n = reader.Read(buf, 0, buf.Length);
                        if (n > 0) text = new string(buf, 0, n).Trim();
                    }
                    if (text.Length > 0)
                    {
                        showText = text;
                        showTick = Environment.TickCount;
                        showSerial++;
                    }
                    ctx.Response.StatusCode = 204;
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                }
            }
            catch
            {
            }
            try
            {
                ctx.Response.Close();
            }
            catch
            {
            }
        }
    }

    // auto: 확장 프로그램이 보낸 자동 알림. '0건 알림'이 꺼져 있으면 0건일 때 띄우지 않는다.
    static void ShowText(string text, bool auto)
    {
        int approval;
        int progress;
        int neis;
        ReadCard(text, out approval, out progress, out neis);
        if (auto && !Cfg.Zero && approval == 0 && progress == 0 && neis == 0) return;

        if (preview != null)
        {
            preview.Close();
            preview = null;
        }
        bool showNotice = !noticeShown && AppUpdate.Newer;
        if (showNotice) noticeShown = true;
        Toast form = new Toast(approval, progress, neis, showNotice);
        form.FormClosed += delegate { if (preview == form) preview = null; };
        preview = form;
        form.Show();
    }

    static void ReadCard(string text, out int approval, out int progress, out int neisCount)
    {
        approval = 0;
        progress = 0;
        neisCount = 0;
        if (string.IsNullOrEmpty(text)) return;
        Match edufine = Regex.Match(
            text,
            "\uACB0\uC7AC\\(\uAE34\uAE09\\)\\s*(\\d+)\uAC74,\\s*\uC9C4\uD589\\s*(\\d+)\uAC74");
        Match neis = Regex.Match(text, "\uB098\uC774\uC2A4:\\s*(\\d+)\uAC74");
        if (edufine.Success)
        {
            approval = int.Parse(edufine.Groups[1].Value);
            progress = int.Parse(edufine.Groups[2].Value);
        }
        if (neis.Success) neisCount = int.Parse(neis.Groups[1].Value);
    }

    static string Tip()
    {
        return "\uACB0\uC7AC \uAC74\uC218 \uC54C\uB9BC (" + Cfg.Minutes + "\uBD84)";
    }

    static void ExitTray()
    {
        Cfg.Save(false);
        StopListener();
        if (notifyIcon != null) notifyIcon.Visible = false;
        Application.Exit();
    }

    static Bitmap iconBitmap;

    static Icon LoadIcon()
    {
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "approval-notify", "icon32.png");
            if (!File.Exists(path)) path = @"C:\edunotice\approval-notify\icon32.png";
            iconBitmap = new Bitmap(path);
            return Icon.FromHandle(iconBitmap.GetHicon());
        }
        catch
        {
            return SystemIcons.Application;
        }
    }
}

// SideClicker - auto clicker simples com hotkey nos botões laterais do mouse.
// Compilar: build.cmd (usa o compilador C# que já vem no Windows).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("SideClicker")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Native
{
    public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    // Marca os cliques gerados pelo programa, para o hook não os confundir com a hotkey.
    public static readonly IntPtr Marker = new IntPtr(0x51DEC11C);

    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT { public POINT Pt; public uint MouseData, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT { public int Dx, Dy; public uint MouseData, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint Type; public MOUSEINPUT Mi; }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT pt);
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);
    [DllImport("winmm.dll")]
    public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")]
    public static extern uint timeEndPeriod(uint ms);
}

/// <summary>Uma sessão de cliques, em thread própria.</summary>
class ClickWorker
{
    readonly int intervalMs, button;
    readonly ManualResetEvent stop = new ManualResetEvent(false);
    static readonly uint OwnPid = (uint)Process.GetCurrentProcess().Id;

    public ClickWorker(int intervalMs, int button)
    {
        this.intervalMs = Math.Max(1, intervalMs);
        this.button = button;
    }

    public void Start()
    {
        Thread t = new Thread(Run);
        t.IsBackground = true;
        t.Start();
    }

    public void Stop() { stop.Set(); }

    void Run()
    {
        Native.timeBeginPeriod(1);
        Stopwatch clock = Stopwatch.StartNew();
        long next = 0;
        int wait = 0;
        while (!stop.WaitOne(wait))
        {
            // Sobre a própria janela não clica, para o usuário sempre conseguir parar pelo botão.
            if (!CursorOverOwnWindow()) Click();
            // Se atrasou, não dispara uma rajada para compensar.
            next = Math.Max(next + intervalMs, clock.ElapsedMilliseconds);
            wait = (int)Math.Max(0, next - clock.ElapsedMilliseconds);
        }
        Native.timeEndPeriod(1);
    }

    static bool CursorOverOwnWindow()
    {
        Native.POINT p;
        if (!Native.GetCursorPos(out p)) return false;
        uint pid;
        Native.GetWindowThreadProcessId(Native.WindowFromPoint(p), out pid);
        return pid == OwnPid;
    }

    void Click()
    {
        int b = button;
        // SendInput usa botões físicos; respeita quem inverteu esquerdo/direito no Windows.
        if (b < 2 && Native.GetSystemMetrics(23) != 0) b = 1 - b;
        uint down = b == 0 ? 0x0002u : b == 1 ? 0x0008u : 0x0020u;
        Native.INPUT[] inputs = new Native.INPUT[2];
        inputs[0].Mi.Flags = down;
        inputs[1].Mi.Flags = down << 1; // UP = DOWN << 1
        inputs[0].Mi.Extra = inputs[1].Mi.Extra = Native.Marker;
        Native.SendInput(2, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
    }
}

class MainForm : Form
{
    readonly Button toggle;
    readonly NumericUpDown interval;
    readonly MenuStrip menu;
    readonly ToolStripMenuItem topMost;
    readonly ToolStripMenuItem[] buttons = new ToolStripMenuItem[3];

    readonly Native.HookProc mouseProc, keyProc; // campos: evita coleta pelo GC
    IntPtr mouseHook, keyHook;
    readonly HashSet<int> held = new HashSet<int>();
    readonly HashSet<int> swallowed = new HashSet<int>();

    Keys hotkey = Keys.XButton1;
    int clickButton;
    bool capturing;
    ClickWorker worker;

    static string ConfigPath
    {
        get { return Path.ChangeExtension(Application.ExecutablePath, ".ini"); }
    }

    public MainForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9f);
        Text = "SideClicker";
        ClientSize = new Size(260, 132);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        toggle = new Button { Location = new Point(10, 32), Size = new Size(240, 56), Font = new Font("Segoe UI", 10f) };
        toggle.Click += delegate { if (capturing) SetCapturing(false); else Toggle(); };
        Controls.Add(toggle);

        Controls.Add(new Label { Text = "Intervalo (ms):", AutoSize = true, Location = new Point(10, 102) });
        interval = new NumericUpDown { Location = new Point(170, 99), Width = 80, Minimum = 1, Maximum = 3600000, Value = 100 };
        Controls.Add(interval);

        ToolStripMenuItem options = new ToolStripMenuItem("&Opções");
        ToolStripMenuItem mouse = new ToolStripMenuItem("&Botão do clique");
        string[] names = { "&Esquerdo", "&Direito", "&Meio" };
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            buttons[i] = new ToolStripMenuItem(names[i]);
            buttons[i].Click += delegate { SetClickButton(index); };
            mouse.DropDownItems.Add(buttons[i]);
        }
        options.DropDownItems.Add(mouse);
        options.DropDownItems.Add("&Trocar hotkey...", null, delegate { SetCapturing(true); });
        topMost = new ToolStripMenuItem("&Sempre visível") { CheckOnClick = true };
        topMost.CheckedChanged += delegate { TopMost = topMost.Checked; };
        options.DropDownItems.Add(topMost);
        menu = new MenuStrip();
        menu.Items.Add(options);
        Controls.Add(menu);
        MainMenuStrip = menu;

        ResumeLayout(false);
        PerformLayout();

        SetClickButton(0);
        LoadConfig();
        RefreshState();

        mouseProc = OnMouse;
        keyProc = OnKey;
    }

    void SetClickButton(int index)
    {
        clickButton = index;
        for (int i = 0; i < 3; i++) buttons[i].Checked = i == index;
    }

    // ---- Ligar / desligar ----

    void Toggle()
    {
        if (worker != null)
        {
            worker.Stop();
            worker = null;
        }
        else
        {
            worker = new ClickWorker((int)interval.Value, clickButton);
            worker.Start();
        }
        RefreshState();
    }

    void RefreshState()
    {
        bool running = worker != null;
        menu.Enabled = interval.Enabled = !running && !capturing;
        toggle.Text = capturing ? "Aperte a nova hotkey\n(Esc cancela)"
            : "Aperte " + HotkeyName(hotkey) + "\npara " + (running ? "parar" : "clicar");
        Text = running ? "SideClicker - clicando" : "SideClicker";
    }

    void SetCapturing(bool on)
    {
        capturing = on;
        RefreshState();
    }

    static string HotkeyName(Keys k)
    {
        switch (k)
        {
            case Keys.XButton1: return "Lateral 1 (voltar)";
            case Keys.XButton2: return "Lateral 2 (avançar)";
            case Keys.MButton: return "o botão do meio";
            default: return new KeysConverter().ConvertToString(k);
        }
    }

    // ---- Hooks globais ----

    IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        int msg = (int)wParam;
        bool down = msg == 0x0207 || msg == 0x020B; // MBUTTONDOWN, XBUTTONDOWN
        bool up = msg == 0x0208 || msg == 0x020C;
        if (code >= 0 && (down || up))
        {
            Native.MSLLHOOKSTRUCT d = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
            if (d.Extra != Native.Marker)
            {
                Keys k = msg < 0x020B ? Keys.MButton : (d.MouseData >> 16) == 1 ? Keys.XButton1 : Keys.XButton2;
                if (HandleInput(k, down)) return new IntPtr(1);
            }
        }
        return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
    }

    IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            int msg = (int)wParam;
            Native.KBDLLHOOKSTRUCT d = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
            if (HandleInput((Keys)d.Vk, msg == 0x0100 || msg == 0x0104)) return new IntPtr(1);
        }
        return Native.CallNextHookEx(keyHook, code, wParam, lParam);
    }

    /// <summary>Retorna true se o evento deve ser bloqueado para os outros programas.</summary>
    bool HandleInput(Keys k, bool down)
    {
        int id = (int)k;
        if (!down)
        {
            held.Remove(id);
            return swallowed.Remove(id);
        }
        if (!capturing && k != hotkey) return false;
        if (!held.Add(id)) return swallowed.Contains(id); // repetição automática da tecla

        // BeginInvoke: o hook precisa retornar rápido.
        if (capturing)
        {
            capturing = false;
            if (k != Keys.Escape) hotkey = k;
            BeginInvoke((Action)RefreshState);
        }
        else BeginInvoke((Action)Toggle);
        swallowed.Add(id);
        return true;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        IntPtr module = Native.GetModuleHandle(null);
        mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, module, 0);
        keyHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, keyProc, module, 0);
        if (mouseHook == IntPtr.Zero || keyHook == IntPtr.Zero)
            MessageBox.Show(this, "Não foi possível registrar a hotkey.", "SideClicker");
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (worker != null) worker.Stop();
        if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
        if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook);
        SaveConfig();
        base.OnFormClosed(e);
    }

    // ---- Configuração (.ini ao lado do .exe) ----

    void SaveConfig()
    {
        try
        {
            File.WriteAllLines(ConfigPath, new[] {
                "interval=" + (int)interval.Value, "button=" + clickButton,
                "hotkey=" + (int)hotkey, "topmost=" + (topMost.Checked ? 1 : 0) });
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void LoadConfig()
    {
        string[] lines;
        try
        {
            if (!File.Exists(ConfigPath)) return;
            lines = File.ReadAllLines(ConfigPath);
        }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }

        foreach (string line in lines)
        {
            string[] p = line.Split('=');
            int v;
            if (p.Length != 2 || !int.TryParse(p[1], out v)) continue;
            if (p[0] == "interval") interval.Value = Math.Max(interval.Minimum, Math.Min(interval.Maximum, v));
            else if (p[0] == "button" && v >= 0 && v < 3) SetClickButton(v);
            else if (p[0] == "hotkey" && v > 2 && v < 256) hotkey = (Keys)v;
            else if (p[0] == "topmost") topMost.Checked = v == 1;
        }
    }
}

static class Program
{
    [STAThread]
    static void Main()
    {
        bool first;
        using (new Mutex(true, "SideClicker.SingleInstance", out first))
        {
            if (!first)
            {
                MessageBox.Show("O SideClicker já está aberto.", "SideClicker");
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}

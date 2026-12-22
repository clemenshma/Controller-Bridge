using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

class PeikerBridge : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct JOYINFOEX
    {
        public uint Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, Reserved1, Reserved2;
    }

    // Nur die ersten beiden Felder werden gebraucht, Size deckt den Rest der Struktur ab.
    [StructLayout(LayoutKind.Sequential, Size = 728)]
    struct JOYCAPSW
    {
        public ushort ManufacturerId, ProductId;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT
    {
        public ushort VirtualKey, ScanCode;
        public uint Flags, Time;
        public IntPtr ExtraInfo;
    }

    // MOUSEINPUT ist das größte Element und bestimmt die Größe, die SendInput erwartet.
    [StructLayout(LayoutKind.Explicit)]
    struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT Mouse;
        [FieldOffset(0)] public KEYBDINPUT Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT
    {
        public uint Type;
        public INPUTUNION Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("winmm.dll")] static extern uint joyGetPosEx(uint slot, ref JOYINFOEX info);
    [DllImport("winmm.dll")] static extern uint joyGetDevCapsW(UIntPtr slot, out JOYCAPSW caps, uint size);
    [DllImport("winmm.dll")] static extern uint joyConfigChanged(uint flags);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetKeyNameText(int key, StringBuilder name, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, uint attribute, ref int value, uint size);

    const uint JOYERR_NOERROR = 0;
    const uint JOY_RETURNBUTTONS = 0x80;
    const uint INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_EXTENDEDKEY = 1;
    const uint KEYEVENTF_KEYUP = 2;
    const uint KEYEVENTF_SCANCODE = 8;
    const int WM_DEVICECHANGE = 0x219;
    const int WM_DPICHANGED = 0x2E0;
    const uint DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    const uint DWMWA_CAPTION_COLOR = 35;
    static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = (IntPtr)(-4);

    const string Settings = @"HKEY_CURRENT_USER\Software\PeikerBridge";
    const int ControllerSlots = 16;
    const int DefaultDpi = 96;

    // Tasten sind als Scancode gespeichert, das Extended-Bit liegt wie in lParam direkt darüber.
    const int Extended = 0x100;
    const int LeftCtrl = 0x1D;
    const int RightCtrl = LeftCtrl | Extended;
    const int RightAlt = 0x38 | Extended;
    const int RightShift = 0x36;
    const int PauseOrNumLock = 0x45;

    const int SidebarWidth = 36;
    const int ContentWidth = 340;
    const int TabHeight = 28;
    const int RowHeight = 56;
    const int RowPadding = 18;

    const int NoRow = -1;
    const int ControllerRow = 0;
    const int KeyboardRow = 1;
    static readonly Color Highlight = Color.FromArgb(26, 26, 26);

    class Bind
    {
        public int Device, Button = -1, Key = RightCtrl;
    }

    readonly List<Bind> binds = LoadBinds();
    readonly List<int> heldKeys = new List<int>();
    int selected;
    int waitingRow = NoRow;
    int hoverRow = NoRow;
    readonly uint[] previousButtons = new uint[ControllerSlots];

    [STAThread]
    static void Main()
    {
        SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        Application.Run(new PeikerBridge());
    }

    PeikerBridge()
    {
        Text = "Peiker Bridge";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.Black;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Width += (SidebarWidth + ContentWidth) * (int)GetDpiForWindow(Handle) / DefaultDpi - ClientSize.Width;
        FitHeight();
        CenterToScreen();

        int darkMode = 1, captionColor = 0;
        DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));
        DwmSetWindowAttribute(Handle, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));

        var timer = new Timer { Interval = 10, Enabled = true };
        timer.Tick += delegate { Poll(); };
        FormClosed += delegate { timer.Dispose(); HoldKeys(new List<int>()); };
        MouseMove += (s, e) => { hoverRow = RowAt(e.Location); Invalidate(); };
        MouseLeave += delegate { hoverRow = NoRow; Invalidate(); };
    }

    int Scaled(int length) { return length * ClientSize.Width / (SidebarWidth + ContentWidth); }

    void FitHeight()
    {
        int height = Math.Max(2 * RowHeight, (binds.Count + 1) * TabHeight);
        Height += Scaled(height) - ClientSize.Height;
    }

    int RowAt(Point p)
    {
        int row = p.Y / Scaled(RowHeight);
        return p.X < Scaled(SidebarWidth) || row > KeyboardRow ? NoRow : row;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.X < Scaled(SidebarWidth))
        {
            ClickSidebar(e);
            return;
        }
        int row = RowAt(e.Location);
        waitingRow = waitingRow == row ? NoRow : row;
        Invalidate();
    }

    void ClickSidebar(MouseEventArgs e)
    {
        int tab = e.Y / Scaled(TabHeight);
        if (e.Y >= ClientSize.Height - Scaled(TabHeight))
        {
            binds.Add(new Bind());
            selected = binds.Count - 1;
        }
        else if (tab < binds.Count)
        {
            if (e.Button != MouseButtons.Right) selected = tab;
            else if (binds.Count > 1) RemoveBind(tab);
        }
        FitHeight();
        Save();
    }

    void RemoveBind(int index)
    {
        binds.RemoveAt(index);
        if (selected > index || selected == binds.Count) selected--;
    }

    void Poll()
    {
        var pressedKeys = new List<int>();
        for (uint slot = 0; slot < ControllerSlots; slot++)
        {
            uint buttons = ReadButtons(slot);
            uint newlyPressed = buttons & ~previousButtons[slot];
            previousButtons[slot] = buttons;

            int id;
            if (buttons == 0 || !TryGetDeviceId(slot, out id)) continue;
            if (waitingRow == ControllerRow && newlyPressed != 0)
            {
                binds[selected].Device = id;
                binds[selected].Button = LowestButton(newlyPressed);
                Save();
            }
            foreach (var bind in binds)
            {
                if (bind.Device == id && bind.Button >= 0 && (buttons >> bind.Button & 1) == 1) pressedKeys.Add(bind.Key);
            }
        }
        if (waitingRow != NoRow) pressedKeys.Clear();
        HoldKeys(pressedKeys);
    }

    static uint ReadButtons(uint slot)
    {
        var info = new JOYINFOEX { Size = (uint)Marshal.SizeOf(typeof(JOYINFOEX)), Flags = JOY_RETURNBUTTONS };
        return joyGetPosEx(slot, ref info) == JOYERR_NOERROR ? info.Buttons : 0;
    }

    // Baugleiche Controller haben dieselbe ID, WinMM liefert kein weiteres Unterscheidungsmerkmal.
    static bool TryGetDeviceId(uint slot, out int id)
    {
        JOYCAPSW caps;
        bool found = joyGetDevCapsW((UIntPtr)slot, out caps, (uint)Marshal.SizeOf(typeof(JOYCAPSW))) == JOYERR_NOERROR;
        id = caps.ManufacturerId | caps.ProductId << 16;
        return found;
    }

    static int LowestButton(uint buttons)
    {
        int index = 0;
        while ((buttons >> index & 1) == 0) index++;
        return index;
    }

    void HoldKeys(List<int> keys)
    {
        foreach (int key in heldKeys.Except(keys).ToList())
            if (SendKey(key, false)) heldKeys.Remove(key);
        foreach (int key in keys.Except(heldKeys).ToList())
            if (SendKey(key, true)) heldKeys.Add(key);
    }

    static bool SendKey(int key, bool down)
    {
        var input = new INPUT { Type = INPUT_KEYBOARD };
        input.Data.Keyboard.ScanCode = (byte)key;
        input.Data.Keyboard.Flags = KEYEVENTF_SCANCODE;
        if ((key & Extended) != 0) input.Data.Keyboard.Flags |= KEYEVENTF_EXTENDEDKEY;
        if (!down) input.Data.Keyboard.Flags |= KEYEVENTF_KEYUP;
        return SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT))) == 1;
    }

    protected override bool ProcessCmdKey(ref Message m, Keys keys)
    {
        int pressedKey = (int)(m.LParam.ToInt64() >> 16) & 0x1FF;
        if (pressedKey == (RightShift | Extended)) pressedKey = RightShift;

        // Alt Gr meldet Windows als linke Strg, gefolgt von der rechten Alt-Taste.
        bool completesAltGr = binds[selected].Key == LeftCtrl && pressedKey == RightAlt;
        if (waitingRow != KeyboardRow && !completesAltGr) return true;
        if ((pressedKey & 0xFF) == PauseOrNumLock) return true;

        binds[selected].Key = pressedKey;
        Save();
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_DEVICECHANGE) joyConfigChanged(0);
        if (m.Msg == WM_DPICHANGED)
        {
            var suggested = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
            Bounds = Rectangle.FromLTRB(suggested.Left, suggested.Top, suggested.Right, suggested.Bottom);
            Invalidate();
        }
        base.WndProc(ref m);
    }

    static int Read(string name, int fallback) { return Registry.GetValue(Settings, name, fallback) as int? ?? fallback; }

    static List<Bind> LoadBinds()
    {
        var binds = new List<Bind>();
        foreach (string line in Registry.GetValue(Settings, "Binds", null) as string[] ?? new string[0])
        {
            string[] parts = line.Split(' ');
            var bind = new Bind();
            if (parts.Length == 3 && int.TryParse(parts[0], out bind.Device) && int.TryParse(parts[1], out bind.Button) && int.TryParse(parts[2], out bind.Key))
                binds.Add(bind);
        }

        // Vor den mehrfachen Belegungen lag die einzige Belegung in diesen drei Werten.
        if (binds.Count == 0) binds.Add(new Bind { Device = Read("Device", 0), Button = Read("Button", -1), Key = Read("Key", RightCtrl) });
        return binds;
    }

    void Save()
    {
        waitingRow = NoRow;
        Registry.SetValue(Settings, "Binds", binds.Select(b => b.Device + " " + b.Button + " " + b.Key).ToArray());
        Invalidate();
    }

    static string KeyName(int key)
    {
        var name = new StringBuilder(64);
        if (GetKeyNameText(key << 16, name, name.Capacity) == 0) return "Scancode " + key;
        return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(name.ToString().ToLower());
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        DrawSidebar(e.Graphics);
        var bind = binds[selected];
        DrawRow(e.Graphics, ControllerRow, "Controller", bind.Button < 0 ? "Auswählen" : "Taste " + (bind.Button + 1));
        DrawRow(e.Graphics, KeyboardRow, "Tastatur", KeyName(bind.Key));
    }

    void DrawSidebar(Graphics g)
    {
        int width = Scaled(SidebarWidth), height = Scaled(TabHeight);
        using (var brush = new SolidBrush(Highlight)) g.FillRectangle(brush, 0, 0, width, ClientSize.Height);
        g.FillRectangle(Brushes.Black, 0, selected * height, width, height);

        for (int i = 0; i < binds.Count; i++)
            DrawText(g, (i + 1).ToString(), new Rectangle(0, i * height, width, height), i == selected ? Color.Silver : Color.Gray, TextFormatFlags.HorizontalCenter);
        DrawText(g, "+", new Rectangle(0, ClientSize.Height - height, width, height), Color.Gray, TextFormatFlags.HorizontalCenter);
    }

    void DrawRow(Graphics g, int row, string label, string value)
    {
        int left = Scaled(SidebarWidth), height = Scaled(RowHeight);
        var area = new Rectangle(left, row * height, ClientSize.Width - left, height);
        bool waiting = row == waitingRow;
        if (waiting || row == hoverRow)
        {
            using (var brush = new SolidBrush(Highlight)) g.FillRectangle(brush, area);
        }

        area.Inflate(-Scaled(RowPadding), 0);
        DrawText(g, label, area, Color.Gray, TextFormatFlags.Left);
        DrawText(g, waiting ? "Taste drücken" : value, area, waiting ? Color.White : Color.Silver, TextFormatFlags.Right);
    }

    void DrawText(Graphics g, string text, Rectangle area, Color color, TextFormatFlags align)
    {
        using (var font = new Font("Segoe UI", Scaled(16), GraphicsUnit.Pixel))
            TextRenderer.DrawText(g, text, font, area, color, align | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}

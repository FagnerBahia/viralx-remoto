using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

// Acompanha o "desktop de entrada" atual: a area de trabalho normal, a tela de bloqueio
// ou a confirmacao escura do Windows. So troca de verdade quando o programa roda como
// sistema (pelo servico); como usuario comum, fica na area de trabalho normal.
static class Desktop
{
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool SetThreadDesktop(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h, int index, byte[] info, int len, out int needed);

    [ThreadStatic] static IntPtr held;
    [ThreadStatic] static string heldName;

    public static void Follow()
    {
        IntPtr h = OpenInputDesktop(0, false, 0x10000000); // GENERIC_ALL
        if (h == IntPtr.Zero) return; // sem acesso (nao e sistema) ou tela protegida: fica onde esta
        string name = NameOf(h);
        if (name != null && name == heldName) { CloseDesktop(h); return; }
        if (SetThreadDesktop(h))
        {
            if (held != IntPtr.Zero) CloseDesktop(held);
            held = h;
            heldName = name;
        }
        else CloseDesktop(h);
    }

    static string NameOf(IntPtr h)
    {
        var buf = new byte[256];
        int n;
        if (!GetUserObjectInformation(h, 2, buf, buf.Length, out n)) return null;
        return System.Text.Encoding.Unicode.GetString(buf, 0, Math.Max(0, n - 2));
    }
}

// Mouse e teclado do Windows.
class Input
{
    // Marca os eventos gerados pelo controle remoto, para distingui-los dos da pessoa.
    public static readonly IntPtr Mark = new IntPtr(0x56585231);

    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy, data; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public MOUSEINPUT mouse; [FieldOffset(0)] public KEYBDINPUT key; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION u; }
    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int size, flags; public IntPtr cursor; public int x, y; }

    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO info);
    [DllImport("user32.dll")] static extern bool DrawIcon(IntPtr hdc, int x, int y, IntPtr icon);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);

    readonly HashSet<int> keys = new HashSet<int>();
    readonly HashSet<int> buttons = new HashSet<int>();
    readonly object gate = new object();

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder text, int max);

    // A pagina de camera e microfone so pode ser operada pela propria pessoa.
    public static bool OnPrivateWindow(bool underPointer)
    {
        IntPtr h;
        if (underPointer)
        {
            POINT p;
            if (!GetCursorPos(out p)) return false;
            h = GetAncestor(WindowFromPoint(p), 2);
        }
        else h = GetForegroundWindow();
        var title = new System.Text.StringBuilder(200);
        GetWindowText(h, title, title.Capacity);
        return title.ToString().Contains("Minha câmera e microfone");
    }

    public void Move(Rectangle r, double x, double y)
    {
        SetCursorPos(r.X + (int)(x * (r.Width - 1)), r.Y + (int)(y * (r.Height - 1)));
        // Um movimento de zero pixel avisa os programas que o mouse se mexeu (arrastar).
        Mouse(0x0001, 0);
    }

    // 0 = esquerdo, 1 = meio, 2 = direito (mesma numeracao do navegador)
    public void Button(int b, bool down)
    {
        if (b < 0 || b > 2) return;
        lock (gate) { if (down) buttons.Add(b); else if (!buttons.Remove(b)) return; }
        uint flag = b == 0 ? 0x0002u : b == 1 ? 0x0020u : 0x0008u;
        Mouse(down ? flag : flag << 1, 0);
    }

    public void Wheel(int dx, int dy)
    {
        if (dy != 0) Mouse(0x0800, -dy);
        if (dx != 0) Mouse(0x1000, dx);
    }

    public void Key(int vk, bool down)
    {
        if (vk <= 0 || vk > 254) return;
        lock (gate) { if (down) keys.Add(vk); else if (!keys.Remove(vk)) return; }
        uint flags = down ? 0u : 2u;
        // Setas, Home, End, Delete, tecla Windows etc. sao "teclas estendidas".
        if (vk >= 33 && vk <= 46 || vk == 91 || vk == 92 || vk == 93 || vk == 111 || vk == 163 || vk == 165) flags |= 1;
        Keyboard((ushort)vk, (ushort)MapVirtualKey((uint)vk, 0), flags);
    }

    // Texto digitado: vai como Unicode, entao acentos e layout do teclado nao atrapalham.
    public void Text(string s)
    {
        foreach (char c in s)
        {
            if (c == '\n') { Key(13, true); Key(13, false); continue; }
            Keyboard(0, c, 4);
            Keyboard(0, c, 6);
        }
    }

    public void ReleaseAll()
    {
        int[] k, b;
        lock (gate)
        {
            k = new int[keys.Count]; keys.CopyTo(k);
            b = new int[buttons.Count]; buttons.CopyTo(b);
        }
        foreach (int v in k) Key(v, false);
        foreach (int v in b) Button(v, false);
    }

    public void DrawCursor(Graphics g, Rectangle screen)
    {
        var info = new CURSORINFO();
        info.size = Marshal.SizeOf(typeof(CURSORINFO));
        if (!GetCursorInfo(ref info) || (info.flags & 1) == 0) return;
        IntPtr hdc = g.GetHdc();
        try { DrawIcon(hdc, info.x - screen.X, info.y - screen.Y, info.cursor); }
        finally { g.ReleaseHdc(hdc); }
    }

    static void Mouse(uint flags, int data)
    {
        var i = new INPUT();
        i.type = 0;
        i.u.mouse.flags = flags;
        i.u.mouse.extra = Mark;
        i.u.mouse.data = data;
        SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));
    }

    static void Keyboard(ushort vk, ushort scan, uint flags)
    {
        var i = new INPUT();
        i.type = 1;
        i.u.key.vk = vk;
        i.u.key.scan = scan;
        i.u.key.flags = flags;
        i.u.key.extra = Mark;
        SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));
    }
}

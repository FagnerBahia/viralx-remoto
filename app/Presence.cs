// Camera e voz de quem esta atendendo, para a pessoa saber quem esta do outro lado.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class PresenceWindow : Form
{
    readonly PictureBox picture = new PictureBox();
    readonly CheckBox see, hear, soundShare;
    Label fileStatus;
    MiniPresence mini;

    [DllImport("user32.dll")] static extern IntPtr GetMessageExtraInfo();

    public bool See { get { return see.Checked; } }
    public bool Hear { get { return hear.Checked; } }
    public bool Sound { get { return soundShare.Checked; } }

    CheckBox Choice(string text, int y)
    {
        var c = new CheckBox();
        c.Text = text;
        c.ForeColor = Theme.Text;
        c.SetBounds(8, y, 232, 24);
        // Quem esta controlando nao pode marcar pela pessoa.
        c.CheckedChanged += delegate { if (c.Checked && GetMessageExtraInfo() == Input.Mark) c.Checked = false; };
        Controls.Add(c);
        return c;
    }

    readonly TextBox log = new TextBox();

    public void AddChat(string who, string text)
    {
        log.AppendText((log.TextLength > 0 ? "\r\n" : "") + who + ": " + text.Replace("\n", " "));
    }

    public void FileStatus(string text) { fileStatus.Text = text; }

    public PresenceWindow(Action<string> send, MethodInvoker share, MethodInvoker elevate, MethodInvoker sound, MethodInvoker sendFile, MethodInvoker end, Action<bool> showBanner)
    {
        Text = "Atendimento · Viral X";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ControlBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Theme.Window(this, 248, 712);
        picture.SetBounds(4, 4, 240, 180);
        picture.BackColor = Theme.Panel;
        picture.SizeMode = PictureBoxSizeMode.Zoom;
        Controls.Add(picture);
        Controls.Add(Theme.Label("Fagner · O Plano Viral X", 9.5f, Theme.Gold, 6, 192, 236, 22, true));
        see = Choice("Aceito ver a câmera", 216);
        picture.Paint += delegate(object s, PaintEventArgs e)
        {
            if (picture.Image == null && waiting)
                TextRenderer.DrawText(e.Graphics, "A câmera está chegando.\nMarque \"Aceito ver a câmera\"\nlogo abaixo.", Font, picture.ClientRectangle, Theme.Gold, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        };
        hear = Choice("Aceito ouvir o áudio", 242);
        see.CheckedChanged += delegate { if (!see.Checked) NoCamera(); };
        soundShare = Choice("Deixar ouvir o som deste PC", 268);
        soundShare.CheckedChanged += delegate { sound(); };

        var mine = Theme.Button("Mostrar minha câmera/voz", Theme.Gold, Theme.Bg, 8, 302, 232, 34);
        mine.Click += delegate { if (GetMessageExtraInfo() != Input.Mark) share(); };
        Controls.Add(mine);

        Controls.Add(Theme.Label("Bate-papo", 9.5f, Theme.Text, 6, 344, 236, 22, true));
        log.Multiline = true;
        log.ReadOnly = true;
        log.ScrollBars = ScrollBars.Vertical;
        log.BackColor = Theme.Panel;
        log.ForeColor = Theme.Text;
        log.BorderStyle = BorderStyle.FixedSingle;
        log.SetBounds(8, 368, 232, 122);
        Controls.Add(log);

        var entry = new TextBox();
        entry.MaxLength = 1000;
        entry.BackColor = Theme.Bg;
        entry.ForeColor = Theme.Text;
        entry.BorderStyle = BorderStyle.FixedSingle;
        entry.SetBounds(8, 500, 160, 26);
        Controls.Add(entry);
        var go = Theme.Button("Enviar", Theme.Panel, Theme.Teal, 174, 498, 66, 28);
        MethodInvoker submit = delegate
        {
            string text = entry.Text.Trim();
            if (text.Length == 0) return;
            entry.Clear();
            AddChat("Você", text);
            send(text);
        };
        go.Click += delegate { submit(); };
        entry.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; submit(); } };
        Controls.Add(go);

        var full = Theme.Button(MainForm.IsAdmin ? "Controle total liberado" : "Liberar controle total", Theme.Panel, Theme.Gold, 8, 534, 232, 32);
        full.Click += delegate { if (GetMessageExtraInfo() != Input.Mark) elevate(); };
        Controls.Add(full);
        var fileButton = Theme.Button("Enviar arquivo", Theme.Panel, Theme.Teal, 8, 572, 232, 32);
        // So a pessoa na maquina pode enviar: um clique injetado pelo controle nao vale.
        fileButton.Click += delegate { if (GetMessageExtraInfo() != Input.Mark) sendFile(); };
        Controls.Add(fileButton);
        fileStatus = Theme.Label("", 8.5f, Theme.Muted, 8, 606, 232, 22, false);
        Controls.Add(fileStatus);

        // Minimizar: recolhe a janela para uma barrinha no canto; "Abrir" traz de volta.
        var minimize = Theme.Button("Minimizar", Theme.Panel, Theme.Gold, 8, 632, 112, 30);
        minimize.Click += delegate { if (GetMessageExtraInfo() != Input.Mark) Minimize(); };
        Controls.Add(minimize);
        var endButton = Theme.Button("Encerrar", Color.FromArgb(220, 80, 60), Color.White, 128, 632, 112, 30);
        endButton.Click += delegate { if (GetMessageExtraInfo() != Input.Mark) end(); };
        Controls.Add(endButton);

        // A propria pessoa pode esconder ou mostrar o aviso "sendo controlado" na tela.
        var hideBanner = Choice("Esconder o aviso na tela", 668);
        hideBanner.CheckedChanged += delegate { showBanner(!hideBanner.Checked); };

        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - 12, area.Bottom - Height - 12);
    }

    void Minimize()
    {
        if (mini == null) mini = new MiniPresence(delegate { Restore(); });
        Hide();
        mini.Show();
    }

    void Restore()
    {
        if (mini != null) mini.Hide();
        Show();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (mini != null) { mini.Close(); mini = null; }
        base.OnFormClosed(e);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    bool waiting;

    public void Waiting()
    {
        if (waiting) return;
        waiting = true;
        picture.Invalidate();
    }

    public void Frame(byte[] jpeg)
    {
        try
        {
            using (var ms = new MemoryStream(jpeg))
            using (var loaded = Image.FromStream(ms))
            {
                Image old = picture.Image;
                picture.Image = new Bitmap(loaded);
                if (old != null) old.Dispose();
            }
        }
        catch (ArgumentException) { } // quadro corrompido: ignora
    }

    public void NoCamera()
    {
        waiting = false;
        Image old = picture.Image;
        picture.Image = null;
        if (old != null) old.Dispose();
    }
}

// Barrinha pequena no canto quando o atendimento esta minimizado.
class MiniPresence : Form
{
    public MiniPresence(MethodInvoker restore)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Theme.Window(this, 210, 40);
        BackColor = Theme.Panel;
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - 12, area.Bottom - Height - 12);
        Controls.Add(Theme.Label("Atendimento Viral X", 9f, Theme.Gold, 10, 10, 128, 22, false));
        var open = Theme.Button("Abrir", Theme.Gold, Theme.Bg, 142, 6, 60, 28);
        open.Click += delegate { restore(); };
        Controls.Add(open);
    }

    protected override bool ShowWithoutActivation { get { return true; } }
}

// Toca a voz recebida (PCM 16 kHz, mono, 16 bits).
class Speaker : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct FORMAT { public short tag, channels; public int rate, bytesPerSecond; public short align, bits, extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct HEADER { public IntPtr data; public int length, recorded; public IntPtr user; public int flags, loops; public IntPtr next, reserved; }

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int device, ref FORMAT f, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    static readonly int HeaderSize = Marshal.SizeOf(typeof(HEADER));
    readonly List<IntPtr> queue = new List<IntPtr>();
    IntPtr device;

    public Speaker()
    {
        var f = new FORMAT { tag = 1, channels = 1, rate = 16000, bytesPerSecond = 32000, align = 2, bits = 16 };
        if (waveOutOpen(out device, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) device = IntPtr.Zero;
    }

    public void Play(byte[] pcm)
    {
        if (device == IntPtr.Zero || pcm.Length == 0) return;
        Collect();
        if (queue.Count > 12) return; // atrasou demais: descarta em vez de acumular
        var h = new HEADER();
        h.data = Marshal.AllocHGlobal(pcm.Length);
        h.length = pcm.Length;
        Marshal.Copy(pcm, 0, h.data, pcm.Length);
        IntPtr p = Marshal.AllocHGlobal(HeaderSize);
        Marshal.StructureToPtr(h, p, false);
        waveOutPrepareHeader(device, p, HeaderSize);
        waveOutWrite(device, p, HeaderSize);
        queue.Add(p);
    }

    public int Pending { get { return queue.Count; } }

    void Collect()
    {
        for (int i = queue.Count - 1; i >= 0; i--)
        {
            var h = (HEADER)Marshal.PtrToStructure(queue[i], typeof(HEADER));
            if ((h.flags & 1) == 0) continue; // ainda tocando
            waveOutUnprepareHeader(device, queue[i], HeaderSize);
            Marshal.FreeHGlobal(h.data);
            Marshal.FreeHGlobal(queue[i]);
            queue.RemoveAt(i);
        }
    }

    public void Dispose()
    {
        if (device == IntPtr.Zero) return;
        waveOutReset(device); // marca tudo como terminado
        Collect();
        waveOutClose(device);
        device = IntPtr.Zero;
    }
}

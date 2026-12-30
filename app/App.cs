// Viral X Remoto - app que a pessoa abre no computador que sera atendido.
// Regras de seguranca: a janela fica sempre visivel, a pessoa precisa clicar em "Permitir"
// (a nao ser que ela mesma tenha criado uma senha fixa) e uma faixa avisa enquanto ha controle.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static string Hash(string s)
    {
        using (var h = SHA256.Create())
            return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s)), 0, 8).Replace("-", "");
    }

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        ServicePointManager.UseNagleAlgorithm = false; // nao segura mensagens pequenas
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2

        string server = Config.Servidor;
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViralXRemoto");
        string waitFor = null, mode = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--servidor" && i + 1 < args.Length) server = args[++i];
            else if (args[i] == "--pasta" && i + 1 < args.Length) dir = args[++i];
            else if (args[i] == "--espera" && i + 1 < args.Length) waitFor = args[++i];
            else if (args[i] == "--trabalhador") { /* aberto pelo servico; roda a janela normal */ }
            else if (args[i] == "--servico") mode = "servico";
            else if (args[i] == "--instalar-servico") mode = "instalar";
            else if (args[i] == "--remover-servico") mode = "remover";
        }

        if (mode == "servico") { Service.Run(server); return; }
        if (mode == "instalar")
        {
            string e = Service.Install(server, dir);
            MessageBox.Show(e == null
                ? "Pronto! O acesso total foi instalado.\n\nO Viral X passa a abrir sozinho com o Windows, inclusive na tela de login e na tela de bloqueio."
                : "Não consegui instalar o acesso total:\n\n" + e, "Viral X Remoto");
            return;
        }
        if (mode == "remover") { string e = Service.Uninstall(); MessageBox.Show(e == null ? "Acesso total removido." : "Erro ao remover: " + e, "Viral X Remoto"); return; }

        if (waitFor != null)
        {
            try { Process.GetProcessById(int.Parse(waitFor)).WaitForExit(15000); }
            catch (ArgumentException) { } // ja fechou
            catch (FormatException) { }
        }

        Directory.CreateDirectory(dir);
        var settings = new Settings(dir);
        // Um so Viral X conectado por computador (vale entre o app do usuario e o do servico).
        bool first;
        using (new Mutex(true, "Global\\ViralXRemoto_" + Hash(settings.Secret), out first))
        {
            if (!first) return;
            Application.EnableVisualStyles();
            Application.Run(new MainForm(server, settings));
        }
    }
}

static class Theme
{
    public static readonly Color Bg = Color.FromArgb(2, 16, 10);
    public static readonly Color Panel = Color.FromArgb(10, 29, 21);
    public static readonly Color Line = Color.FromArgb(35, 57, 43);
    public static readonly Color Teal = Color.FromArgb(52, 211, 153);
    public static readonly Color Gold = Color.FromArgb(245, 196, 81);
    public static readonly Color Text = Color.FromArgb(244, 248, 245);
    public static readonly Color Muted = Color.FromArgb(179, 195, 186);

    public static Label Label(string text, float size, Color color, int x, int y, int w, int h, bool bold)
    {
        var l = new Label();
        l.Text = text;
        l.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        l.ForeColor = color;
        l.BackColor = Color.Transparent;
        l.SetBounds(x, y, w, h);
        return l;
    }

    public static Button Button(string text, Color back, Color fore, int x, int y, int w, int h)
    {
        var b = new Button();
        b.Text = text;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderColor = back == Panel ? Line : back;
        b.BackColor = back;
        b.ForeColor = fore;
        b.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        b.Cursor = Cursors.Hand;
        b.SetBounds(x, y, w, h);
        return b;
    }

    public static void Window(Form f, int w, int h)
    {
        f.AutoScaleDimensions = new SizeF(96f, 96f);
        f.AutoScaleMode = AutoScaleMode.Dpi;
        f.ClientSize = new Size(w, h);
        f.BackColor = Bg;
        f.ForeColor = Text;
        f.Font = new Font("Segoe UI", 9.5f);
    }
}

class Settings
{
    readonly string secretFile, passwordFile;
    public readonly string Secret;

    public string Folder { get; private set; }

    public Settings(string dir)
    {
        Folder = dir;
        secretFile = Path.Combine(dir, "computador.txt");
        passwordFile = Path.Combine(dir, "senha-fixa.txt");
        if (!File.Exists(secretFile)) File.WriteAllText(secretFile, Convert.ToBase64String(Random(32)));
        Secret = File.ReadAllText(secretFile).Trim();
    }

    public static byte[] Random(int n)
    {
        var b = new byte[n];
        using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
        return b;
    }

    public bool HasFixedPassword { get { return File.Exists(passwordFile); } }

    static byte[] Derive(string password, byte[] salt)
    {
        using (var k = new Rfc2898DeriveBytes(password, salt, 100000)) return k.GetBytes(32);
    }

    public void SetFixedPassword(string password)
    {
        if (password == null) { File.Delete(passwordFile); return; }
        byte[] salt = Random(16);
        File.WriteAllText(passwordFile, Convert.ToBase64String(salt) + "\n" + Convert.ToBase64String(Derive(password, salt)));
    }

    public bool MatchesFixed(string password)
    {
        if (!HasFixedPassword) return false;
        string[] l = File.ReadAllLines(passwordFile);
        return Same(Derive(password, Convert.FromBase64String(l[0])), Convert.FromBase64String(l[1]));
    }

    public static bool Same(byte[] a, byte[] b)
    {
        int diff = a.Length ^ b.Length;
        for (int i = 0; i < a.Length && i < b.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }
}

class MainForm : Form
{
    readonly Settings settings;
    readonly Link link;
    readonly Label idLabel, passLabel, status;
    readonly Button fixedButton;
    readonly CheckBox startup;
    Banner banner;
    string myId = "";
    readonly string site;
    PresenceWindow presence;
    Speaker speaker;
    SystemAudio sysAudio;
    bool soundWanted;
    Form question;
    readonly string shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "ViralXRemoto.lnk");

    public MainForm(string server, Settings settings)
    {
        this.settings = settings;
        site = server.TrimEnd('/');
        Text = "Viral X Remoto";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        SuspendLayout();
        Theme.Window(this, 736, 474);
        AddConnectCard();

        Controls.Add(Theme.Label("O PLANO VIRAL X", 9f, Theme.Gold, 24, 18, 330, 18, true));
        Controls.Add(Theme.Label("Acesso Remoto", 18f, Theme.Text, 21, 36, 340, 36, true));
        Controls.Add(Theme.Label("Informe o ID e a senha somente a quem você chamou para atender você.", 9.5f, Theme.Muted, 24, 76, 332, 40, false));

        var card = new Panel();
        card.BackColor = Theme.Panel;
        card.SetBounds(24, 124, 332, 160);
        card.Controls.Add(Theme.Label("SEU ID", 8.5f, Theme.Muted, 18, 14, 290, 18, true));
        idLabel = Theme.Label("--- --- ---", 24f, Theme.Teal, 12, 32, 310, 46, true);
        card.Controls.Add(idLabel);
        card.Controls.Add(Theme.Label("SENHA DESTA VEZ", 8.5f, Theme.Muted, 18, 88, 290, 18, true));
        passLabel = Theme.Label("------", 20f, Theme.Gold, 13, 106, 200, 40, true);
        card.Controls.Add(passLabel);
        var copy = Theme.Button("Copiar", Theme.Bg, Theme.Text, 236, 112, 80, 32);
        copy.Click += delegate { Clipboard.SetText("ID: " + idLabel.Text + "\nSenha: " + passLabel.Text); };
        card.Controls.Add(copy);
        Controls.Add(card);

        status = Theme.Label("Conectando ao servidor...", 9.5f, Theme.Muted, 24, 296, 332, 22, false);
        Controls.Add(status);

        fixedButton = Theme.Button("", Theme.Panel, Theme.Text, 24, 326, 332, 36);
        fixedButton.Click += delegate { ToggleFixedPassword(); };
        Controls.Add(fixedButton);

        startup = new CheckBox();
        startup.Text = "Abrir junto com o Windows";
        startup.ForeColor = Theme.Muted;
        startup.SetBounds(26, 368, 300, 24);
        startup.Checked = File.Exists(shortcut);
        startup.CheckedChanged += delegate { SetStartup(startup.Checked); };
        Controls.Add(startup);
        var serviceButton = Theme.Button(Service.Installed() ? "Remover acesso total (serviço)" : "Instalar acesso total neste computador",
            Theme.Panel, Theme.Gold, 24, 402, 332, 34);
        serviceButton.Click += delegate { ToggleService(); };
        Controls.Add(serviceButton);
        Controls.Add(Theme.Label("Fechar esta janela encerra o acesso.", 8.5f, Theme.Muted, 24, 444, 332, 20, false));
        ResumeLayout(false);
        RefreshFixed();

        link = new Link(server, settings, this);
        passLabel.Text = link.Password;
        Shown += delegate { link.Start(); };
        FormClosing += delegate { link.Stop(); };
    }

    // Lado direito: acessar outro computador (abre o painel ja com o ID e a senha).
    void AddConnectCard()
    {
        Controls.Add(Theme.Label("Acessar outro computador", 14f, Theme.Text, 377, 36, 335, 30, true));
        Controls.Add(Theme.Label("Digite o ID e a senha que aparecem na outra máquina.", 9.5f, Theme.Muted, 380, 76, 332, 40, false));

        var card = new Panel();
        card.BackColor = Theme.Panel;
        card.SetBounds(380, 124, 332, 230);
        card.Controls.Add(Theme.Label("ID DO OUTRO COMPUTADOR", 8.5f, Theme.Muted, 18, 14, 296, 18, true));
        var id = Field(card, 34, 18f);
        id.ForeColor = Theme.Teal;
        id.MaxLength = 11;
        card.Controls.Add(Theme.Label("SENHA", 8.5f, Theme.Muted, 18, 90, 296, 18, true));
        var password = Field(card, 110, 14f);
        password.UseSystemPasswordChar = true;
        var go = Theme.Button("Conectar", Theme.Gold, Theme.Bg, 18, 164, 296, 42);
        go.Click += delegate
        {
            string digits = "";
            foreach (char c in id.Text) if (char.IsDigit(c)) digits += c;
            if (digits.Length != 9 || password.Text.Length == 0)
            {
                MessageBox.Show(this, "Digite o ID (9 números) e a senha do outro computador.", "Viral X Remoto");
                return;
            }
            OpenPanel(digits, password.Text);
            password.Clear();
        };
        password.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; go.PerformClick(); }
        };
        card.Controls.Add(go);
        Controls.Add(card);
        Controls.Add(Theme.Label("A tela do outro computador abre em uma janela própria, que pede a sua chave do painel.", 8.5f, Theme.Muted, 380, 364, 332, 40, false));
    }

    static TextBox Field(Control parent, int y, float size)
    {
        var t = new TextBox();
        t.Font = new Font("Segoe UI", size, FontStyle.Bold);
        t.BackColor = Theme.Bg;
        t.ForeColor = Theme.Text;
        t.BorderStyle = BorderStyle.FixedSingle;
        t.SetBounds(18, y, 296, 40);
        parent.Controls.Add(t);
        return t;
    }

    // Os dados vao depois do "#", parte do endereco que nao e enviada ao servidor.
    void OpenPanel(string id, string password)
    {
        string url = site + "/#id=" + id + "&senha=" + Uri.EscapeDataString(password);
        OpenWindow(url);
    }

    void OpenWindow(string url)
    {
        if (IsAdmin)
        {
            // O navegador nao deve rodar como administrador: quem abre e o Explorer.
            string shortcut = Path.Combine(settings.Folder, "abrir.url");
            File.WriteAllText(shortcut, "[InternetShortcut]\r\nURL=" + url + "\r\n");
            Process.Start("explorer.exe", "\"" + shortcut + "\"");
            return;
        }
        try { Process.Start("msedge.exe", "--app=" + url); }
        catch (System.ComponentModel.Win32Exception)
        {
            try { Process.Start(url); }
            catch (System.ComponentModel.Win32Exception) { MessageBox.Show(this, "Não consegui abrir o navegador. Acesse: " + site); }
        }
    }

    public void Ui(MethodInvoker action)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(action);
    }

    public static readonly bool IsAdmin = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    // So a propria pessoa pode liberar: o Windows ainda pede a confirmacao dela.
    public void Elevate()
    {
        if (IsAdmin) return;
        string resume = Path.Combine(settings.Folder, "retomar.txt");
        File.WriteAllText(resume, link.Password);
        var start = new ProcessStartInfo(Application.ExecutablePath,
            "--servidor \"" + site + "\" --pasta \"" + settings.Folder.TrimEnd('\\') + "\" --espera " + Process.GetCurrentProcess().Id);
        start.Verb = "runas";
        try { Process.Start(start); }
        catch (System.ComponentModel.Win32Exception) { File.Delete(resume); return; } // a pessoa recusou
        Close();
    }

    // Instala (ou remove) o serviço que dá o controle total. Precisa do "Sim" do Windows,
    // que só a pessoa na máquina pode dar.
    void ToggleService()
    {
        bool installed = Service.Installed();
        var start = new ProcessStartInfo(Application.ExecutablePath,
            (installed ? "--remover-servico" : "--instalar-servico")
            + " --servidor \"" + site + "\" --pasta \"" + settings.Folder.TrimEnd('\\') + "\"");
        start.Verb = "runas";
        Process p;
        try { p = Process.Start(start); }
        catch (System.ComponentModel.Win32Exception) { return; } // a pessoa recusou
        if (installed)
        {
            MessageBox.Show(this, "Removendo o acesso total. Esta janela vai fechar; abra o Viral X Remoto de novo quando precisar.", "Viral X Remoto");
            Close();
            return;
        }
        new Thread(delegate()
        {
            try { p.WaitForExit(60000); } catch { }
            Ui(delegate { Close(); });
        }) { IsBackground = true }.Start();
    }

    public void SetIdForCamera(string id) { myId = id; }

    public void SetId(string id) { idLabel.Text = id.Substring(0, 3) + " " + id.Substring(3, 3) + " " + id.Substring(6); }
    public void SetStatus(string text, Color color) { status.Text = text; status.ForeColor = color; }
    public void SetPassword(string p) { passLabel.Text = p; }

    void RefreshFixed()
    {
        fixedButton.Text = settings.HasFixedPassword ? "Desligar acesso sem ninguém presente" : "Permitir acesso sem ninguém presente...";
        startup.Visible = settings.HasFixedPassword;
    }

    void ToggleFixedPassword()
    {
        if (settings.HasFixedPassword)
        {
            settings.SetFixedPassword(null);
            startup.Checked = false;
        }
        else
        {
            using (var d = new PasswordDialog())
                if (d.ShowDialog(this) == DialogResult.OK) settings.SetFixedPassword(d.Value);
        }
        RefreshFixed();
    }

    void SetStartup(bool on)
    {
        try
        {
            if (!on) { File.Delete(shortcut); return; }
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object s = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { shortcut });
            s.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, s, new object[] { Application.ExecutablePath });
            s.GetType().InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, s, null);
        }
        catch (Exception ex) { MessageBox.Show("Não consegui mudar a inicialização: " + ex.Message); }
    }

    public void Ask(Action<bool> answer)
    {
        CloseQuestion();
        var f = new Form();
        f.Text = "Pedido de acesso";
        f.FormBorderStyle = FormBorderStyle.FixedDialog;
        f.ControlBox = false;
        f.TopMost = true;
        f.StartPosition = FormStartPosition.CenterScreen;
        Theme.Window(f, 400, 190);
        f.Controls.Add(Theme.Label("Permitir o controle deste computador?", 12.5f, Theme.Text, 22, 20, 360, 28, true));
        f.Controls.Add(Theme.Label("Quem se conectar verá a sua tela, usará o mouse e o teclado e poderá enviar arquivos. Só aceite se você pediu este atendimento.", 9.5f, Theme.Muted, 24, 56, 352, 56, false));
        var no = Theme.Button("Recusar", Theme.Panel, Theme.Text, 24, 130, 168, 38);
        var yes = Theme.Button("Permitir", Theme.Teal, Theme.Bg, 208, 130, 168, 38);
        f.Controls.Add(no);
        f.Controls.Add(yes);
        var timer = new System.Windows.Forms.Timer();
        timer.Interval = 40000;
        Action<bool> done = delegate(bool ok) { timer.Dispose(); CloseQuestion(); answer(ok); };
        no.Click += delegate { done(false); };
        yes.Click += delegate { done(true); };
        timer.Tick += delegate { done(false); };
        question = f;
        f.Show();
        f.ActiveControl = no;
        f.Activate();
        timer.Start();
        f.FormClosed += delegate { timer.Dispose(); };
    }

    public void CloseQuestion()
    {
        Form f = question;
        question = null;
        if (f != null) f.Close();
    }

    // Devolve false quando a imagem chegou mas a pessoa ainda nao aceitou ver.
    public bool ShowCamera(byte[] jpeg)
    {
        Presence();
        if (jpeg.Length == 0) { presence.NoCamera(); return true; }
        if (!presence.See) { presence.Waiting(); return false; }
        presence.Frame(jpeg);
        return true;
    }

    public void PlayVoice(byte[] pcm)
    {
        Presence();
        if (!presence.Hear) return;
        if (speaker == null) speaker = new Speaker();
        speaker.Play(pcm);
    }

    void Presence()
    {
        if (presence != null) return;
        presence = new PresenceWindow(link.Chat, ShareMedia, Elevate, UpdateSound, SendFileFromHost, link.EndSession, ShowBanner);
        presence.Show();
    }

    public void OpenPresence() { Presence(); }

    // O atendente pediu (ou parou de pedir) o som deste computador.
    public void SoundRequested(bool on)
    {
        soundWanted = on;
        Presence();
        if (on) presence.AddChat("Sistema", "O atendente quer ouvir o som deste computador. Marque \"Deixar ouvir o som deste PC\" para permitir.");
        UpdateSound();
    }

    // So captura e envia o som quando o atendente pediu E a pessoa marcou a permissao.
    public void UpdateSound()
    {
        bool go = soundWanted && presence != null && presence.Sound;
        if (go && sysAudio == null) sysAudio = new SystemAudio(link.SendSound);
        else if (!go && sysAudio != null) { sysAudio.Dispose(); sysAudio = null; }
    }

    public void ShowChat(string text)
    {
        Presence();
        presence.AddChat("Fagner", text);
        System.Media.SystemSounds.Asterisk.Play();
    }

    // A propria pessoa pediu para mostrar camera/microfone: abre a pagina no computador dela.
    void ShareMedia()
    {
        link.AllowCamera(delegate(string token) { Ui(delegate { OpenWindow(site + "/camera#id=" + myId + "&t=" + token); }); });
    }

    // A pessoa na maquina escolhe um arquivo para enviar a quem esta atendendo (o painel baixa).
    public void SendFileFromHost()
    {
        using (var d = new OpenFileDialog())
        {
            d.Title = "Enviar arquivo para quem está atendendo";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            link.SendFileToPanel(d.FileName, delegate(string s) { Ui(delegate { if (presence != null) presence.FileStatus(s); }); });
        }
    }

    public void ClosePresence()
    {
        soundWanted = false;
        if (sysAudio != null) { sysAudio.Dispose(); sysAudio = null; }
        if (presence != null) { presence.Close(); presence = null; }
        if (speaker != null) { speaker.Dispose(); speaker = null; }
    }

    public void ShowBanner(bool on)
    {
        if (on && banner == null)
        {
            banner = new Banner(delegate { link.EndSession(); });
            banner.Show();
        }
        else if (!on && banner != null)
        {
            banner.Close();
            banner = null;
        }
    }
}

class Banner : Form
{
    public Banner(MethodInvoker end)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Theme.Window(this, 440, 40);
        BackColor = Theme.Panel;
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top);
        Controls.Add(Theme.Label("●  Seu computador está sendo controlado", 9.5f, Theme.Gold, 12, 11, 330, 22, true));
        var b = Theme.Button("Encerrar", Color.FromArgb(220, 80, 60), Color.White, 346, 6, 86, 28);
        b.Click += delegate { end(); };
        Controls.Add(b);
    }

    protected override bool ShowWithoutActivation { get { return true; } }
}

class PasswordDialog : Form
{
    public string Value;

    public PasswordDialog()
    {
        Text = "Acesso sem ninguém presente";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Theme.Window(this, 360, 210);
        Controls.Add(Theme.Label("Quem tiver esta senha e o ID poderá controlar o computador sem ninguém clicar em Permitir. Mínimo de 10 caracteres.", 9.5f, Theme.Muted, 20, 14, 320, 56, false));
        var a = Box(78);
        var b = Box(114);
        var ok = Theme.Button("Criar senha", Theme.Teal, Theme.Bg, 20, 158, 320, 36);
        ok.Click += delegate
        {
            if (a.Text.Length < 10 || a.Text != b.Text) { MessageBox.Show("As senhas precisam ser iguais e ter 10 caracteres ou mais."); return; }
            Value = a.Text;
            DialogResult = DialogResult.OK;
        };
        Controls.Add(ok);
        AcceptButton = ok;
    }

    TextBox Box(int y)
    {
        var t = new TextBox();
        t.UseSystemPasswordChar = true;
        t.SetBounds(20, y, 320, 26);
        Controls.Add(t);
        return t;
    }
}

// Conversa com o servidor e cuida da sessao de controle.
class Link
{
    readonly Uri uri;
    readonly Settings settings;
    readonly MainForm form;
    readonly Input input = new Input();
    readonly object sendLock = new object();
    readonly AutoResetEvent ack = new AutoResetEvent(false);

    volatile ClientWebSocket ws;
    volatile bool running = true, controlling;
    volatile int identified = -1; // sessao em que a senha foi aceita
    volatile int session;          // muda a cada entrada/saida; invalida respostas atrasadas
    volatile int screenIndex, quality = 60, maxWidth = 1600;
    volatile bool refresh;
    int failures;
    DateTime blockedUntil = DateTime.MinValue;
    readonly Queue<int> inFlight = new Queue<int>(); // tamanho de cada imagem ainda sem resposta
    int inFlightBytes;
    bool cameraNotice;
    FileStream upload;
    long uploadLeft;
    volatile bool sending;
    readonly AutoResetEvent downloadAck = new AutoResetEvent(false);
    System.Threading.Timer heartbeat;
    int lastHeard;

    public string Password { get; private set; }

    public Link(string server, Settings settings, MainForm form)
    {
        string url = server.TrimEnd('/').Replace("https://", "wss://").Replace("http://", "ws://");
        uri = new Uri(url + "/computador");
        this.settings = settings;
        this.form = form;
        Password = NewPassword();
        string resume = Path.Combine(settings.Folder, "retomar.txt");
        if (File.Exists(resume))
        {
            if (MainForm.IsAdmin && DateTime.UtcNow - File.GetLastWriteTimeUtc(resume) < TimeSpan.FromMinutes(2))
                Password = File.ReadAllText(resume).Trim();
            File.Delete(resume);
        }
    }

    static string NewPassword()
    {
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789"; // sem letras que se confundem
        var sb = new StringBuilder();
        foreach (byte b in Settings.Random(8)) sb.Append(chars[b % chars.Length]);
        return sb.ToString();
    }

    readonly Queue<Action> inputQ = new Queue<Action>();
    readonly AutoResetEvent inputReady = new AutoResetEvent(false);

    public void Start()
    {
        new Thread(Loop) { IsBackground = true }.Start();
        new Thread(Video) { IsBackground = true }.Start();
        new Thread(InputPump) { IsBackground = true }.Start();
        heartbeat = new System.Threading.Timer(delegate { Beat(); }, null, 25000, 25000);
    }

    void Enqueue(Action a) { lock (inputQ) inputQ.Enqueue(a); inputReady.Set(); }

    // O mouse e o teclado saem sempre por aqui, numa thread que acompanha a tela atual do
    // Windows (normal, bloqueio ou a confirmacao escura). Como sistema, alcanca todas elas.
    void InputPump()
    {
        while (running)
        {
            inputReady.WaitOne(100);
            Desktop.Follow();
            while (true)
            {
                Action a;
                lock (inputQ) { if (inputQ.Count == 0) break; a = inputQ.Dequeue(); }
                try { a(); } catch { }
            }
        }
    }

    // Sinal de vida: se o servidor ficar mudo por mais de um minuto, reconecta.
    void Beat()
    {
        ClientWebSocket s = ws;
        if (s == null) return;
        if (Environment.TickCount - lastHeard > 70000) s.Abort();
        else Send("ping");
    }

    public void Stop()
    {
        running = false;
        End();
        ClientWebSocket s = ws;
        if (s != null) s.Abort();
    }

    void Loop()
    {
        var buffer = new byte[256 * 1024];
        while (running)
        {
            try
            {
                using (var s = new ClientWebSocket())
                {
                    s.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
                    s.ConnectAsync(uri, CancellationToken.None).Wait();
                    lastHeard = Environment.TickCount;
                    ws = s;
                    Send("registrar\n" + settings.Secret);
                    var message = new MemoryStream();
                    while (running)
                    {
                        WebSocketReceiveResult r = s.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None).Result;
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        lastHeard = Environment.TickCount;
                        message.Write(buffer, 0, r.Count);
                        if (message.Length > 1024 * 1024) break;
                        if (!r.EndOfMessage) continue;
                        string text = Encoding.UTF8.GetString(message.ToArray());
                        message.SetLength(0);
                        try { Handle(text); }
                        catch (FormatException) { }
                        catch (IndexOutOfRangeException) { }
                    }
                }
            }
            catch (AggregateException) { }
            catch (WebSocketException) { }
            catch (ObjectDisposedException) { }
            ws = null;
            End();
            if (!running) break;
            form.Ui(delegate { form.SetStatus("Sem conexão com o servidor. Tentando de novo...", Theme.Gold); });
            Thread.Sleep(3000);
        }
    }

    void Send(string text) { Send(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text); }

    void Send(byte[] data, WebSocketMessageType type)
    {
        ClientWebSocket s = ws;
        if (s == null) return;
        lock (sendLock)
        {
            try { s.SendAsync(new ArraySegment<byte>(data), type, true, CancellationToken.None).Wait(); }
            catch (AggregateException) { s.Abort(); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { s.Abort(); }
        }
    }

    public void Chat(string text)
    {
        if (controlling) ThreadPool.QueueUserWorkItem(delegate { Send("chat\n" + text); });
    }

    // Libera, so para esta sessao, a pagina de camera deste computador.
    public void AllowCamera(Action<string> ready)
    {
        if (!controlling) return;
        string token = BitConverter.ToString(Settings.Random(16)).Replace("-", "").ToLowerInvariant();
        ThreadPool.QueueUserWorkItem(delegate { Send("#camera\n" + token); ready(token); });
    }

    // Encerrar pelo botao da faixa: avisa o painel e troca a senha.
    public void EndSession()
    {
        // Envia fora da thread da janela: esperar o envio nela trava o app.
        ThreadPool.QueueUserWorkItem(delegate { Send("fim\nO outro computador encerrou o atendimento."); });
        End();
    }

    void End()
    {
        session++;
        bool was = controlling;
        controlling = false;
        Enqueue(delegate { input.ReleaseAll(); });
        lock (input)
        {
            if (upload != null) { upload.Dispose(); upload = null; }
        }
        if (was)
        {
            ThreadPool.QueueUserWorkItem(delegate { Send("#camera\n"); });
            Password = NewPassword();
            string p = Password;
            form.Ui(delegate { form.ShowBanner(false); form.SetPassword(p); form.SetStatus("Pronto para receber atendimento.", Theme.Teal); });
        }
        form.Ui(delegate { form.CloseQuestion(); form.ClosePresence(); });
        ack.Set();
    }

    void Handle(string msg)
    {
        string[] p = msg.Split(new[] { '\n' }, 2);
        string arg = p.Length > 1 ? p[1] : "";
        switch (p[0])
        {
            case "@id":
                form.Ui(delegate { form.SetIdForCamera(arg); form.SetId(arg); form.SetStatus("Pronto para receber atendimento.", Theme.Teal); });
                return;
            case "@entrou": End(); return;
            case "@saiu": End(); return;
            case "auth": Authenticate(arg); return;
        }
        // Camera e voz: so depois da senha certa, ja enquanto a pessoa decide se permite.
        if (p[0] == "cam" || p[0] == "voz")
        {
            if (identified != session || arg.Length > 200000) return;
            byte[] media = Convert.FromBase64String(arg);
            int current = session;
            bool camera = p[0] == "cam";
            form.Ui(delegate
            {
                if (current != session || identified != current) return;
                if (!camera) { form.PlayVoice(media); return; }
                bool seen = form.ShowCamera(media);
                if (!seen && !cameraNotice) ThreadPool.QueueUserWorkItem(delegate { Send("aviso\nSua câmera está chegando. Falta a pessoa marcar \"Aceito ver a câmera\"."); });
                if (seen && cameraNotice) ThreadPool.QueueUserWorkItem(delegate { Send("aviso\n"); });
                cameraNotice = !seen;
            });
            return;
        }
        // Daqui para baixo so vale depois de autorizado.
        if (!controlling) return;
        string[] a = arg.Split(' ');
        switch (p[0])
        {
            case "ack":
                lock (inFlight) { if (inFlight.Count > 0) inFlightBytes -= inFlight.Dequeue(); }
                ack.Set();
                break;
            case "move":
            {
                double mx = Number(a[0]), my = Number(a[1]);
                Enqueue(delegate { input.Move(Bounds(), mx, my); });
                break;
            }
            case "down":
            case "up":
            {
                bool down = p[0] == "down";
                int btn = int.Parse(a[0]);
                double bx = Number(a[1]), by = Number(a[2]);
                Enqueue(delegate
                {
                    input.Move(Bounds(), bx, by);
                    if (down && Input.OnPrivateWindow(true)) return;
                    input.Button(btn, down);
                });
                break;
            }
            case "wheel":
            {
                int dx = int.Parse(a[0]), dy = int.Parse(a[1]);
                Enqueue(delegate { input.Wheel(dx, dy); });
                break;
            }
            case "keydown":
            {
                int vk = int.Parse(a[0]);
                Enqueue(delegate { if (!Input.OnPrivateWindow(false)) input.Key(vk, true); });
                break;
            }
            case "keyup":
            {
                int vk = int.Parse(a[0]);
                Enqueue(delegate { input.Key(vk, false); });
                break;
            }
            case "text":
            {
                string t = arg;
                Enqueue(delegate { if (!Input.OnPrivateWindow(false)) input.Text(t); });
                break;
            }
            case "ferramenta":
                if (MainForm.IsAdmin) OpenTool(arg);
                break;
            case "chat":
                string line = arg.Length > 1000 ? arg.Substring(0, 1000) : arg;
                form.Ui(delegate { if (controlling) form.ShowChat(line); });
                break;
            case "screen": screenIndex = int.Parse(arg); refresh = true; break;
            case "quality":
                quality = Math.Max(20, Math.Min(90, int.Parse(a[0])));
                maxWidth = Math.Max(800, Math.Min(3840, int.Parse(a[1])));
                refresh = true;
                break;
            case "arquivo": StartFile(arg); break;
            case "parte": FilePart(Convert.FromBase64String(arg)); break;
            case "okparte": downloadAck.Set(); break;
            // O painel pediu um arquivo: abre a janela de escolher aqui; so vai o que for escolhido.
            case "pegar": form.Ui(delegate { if (controlling) form.SendFileFromHost(); }); break;
            case "somligar": form.Ui(delegate { if (controlling) form.SoundRequested(true); }); break;
            case "somdesligar": form.Ui(delegate { form.SoundRequested(false); }); break;
        }
    }

    // Envia um pedaco do som deste computador para o painel (PCM 16 kHz mono).
    public void SendSound(byte[] pcm)
    {
        if (controlling) Send("som\n" + Convert.ToBase64String(pcm));
    }

    // ---------- arquivo enviado deste computador para o painel ----------

    public void SendFileToPanel(string path, Action<string> progress)
    {
        if (!controlling) { progress("Conecte um atendimento primeiro."); return; }
        if (sending) { progress("Aguarde o envio atual terminar."); return; }
        ThreadPool.QueueUserWorkItem(delegate { DoSendFile(path, progress); });
    }

    void DoSendFile(string path, Action<string> progress)
    {
        sending = true;
        int mine = session;
        try
        {
            var info = new FileInfo(path);
            long size = info.Length;
            if (size > 200L * 1024 * 1024) { progress("Arquivo maior que 200 MB."); return; }
            downloadAck.Reset();
            Send("baixar\n" + size + " " + info.Name);
            if (!WaitAck(mine)) { progress("Envio interrompido."); return; }
            using (var fs = File.OpenRead(path))
            {
                var buf = new byte[48 * 1024];
                long sent = 0;
                int n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                {
                    if (!controlling || session != mine) { progress("Envio interrompido."); return; }
                    Send("pedaco\n" + Convert.ToBase64String(buf, 0, n));
                    sent += n;
                    progress("Enviando " + (size == 0 ? 100 : sent * 100 / size) + "%");
                    if (!WaitAck(mine)) { progress("Envio interrompido."); return; }
                }
            }
            progress("Arquivo enviado.");
        }
        catch (Exception) { progress("Não consegui enviar o arquivo."); }
        finally { sending = false; }
    }

    // Espera a confirmacao de cada pedaco; desiste se o atendimento acabar.
    bool WaitAck(int mine)
    {
        while (controlling && session == mine)
            if (downloadAck.WaitOne(500)) return true;
        return false;
    }

    // Com o controle total liberado, abre ferramentas do Windows ja como administrador.
    static void OpenTool(string name)
    {
        string file = name == "powershell" ? "powershell.exe" : name == "dispositivos" ? "devmgmt.msc" : name == "programas" ? "appwiz.cpl" : null;
        if (file == null) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    void Authenticate(string given)
    {
        if (controlling) return;
        if (DateTime.UtcNow < blockedUntil) { Send("erro\nMuitas tentativas. Aguarde 5 minutos."); return; }
        bool isFixed = settings.MatchesFixed(given);
        bool isOnce = Settings.Same(Encoding.UTF8.GetBytes(given.Trim().ToLowerInvariant()), Encoding.UTF8.GetBytes(Password));
        if (!isFixed && !isOnce)
        {
            if (++failures >= 5) { blockedUntil = DateTime.UtcNow.AddMinutes(5); failures = 0; }
            Thread.Sleep(1000);
            Send("erro\nSenha incorreta.");
            return;
        }
        failures = 0;
        identified = session;
        if (isFixed) { Begin(); return; }
        int asked = session;
        Send("aguarde");
        form.Ui(delegate
        {
            form.Ask(delegate(bool ok)
            {
                if (session != asked) return;
                if (ok) Begin();
                else
                {
                    identified = -1;
                    form.ClosePresence();
                    ThreadPool.QueueUserWorkItem(delegate { Send("erro\nO acesso foi recusado."); });
                }
            });
        });
    }

    void Begin()
    {
        screenIndex = 0;
        ack.Reset(); // o primeiro quadro so sai depois do "ok"
        ClearInFlight();
        cameraNotice = false;
        controlling = true;
        refresh = true;
        form.Ui(delegate { form.ShowBanner(true); form.OpenPresence(); form.SetStatus("Atendimento em andamento.", Theme.Gold); });
        int screens = Screen.AllScreens.Length;
        ThreadPool.QueueUserWorkItem(delegate
        {
            Send("ok\n" + screens);
            Send("admin\n" + (MainForm.IsAdmin ? "1" : "0"));
        });
    }

    static double Number(string s)
    {
        double v = double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        return Math.Max(0, Math.Min(1, v));
    }

    Rectangle Bounds()
    {
        Screen[] all = Screen.AllScreens;
        return all[Math.Max(0, Math.Min(all.Length - 1, screenIndex))].Bounds;
    }

    // ---------- arquivos recebidos (vao para Area de Trabalho\Recebidos Viral X) ----------

    void StartFile(string arg)
    {
        int p = arg.IndexOf(' ');
        long size = long.Parse(arg.Substring(0, p));
        string name = arg.Substring(p + 1);
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim().TrimEnd('.');
        if (name.Length == 0 || size < 0 || size > 200L * 1024 * 1024) return;

        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Recebidos Viral X");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name);
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + " (" + i + ")" + Path.GetExtension(name));
        lock (input)
        {
            if (upload != null) upload.Dispose();
            upload = new FileStream(path, FileMode.CreateNew);
            uploadLeft = size;
        }
        FilePart(new byte[0]);
    }

    void FilePart(byte[] data)
    {
        lock (input)
        {
            if (upload == null || data.Length > uploadLeft) return;
            upload.Write(data, 0, data.Length);
            uploadLeft -= data.Length;
            if (uploadLeft == 0) { upload.Dispose(); upload = null; }
        }
        ThreadPool.QueueUserWorkItem(delegate { Send("recebido"); });
    }

    // ---------- video ----------

    void ClearInFlight()
    {
        lock (inFlight) { inFlight.Clear(); inFlightBytes = 0; }
    }

    // Deixa algumas imagens "no caminho" sem esperar a resposta de cada uma.
    bool RoomToSend()
    {
        lock (inFlight) return inFlight.Count == 0 || (inFlight.Count < 12 && inFlightBytes < 220 * 1024);
    }

    // Manda so os pedacos que mudaram.
    void Video()
    {
        ImageCodecInfo jpeg = null;
        foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
            if (c.MimeType == "image/jpeg") jpeg = c;

        byte[] previous = null;
        int prevW = 0, prevH = 0;
        bool warned = false;
        int stalled = 0;
        while (running)
        {
            if (!controlling) { previous = null; Thread.Sleep(150); continue; }
            if (!RoomToSend())
            {
                if (!ack.WaitOne(100) && (stalled += 100) >= 5000) { ClearInFlight(); refresh = true; stalled = 0; }
                continue;
            }
            stalled = 0;
            int started = Environment.TickCount;
            Desktop.Follow();
            try
            {
                using (Bitmap frame = Capture())
                {
                    warned = false;
                    byte[] pixels = Pixels(frame);
                    bool full = refresh || previous == null || prevW != frame.Width || prevH != frame.Height;
                    refresh = false;
                    List<Rectangle> areas = full ? new List<Rectangle> { new Rectangle(0, 0, frame.Width, frame.Height) }
                                                 : Changed(previous, pixels, frame.Width, frame.Height);
                    previous = pixels;
                    prevW = frame.Width;
                    prevH = frame.Height;
                    if (areas.Count == 0)
                    {
                        Thread.Sleep(25);
                        continue;
                    }
                    foreach (Rectangle area in areas)
                    {
                        byte[] data = Encode(frame, area, jpeg);
                        lock (inFlight) { inFlight.Enqueue(data.Length); inFlightBytes += data.Length; }
                        Send(data, WebSocketMessageType.Binary);
                    }
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                if (!warned) Send("aviso\nTela indisponível: o outro computador está bloqueado ou pedindo permissão de administrador.");
                warned = true;
                Thread.Sleep(1000);
                continue;
            }
            int spent = Environment.TickCount - started;
            if (spent < 33) Thread.Sleep(33 - spent);
        }
    }

    Bitmap Capture()
    {
        Rectangle r = Bounds();
        var full = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
        try
        {
            using (Graphics g = Graphics.FromImage(full))
            {
                g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                input.DrawCursor(g, r);
            }
        }
        catch { full.Dispose(); throw; }
        int w = Math.Min(maxWidth, r.Width);
        if (w == r.Width) return full;
        int h = (int)((long)r.Height * w / r.Width);
        var small = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        using (full)
        using (Graphics g = Graphics.FromImage(small))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(full, 0, 0, w, h);
        }
        return small;
    }

    static byte[] Pixels(Bitmap b)
    {
        BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var bytes = new byte[d.Stride * d.Height];
        Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
        b.UnlockBits(d);
        return bytes;
    }

    static List<Rectangle> Changed(byte[] a, byte[] b, int w, int h)
    {
        const int T = 64;
        var rects = new List<Rectangle>();
        int area = 0;
        for (int ty = 0; ty < h; ty += T)
        {
            int rows = Math.Min(T, h - ty), start = -1;
            for (int tx = 0; tx < w + T; tx += T)
            {
                bool dirty = tx < w && Differs(a, b, w, tx, ty, Math.Min(T, w - tx), rows);
                if (dirty && start < 0) start = tx;
                if (dirty || start < 0) continue;
                var r = Rectangle.FromLTRB(start, ty, Math.Min(tx, w), ty + rows);
                start = -1;
                area += r.Width * r.Height;
                int above = rects.FindIndex(q => q.X == r.X && q.Width == r.Width && q.Bottom == r.Y);
                if (above >= 0) rects[above] = Rectangle.Union(rects[above], r);
                else rects.Add(r);
            }
        }
        // Muita coisa mudou: uma imagem so sai mais barata.
        if (rects.Count > 8 || area > w * h / 2)
        {
            Rectangle all = rects[0];
            foreach (Rectangle r in rects) all = Rectangle.Union(all, r);
            rects.Clear();
            rects.Add(all);
        }
        return rects;
    }

    static bool Differs(byte[] a, byte[] b, int w, int x, int y, int width, int height)
    {
        for (int row = y; row < y + height; row++)
        {
            int i = (row * w + x) * 4, end = i + width * 4;
            for (; i < end; i += 4)
                if (BitConverter.ToInt32(a, i) != BitConverter.ToInt32(b, i)) return true;
        }
        return false;
    }

    // Formato: x, y, largura total, altura total (2 bytes cada) e depois o JPEG.
    byte[] Encode(Bitmap frame, Rectangle area, ImageCodecInfo jpeg)
    {
        using (var ms = new MemoryStream())
        using (var ep = new EncoderParameters(1))
        using (Bitmap part = frame.Clone(area, frame.PixelFormat))
        {
            foreach (int v in new[] { area.X, area.Y, frame.Width, frame.Height })
            {
                ms.WriteByte((byte)(v >> 8));
                ms.WriteByte((byte)v);
            }
            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
            part.Save(ms, jpeg, ep);
            return ms.ToArray();
        }
    }
}

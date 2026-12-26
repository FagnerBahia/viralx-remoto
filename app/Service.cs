// Serviço do Windows do Viral X Remoto.
// Ele faz o programa ligar junto com o computador e rodar como "sistema", na sessão de
// quem está usando. Rodando como sistema, o programa consegue mostrar e controlar também
// a tela de login, a tela de bloqueio e a confirmação do Windows (aquela tela escura do UAC) —
// que um programa comum não alcança.
//
// Nada disso dispensa o consentimento: instalar o serviço exige a confirmação de administrador
// de quem está na máquina, o acesso sem ninguém presente continua dependendo da senha fixa que
// a pessoa criou, e o atendimento normal continua pedindo "Permitir".
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;

static class Service
{
    public const string Name = "ViralXRemoto";
    public static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ViralXRemoto");

    static string ExePath { get { return Process.GetCurrentProcess().MainModule.FileName; } }

    // ---------- rodar como serviço (o Windows é quem chama) ----------
    public static void Run(string server) { ServiceBase.Run(new Svc(server)); }

    class Svc : ServiceBase
    {
        readonly string server;
        volatile bool stop;
        public Svc(string server) { this.server = server; ServiceName = Name; CanShutdown = true; }
        protected override void OnStart(string[] a) { new Thread(Loop) { IsBackground = true }.Start(); }
        protected override void OnStop() { stop = true; Launcher.Kill(); }
        protected override void OnShutdown() { stop = true; Launcher.Kill(); }

        // Mantém sempre um "trabalhador" rodando na sessão ativa. Se a pessoa troca de usuário
        // ou o trabalhador fecha, abre outro. A troca para a tela escura do Windows não muda a
        // sessão: o próprio trabalhador acompanha isso por dentro.
        void Loop()
        {
            uint current = 0xFFFFFFFF;
            while (!stop)
            {
                try
                {
                    uint s = Launcher.ActiveSession();
                    if (s == 0xFFFFFFFF) current = 0xFFFFFFFF;
                    else if (s != current || !Launcher.Alive())
                    {
                        Launcher.Kill();
                        string cmd = "\"" + Path.Combine(Dir, "ViralXRemoto.exe") + "\" --trabalhador"
                            + " --servidor \"" + server + "\" --pasta \"" + Dir + "\"";
                        if (Launcher.Start(s, cmd)) current = s;
                    }
                }
                catch { }
                for (int i = 0; i < 10 && !stop; i++) Thread.Sleep(200);
            }
        }
    }

    // ---------- instalar / remover (precisa de administrador) ----------
    public static bool Installed()
    {
        IntPtr scm = Scm.OpenSCManager(null, null, 0x0001);
        if (scm == IntPtr.Zero) return false;
        IntPtr svc = Scm.OpenService(scm, Name, 0x0004);
        bool yes = svc != IntPtr.Zero;
        if (yes) Scm.CloseServiceHandle(svc);
        Scm.CloseServiceHandle(scm);
        return yes;
    }

    public static string Install(string server, string fromFolder)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            Log("instalando; origem=" + fromFolder + "; exe=" + ExePath);
            File.Copy(ExePath, Path.Combine(Dir, "ViralXRemoto.exe"), true);
            CopyIfExists(fromFolder, "computador.txt");
            CopyIfExists(fromFolder, "senha-fixa.txt");

            Remove();

            IntPtr scm = Scm.OpenSCManager(null, null, 0xF003F);
            if (scm == IntPtr.Zero) return "sem acesso ao gerenciador de serviços (erro " + Marshal.GetLastWin32Error() + ")";
            string bin = "\"" + Path.Combine(Dir, "ViralXRemoto.exe") + "\" --servico --servidor \"" + server + "\"";
            IntPtr svc = Scm.CreateService(scm, Name, "Viral X Remoto",
                0xF01FF, 0x10, 2, 1, bin, null, IntPtr.Zero, null, null, null);
            if (svc == IntPtr.Zero)
            {
                int e = Marshal.GetLastWin32Error();
                Scm.CloseServiceHandle(scm);
                Log("CreateService falhou err=" + e);
                return "não criei o serviço (erro " + e + ")";
            }
            bool started = Scm.StartService(svc, 0, null);
            int se = Marshal.GetLastWin32Error();
            Scm.CloseServiceHandle(svc);
            Scm.CloseServiceHandle(scm);
            Log("criado; iniciou=" + started + " err=" + se);
            return started ? null : "o serviço foi criado mas não iniciou (erro " + se + ")";
        }
        catch (Exception ex) { Log("ERRO " + ex); return ex.Message; }
    }

    public static string Uninstall()
    {
        try { Remove(); return null; }
        catch (Exception ex) { return ex.Message; }
    }

    static void Log(string m)
    {
        try { File.AppendAllText(Path.Combine(Dir, "instalar-log.txt"), DateTime.Now + "  " + m + "\r\n"); }
        catch { }
    }

    static void Remove()
    {
        IntPtr scm = Scm.OpenSCManager(null, null, 0xF003F);
        if (scm == IntPtr.Zero) return;
        IntPtr svc = Scm.OpenService(scm, Name, 0xF01FF);
        if (svc != IntPtr.Zero)
        {
            var st = new Scm.STATUS();
            Scm.ControlService(svc, 1, ref st);
            for (int i = 0; i < 25; i++) Thread.Sleep(200);
            Scm.DeleteService(svc);
            Scm.CloseServiceHandle(svc);
        }
        Scm.CloseServiceHandle(scm);
    }

    static void CopyIfExists(string folder, string file)
    {
        try
        {
            string s = Path.Combine(folder, file);
            if (File.Exists(s)) File.Copy(s, Path.Combine(Dir, file), true);
        }
        catch { }
    }
}

// Abre o trabalhador como "sistema" dentro da sessão de quem está usando o computador.
static class Launcher
{
    [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr tok);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr tok, uint access, IntPtr attr, int imp, int type, out IntPtr dup);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr tok, int cls, ref uint val, int len);
    [DllImport("userenv.dll", SetLastError = true)] static extern bool CreateEnvironmentBlock(out IntPtr env, IntPtr tok, bool inherit);
    [DllImport("userenv.dll")] static extern bool DestroyEnvironmentBlock(IntPtr env);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessAsUser(IntPtr tok, string app, string cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb;
        public string reserved, desktop, title;
        public int x, y, xs, ys, xcc, ycc, fill, flags;
        public short show, r2;
        public IntPtr r3, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public IntPtr proc, thread; public int pid, tid; }

    static IntPtr worker;

    public static uint ActiveSession() { return WTSGetActiveConsoleSessionId(); }

    public static bool Start(uint session, string cmd)
    {
        IntPtr tok, dup = IntPtr.Zero, env = IntPtr.Zero;
        if (!OpenProcessToken(GetCurrentProcess(), 0xF01FF, out tok)) return false;
        try
        {
            if (!DuplicateTokenEx(tok, 0xF01FF, IntPtr.Zero, 2, 1, out dup)) return false;
            uint s = session;
            SetTokenInformation(dup, 12, ref s, 4);
            uint flags = 0;
            if (CreateEnvironmentBlock(out env, dup, false)) flags = 0x400; else env = IntPtr.Zero;
            var si = new STARTUPINFO();
            si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
            si.desktop = "winsta0\\default";
            PROCESS_INFORMATION pi;
            if (!CreateProcessAsUser(dup, null, cmd, IntPtr.Zero, IntPtr.Zero, false, flags, env, null, ref si, out pi))
                return false;
            CloseHandle(pi.thread);
            worker = pi.proc;
            return true;
        }
        finally
        {
            if (env != IntPtr.Zero) DestroyEnvironmentBlock(env);
            if (dup != IntPtr.Zero) CloseHandle(dup);
            CloseHandle(tok);
        }
    }

    public static bool Alive()
    {
        if (worker == IntPtr.Zero) return false;
        return WaitForSingleObject(worker, 0) == 0x102;
    }

    public static void Kill()
    {
        if (worker == IntPtr.Zero) return;
        try { TerminateProcess(worker, 0); } catch { }
        CloseHandle(worker);
        worker = IntPtr.Zero;
    }
}

static class Scm
{
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr OpenSCManager(string machine, string db, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr OpenService(IntPtr scm, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr CreateService(IntPtr scm, string name, string display, uint access, uint type, uint start, uint error, string binPath, string group, IntPtr tag, string deps, string user, string pass);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool StartService(IntPtr svc, int argc, string[] argv);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool ControlService(IntPtr svc, uint control, ref STATUS status);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool DeleteService(IntPtr svc);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool CloseServiceHandle(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] public struct STATUS { public int type, state, accept, win32, specific, checkpoint, wait; }
}

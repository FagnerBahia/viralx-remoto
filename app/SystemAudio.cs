// Captura o som que o computador atendido esta tocando (WASAPI loopback) e entrega
// em PCM 16 kHz, mono, 16 bits — o mesmo formato que o painel ja sabe tocar.
// So roda enquanto a pessoa atendida permite (ver UpdateSound no App.cs).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

class SystemAudio : IDisposable
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        int GetBufferSize(out uint frames);
        int GetStreamLatency(out long latency);
        int GetCurrentPadding(out uint padding);
        int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        int GetMixFormat(out IntPtr format);
        int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        int Start();
        int Stop();
        int Reset();
        int SetEventHandle(IntPtr handle);
        int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        int GetBuffer(out IntPtr data, out uint frames, out uint flags, out long devPos, out long qpcPos);
        int ReleaseBuffer(uint framesRead);
        int GetNextPacketSize(out uint frames);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WAVEFORMATEX
    {
        public ushort wFormatTag, nChannels;
        public uint nSamplesPerSec, nAvgBytesPerSec;
        public ushort nBlockAlign, wBitsPerSample, cbSize;
    }

    const int SHARED = 0;
    const int LOOPBACK = 0x00020000;
    const int CLSCTX_ALL = 0x17;
    const uint SILENT = 2; // AUDCLNT_BUFFERFLAGS_SILENT

    readonly Action<byte[]> sink;
    volatile bool running;
    readonly Thread thread;

    public SystemAudio(Action<byte[]> sink)
    {
        this.sink = sink;
        running = true;
        thread = new Thread(Run) { IsBackground = true };
        thread.Start();
    }

    void Run()
    {
        IntPtr fmt = IntPtr.Zero;
        try
        {
            var enumr = (IMMDeviceEnumerator)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
            IMMDevice dev;
            if (enumr.GetDefaultAudioEndpoint(0, 0, out dev) != 0 || dev == null) return; // 0 = eRender, eConsole

            Guid iidClient = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
            object co;
            if (dev.Activate(ref iidClient, CLSCTX_ALL, IntPtr.Zero, out co) != 0 || co == null) return;
            var client = (IAudioClient)co;

            if (client.GetMixFormat(out fmt) != 0 || fmt == IntPtr.Zero) return;
            var wf = (WAVEFORMATEX)Marshal.PtrToStructure(fmt, typeof(WAVEFORMATEX));
            int srcRate = (int)wf.nSamplesPerSec;
            int ch = wf.nChannels < 1 ? 1 : wf.nChannels;
            int bits = wf.wBitsPerSample;
            int sampleBytes = bits / 8;
            int blockAlign = wf.nBlockAlign > 0 ? wf.nBlockAlign : ch * sampleBytes;
            bool isFloat = bits == 32; // formato de mixagem compartilhado: 32 bits = float
            if (srcRate <= 0 || sampleBytes <= 0) return;

            if (client.Initialize(SHARED, LOOPBACK, 2000000, 0, fmt, IntPtr.Zero) != 0) return; // 200 ms

            Guid iidCap = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
            object cc;
            if (client.GetService(ref iidCap, out cc) != 0 || cc == null) return;
            var cap = (IAudioCaptureClient)cc;

            client.Start();
            try
            {
                double step = srcRate / 16000.0; // quantas amostras de origem por amostra de saida
                double pos = 0;                   // posicao de leitura, com sobra guardada entre blocos
                var outBuf = new List<short>(4096);
                const int Flush = 960;            // ~60 ms a 16 kHz

                while (running)
                {
                    uint packet;
                    if (cap.GetNextPacketSize(out packet) != 0) break;
                    if (packet == 0) { Thread.Sleep(10); continue; }

                    IntPtr data; uint frames, flags; long dp, qp;
                    if (cap.GetBuffer(out data, out frames, out flags, out dp, out qp) != 0) break;
                    bool silent = (flags & SILENT) != 0 || data == IntPtr.Zero;

                    byte[] raw = null;
                    if (!silent && frames > 0)
                    {
                        raw = new byte[(int)frames * blockAlign];
                        Marshal.Copy(data, raw, 0, raw.Length);
                    }

                    while (pos < frames)
                    {
                        short s = 0;
                        if (raw != null)
                        {
                            int off = (int)pos * blockAlign;
                            float mono = 0;
                            for (int c = 0; c < ch; c++)
                            {
                                int so = off + c * sampleBytes;
                                float v;
                                if (isFloat) v = BitConverter.ToSingle(raw, so);
                                else if (sampleBytes == 2) v = BitConverter.ToInt16(raw, so) / 32768f;
                                else v = 0;
                                mono += v;
                            }
                            mono /= ch;
                            int si = (int)(mono * 32767);
                            s = (short)(si > 32767 ? 32767 : si < -32768 ? -32768 : si);
                        }
                        outBuf.Add(s);
                        pos += step;
                    }
                    pos -= frames; // guarda a sobra para o proximo bloco

                    cap.ReleaseBuffer(frames);

                    if (outBuf.Count >= Flush)
                    {
                        var pcm = outBuf.ToArray();
                        outBuf.Clear();
                        int peak = 0;
                        for (int i = 0; i < pcm.Length; i++) { int a = pcm[i] < 0 ? -pcm[i] : pcm[i]; if (a > peak) peak = a; }
                        if (peak > 200) // silencio: nao gasta banda a toa
                        {
                            var bytes = new byte[pcm.Length * 2];
                            Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);
                            try { sink(bytes); } catch { }
                        }
                    }
                }
            }
            finally { try { client.Stop(); } catch { } }
        }
        catch { /* sem som: segue sem travar o atendimento */ }
        finally { if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt); }
    }

    public void Dispose()
    {
        running = false;
        if (thread != null && thread.IsAlive) thread.Join(600);
    }
}

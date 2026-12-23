using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NothingOnWindows.Core;

internal sealed class AudioLoopbackCapture : IDisposable
{
    private const int Render = 0;
    private const int Multimedia = 1;
    private const uint Loopback = 0x20000;
    private const uint Silent = 0x2;
    private const uint ClassContextAll = 23;
    private static readonly Guid DeviceEnumeratorId = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid PcmSubFormat = new("00000001-0000-0010-8000-00AA00389B71");
    private static readonly Guid FloatSubFormat = new("00000003-0000-0010-8000-00AA00389B71");

    private readonly Action<float[], int, int> onSamples;
    private readonly CancellationTokenSource cancellation = new();
    private readonly Task worker;
    private int disposed;

    public AudioLoopbackCapture(Action<float[], int, int> onSamples)
    {
        this.onSamples = onSamples;
        worker = Task.Factory.StartNew(() => CaptureLoop(cancellation.Token), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        cancellation.Cancel();
        // Leave COM cleanup on the capture thread without blocking the window.
        _ = worker.ContinueWith(_ => cancellation.Dispose(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void CaptureLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try { CaptureDefaultOutput(token); }
            catch (Exception ex)
            {
                // An unplugged or unavailable output is normal. Retry as Windows updates its endpoints.
                Debug.WriteLine($"Audio loopback: {ex.Message}");
                if (token.WaitHandle.WaitOne(1000)) return;
            }
        }
    }

    private void CaptureDefaultOutput(CancellationToken token)
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        IAudioClient? audioClient = null;
        IAudioCaptureClient? captureClient = null;
        IntPtr mixFormat = IntPtr.Zero;
        bool started = false;
        try
        {
            enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(DeviceEnumeratorId, true)!)!;
            Check(enumerator.GetDefaultAudioEndpoint(Render, Multimedia, out device));
            string endpointId = ReadDeviceId(device);
            Guid audioClientId = typeof(IAudioClient).GUID;
            Check(device.Activate(ref audioClientId, ClassContextAll, IntPtr.Zero, out object audioInterface));
            audioClient = (IAudioClient)audioInterface;
            Check(audioClient.GetMixFormat(out mixFormat));
            AudioFormat format = AudioFormat.Read(mixFormat);
            // Shared-mode capture of the endpoint's system mix, with a 100 ms buffer.
            Check(audioClient.Initialize(0, Loopback, 1_000_000, 0, mixFormat, IntPtr.Zero));
            Guid captureClientId = typeof(IAudioCaptureClient).GUID;
            Check(audioClient.GetService(ref captureClientId, out object captureInterface));
            captureClient = (IAudioCaptureClient)captureInterface;
            if (token.IsCancellationRequested) return;
            Check(audioClient.Start());
            started = true;

            long lastEndpointCheck = Stopwatch.GetTimestamp();
            while (!token.IsCancellationRequested)
            {
                ReadPackets(captureClient, format, token);
                if (Stopwatch.GetElapsedTime(lastEndpointCheck) >= TimeSpan.FromSeconds(1))
                {
                    if (ReadDefaultDeviceId(enumerator) != endpointId) return;
                    lastEndpointCheck = Stopwatch.GetTimestamp();
                }
                if (token.WaitHandle.WaitOne(10)) return;
            }
        }
        finally
        {
            if (started) audioClient!.Stop();
            if (mixFormat != IntPtr.Zero) Marshal.FreeCoTaskMem(mixFormat);
            Release(captureClient);
            Release(audioClient);
            Release(device);
            Release(enumerator);
        }
    }

    private void ReadPackets(IAudioCaptureClient captureClient, AudioFormat format, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            Check(captureClient.GetNextPacketSize(out uint packetSize));
            if (packetSize == 0) return;
            Check(captureClient.GetBuffer(out IntPtr data, out uint frames, out uint flags, IntPtr.Zero, IntPtr.Zero));
            float[] samples;
            try { samples = format.ReadSamples(data, frames, (flags & Silent) != 0); }
            finally { Check(captureClient.ReleaseBuffer(frames)); }
            if (samples.Length > 0 && !token.IsCancellationRequested)
                onSamples(samples, format.SampleRate, format.Channels);
        }
    }

    private static string ReadDefaultDeviceId(IMMDeviceEnumerator enumerator)
    {
        Check(enumerator.GetDefaultAudioEndpoint(Render, Multimedia, out IMMDevice device));
        try { return ReadDeviceId(device); }
        finally { Release(device); }
    }

    private static string ReadDeviceId(IMMDevice device)
    {
        Check(device.GetId(out IntPtr id));
        try { return Marshal.PtrToStringUni(id)!; }
        finally { Marshal.FreeCoTaskMem(id); }
    }

    private static void Check(int result)
    {
        if (result < 0) Marshal.ThrowExceptionForHR(result, new IntPtr(-1));
    }

    private static void Release(object? value)
    {
        if (value != null) Marshal.ReleaseComObject(value);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatEx
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SampleRate;
        public uint AverageBytesPerSecond;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatExtensible
    {
        public WaveFormatEx Format;
        public ushort ValidBitsPerSample;
        public uint ChannelMask;
        public Guid SubFormat;
    }

    private readonly record struct AudioFormat(int SampleRate, int Channels, int BitsPerSample, bool FloatingPoint)
    {
        public static AudioFormat Read(IntPtr pointer)
        {
            var format = Marshal.PtrToStructure<WaveFormatEx>(pointer);
            Guid subFormat = format.FormatTag switch
            {
                1 => PcmSubFormat,
                3 => FloatSubFormat,
                0xfffe when format.ExtraSize >= 22 => Marshal.PtrToStructure<WaveFormatExtensible>(pointer).SubFormat,
                _ => Guid.Empty
            };
            bool floatingPoint = subFormat == FloatSubFormat;
            bool supportedBits = floatingPoint ? format.BitsPerSample is 32 or 64 : format.BitsPerSample is 8 or 16 or 24 or 32;
            if ((subFormat != PcmSubFormat && !floatingPoint) || !supportedBits || format.Channels == 0 ||
                format.SampleRate == 0 || format.BlockAlign != format.Channels * (format.BitsPerSample / 8))
                throw new NotSupportedException("Unsupported audio output mix format.");
            return new AudioFormat(checked((int)format.SampleRate), format.Channels, format.BitsPerSample, floatingPoint);
        }

        public float[] ReadSamples(IntPtr data, uint frames, bool silent)
        {
            var samples = new float[checked((int)frames * Channels)];
            if (silent || samples.Length == 0) return samples;
            if (FloatingPoint && BitsPerSample == 32)
            {
                Marshal.Copy(data, samples, 0, samples.Length);
                return samples;
            }

            int sampleBytes = BitsPerSample / 8;
            var bytes = new byte[checked(samples.Length * sampleBytes)];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            for (int i = 0; i < samples.Length; i++)
            {
                int offset = i * sampleBytes;
                samples[i] = (FloatingPoint, BitsPerSample) switch
                {
                    (true, 64) => (float)BitConverter.ToDouble(bytes, offset),
                    (false, 8) => (bytes[offset] - 128) / 128f,
                    (false, 16) => BitConverter.ToInt16(bytes, offset) / 32768f,
                    (false, 24) => ReadPcm24(bytes, offset),
                    (false, 32) => BitConverter.ToInt32(bytes, offset) / 2147483648f,
                    _ => 0
                };
            }
            return samples;
        }

        private static float ReadPcm24(byte[] bytes, int offset)
        {
            // Sign-extend the 24-bit value. Extensible PCM uses the most significant bits of its container.
            int value = (bytes[offset] << 8) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 24);
            return value / 2147483648f;
        }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr activationParameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(uint access, out IntPtr properties);
        [PreserveSig] int GetId(out IntPtr id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionId);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, IntPtr devicePosition, IntPtr timestamp);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}

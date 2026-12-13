using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SuikodenRandomizer.AvatarPlugin;

// The HD game's AudioManager has Unity audio disabled. Queue the one short
// pickup effect on its own Windows output so closing the receipt never stops
// music, other effects or another plugin's playback.
internal sealed class ToranArrowSound : SafeHandleZeroOrMinusOneIsInvalid
{
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<WaveHeader>();
    private IntPtr _buffer;
    private bool _prepared;

    private ToranArrowSound() : base(true) { }

    internal static IDisposable Play(short[] samples, int channels, int rate)
    {
        if (channels is < 1 or > 2 || samples.Length == 0 || samples.Length % channels != 0 || rate <= 0)
            throw new InvalidDataException("Invalid PCM frame count or format.");
        var format = new WaveFormat
        {
            Tag = 1,
            Channels = (ushort)channels,
            SamplesPerSecond = (uint)rate,
            BytesPerSecond = checked((uint)rate * (uint)channels * 2),
            BlockAlign = (ushort)(channels * 2),
            BitsPerSample = 16
        };
        var sound = new ToranArrowSound();
        try
        {
            Check(waveOutOpen(out var device, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0), "open");
            sound.SetHandle(device);
            // The driver owns both pointers until reset and unprepare. Store the
            // interleaved samples just after the header in a single stable block.
            int bytes = checked(samples.Length * sizeof(short));
            sound._buffer = Marshal.AllocHGlobal(checked((int)HeaderSize + bytes));
            var header = new WaveHeader { Data = sound._buffer + (int)HeaderSize, BufferLength = (uint)bytes };
            Marshal.Copy(samples, 0, header.Data, samples.Length);
            Marshal.StructureToPtr(header, sound._buffer, false);
            Check(waveOutPrepareHeader(device, sound._buffer, HeaderSize), "prepare");
            sound._prepared = true;
            Check(waveOutWrite(device, sound._buffer, HeaderSize), "queue");
            return sound;
        }
        catch
        {
            sound.Dispose();
            throw;
        }
    }

    private static void Check(uint code, string operation)
    {
        if (code != 0) throw new IOException($"waveOut {operation} returned {code}.");
    }

    protected override bool ReleaseHandle()
    {
        if (_prepared)
        {
            waveOutReset(handle);
            // Do not free memory that a failed audio driver may still be reading.
            if (waveOutUnprepareHeader(handle, _buffer, HeaderSize) != 0) return false;
        }
        Marshal.FreeHGlobal(_buffer);
        return waveOutClose(handle) == 0;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        internal ushort Tag, Channels;
        internal uint SamplesPerSecond, BytesPerSecond;
        internal ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        internal IntPtr Data;
        internal uint BufferLength, BytesRecorded;
        internal UIntPtr User;
        internal uint Flags, Loops;
        internal IntPtr Next;
        internal UIntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint waveOutOpen(out IntPtr device, uint id, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint waveOutWrite(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint waveOutReset(IntPtr device);
    [DllImport("winmm.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint waveOutClose(IntPtr device);
}

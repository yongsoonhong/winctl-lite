using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

internal sealed record SoundOutput(string Id, string Name, bool Default);

/// <summary>The volume and the output device of Windows, through the Core Audio API. Called by method position, like ScreenReader.</summary>
internal static unsafe partial class Sound
{
    private static readonly Guid EnumeratorClass = new("bcde0395-e52f-467c-8e3d-c4579291692e"), EnumeratorInterface = new("a95664d2-9614-4f35-a746-de8db63617e6");
    private static readonly Guid VolumeInterface = new("5cdf2c82-841e-4546-9722-0cf74078229a");
    // Windows has no public call to choose the output. This is the one behind its own sound settings, unchanged since Windows 7.
    private static readonly Guid PolicyClass = new("870af99c-171d-4f9e-af0d-e63df40c2bc9"), PolicyInterface = new("f8679f50-850a-41cf-9c72-430f290290c8");

    private const int ListEndpoints = 3, DefaultEndpoint = 4; // IMMDeviceEnumerator
    private const int Count = 3, Item = 4; // IMMDeviceCollection
    private const int Activate = 3, OpenProperties = 4, GetId = 5; // IMMDevice
    private const int GetValue = 5; // IPropertyStore
    private const int SetLevel = 7, GetLevel = 9, SetMute = 14, GetMute = 15; // IAudioEndpointVolume
    private const int SetDefaultEndpoint = 13; // IPolicyConfig
    private const int Playback = 0, Multimedia = 1, Communications = 2;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey { public Guid Group; public uint Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct Variant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Text; }

    [LibraryImport("ole32")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid iid, out nint instance);
    [LibraryImport("ole32")]
    private static partial int PropVariantClear(Variant* value);

    public static (int Volume, bool Muted) Level() => OnVolume(volume =>
    {
        float level;
        int muted;
        Check(ScreenReader.Get(volume, GetLevel, &level));
        Check(ScreenReader.Get(volume, GetMute, &muted));
        return ((int)MathF.Round(level * 100), muted != 0);
    });

    public static void SetVolume(int percent) => OnVolume(volume =>
    {
        Check(((delegate* unmanaged<nint, float, Guid*, int>)ScreenReader.Method(volume, SetLevel))(volume, percent / 100f, null));
        return true;
    });

    public static void Mute(bool muted) => OnVolume(volume =>
    {
        Check(((delegate* unmanaged<nint, int, Guid*, int>)ScreenReader.Method(volume, SetMute))(volume, muted ? 1 : 0, null));
        return true;
    });

    /// <summary>The outputs that can be used now: plugged in and switched on in Windows.</summary>
    public static List<SoundOutput> Outputs() => WithEnumerator(enumerator =>
    {
        var current = DefaultId(enumerator, Multimedia);
        var outputs = new List<SoundOutput>();
        nint list = 0;
        Check(((delegate* unmanaged<nint, int, uint, nint*, int>)ScreenReader.Method(enumerator, ListEndpoints))(enumerator, Playback, 1 /* active */, &list));
        try
        {
            uint count;
            Check(ScreenReader.Get(list, Count, &count));
            for (uint i = 0; i < count; i++)
            {
                nint device = 0;
                if (((delegate* unmanaged<nint, uint, nint*, int>)ScreenReader.Method(list, Item))(list, i, &device) < 0) continue;
                try { var id = IdOf(device); outputs.Add(new(id, NameOf(device), id == current)); }
                finally { ScreenReader.Free(device); }
            }
        }
        finally { ScreenReader.Free(list); }
        return outputs;
    });

    /// <summary>Makes this the output for all apps that do not choose one themselves.</summary>
    public static void Use(SoundOutput output)
    {
        var (media, calls) = WithEnumerator(e => (DefaultId(e, Multimedia), DefaultId(e, Communications)));
        Check(CoCreateInstance(PolicyClass, 0, 23 /* any */, PolicyInterface, out var policy));
        try
        {
            fixed (char* id = output.Id)
                // Calls keep their own device if the user has given them one, such as a headset.
                foreach (var role in calls == media ? new[] { 0, Multimedia, Communications } : [0, Multimedia])
                    Check(((delegate* unmanaged<nint, char*, int, int>)ScreenReader.Method(policy, SetDefaultEndpoint))(policy, id, role));
        }
        finally { ScreenReader.Free(policy); }
        for (var i = 0; WithEnumerator(e => DefaultId(e, Multimedia)) != output.Id; i++)
        {
            if (i == 20) throw new WinCtlException($"Windows did not switch the sound to \"{output.Name}\".");
            Thread.Sleep(50);
        }
    }

    private static T OnVolume<T>(Func<nint, T> action) => WithEnumerator(enumerator =>
    {
        nint device = 0, volume = 0;
        if (((delegate* unmanaged<nint, int, int, nint*, int>)ScreenReader.Method(enumerator, DefaultEndpoint))(enumerator, Playback, Multimedia, &device) < 0)
            throw new WinCtlException("Windows has no sound output at the moment.");
        try
        {
            fixed (Guid* iid = &VolumeInterface)
                Check(((delegate* unmanaged<nint, Guid*, uint, nint, nint*, int>)ScreenReader.Method(device, Activate))(device, iid, 23, 0, &volume));
            return action(volume);
        }
        finally { ScreenReader.Free(volume); ScreenReader.Free(device); }
    });

    private static T WithEnumerator<T>(Func<nint, T> action)
    {
        Check(CoCreateInstance(EnumeratorClass, 0, 23, EnumeratorInterface, out var enumerator));
        try { return action(enumerator); }
        finally { ScreenReader.Free(enumerator); }
    }

    private static string DefaultId(nint enumerator, int role)
    {
        nint device = 0;
        if (((delegate* unmanaged<nint, int, int, nint*, int>)ScreenReader.Method(enumerator, DefaultEndpoint))(enumerator, Playback, role, &device) < 0) return "";
        try { return IdOf(device); }
        finally { ScreenReader.Free(device); }
    }

    private static string IdOf(nint device)
    {
        nint id = 0;
        Check(ScreenReader.Get(device, GetId, &id));
        try { return Marshal.PtrToStringUni(id) ?? ""; }
        finally { Marshal.FreeCoTaskMem(id); }
    }

    private static string NameOf(nint device)
    {
        nint store = 0;
        Check(((delegate* unmanaged<nint, uint, nint*, int>)ScreenReader.Method(device, OpenProperties))(device, 0 /* read */, &store));
        var key = new PropertyKey { Group = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 }; // friendly name
        var value = new Variant();
        try
        {
            Check(((delegate* unmanaged<nint, PropertyKey*, Variant*, int>)ScreenReader.Method(store, GetValue))(store, &key, &value));
            return value.Type == 31 ? Marshal.PtrToStringUni(value.Text) ?? "" : "Unnamed output";
        }
        finally { _ = PropVariantClear(&value); ScreenReader.Free(store); }
    }

    private static void Check(int result)
    {
        if (result < 0) throw new WinCtlException($"The Windows sound system reported an error (0x{result:X8}).");
    }
}

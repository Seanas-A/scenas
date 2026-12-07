using System.Runtime.InteropServices;
using DisplayScenes.Core.Audio;

namespace DisplayScenes.Core.Platform;

/// <summary>Les sorties de lecture de Windows, par appels directs à Core Audio. Lire la liste et
/// la sortie par défaut passe par l'interface publique ; changer la sortie par défaut passe par
/// IPolicyConfig, que Windows ne documente pas : il n'offre pas d'appel public pour cela. La
/// commande « audio » de l'outil de diagnostic vérifie sur une machine que l'appel est accepté.</summary>
public sealed class WindowsAudioOutputs : IAudioOutputs
{
    public IReadOnlyList<AudioOutput> ListActive() => Call("lire la liste des sorties audio", () =>
    {
        Check(Enumerator().EnumAudioEndpoints(DataFlow.Render, DeviceStateActive, out var devices));
        Check(devices.GetCount(out var count));

        var outputs = new List<AudioOutput>((int)count);
        for (uint index = 0; index < count; index++)
        {
            Check(devices.Item(index, out var device));
            Check(device.GetId(out var id));
            outputs.Add(new AudioOutput(id, NameOf(device)));
        }
        return (IReadOnlyList<AudioOutput>)outputs;
    });

    public string? DefaultId() => Call("lire la sortie audio par défaut", () =>
    {
        var result = Enumerator().GetDefaultAudioEndpoint(DataFlow.Render, Role.Console, out var device);
        if (result == NotFound || device is null) return null;
        Check(result);
        Check(device.GetId(out var id));
        return id;
    });

    public void SetDefault(string id) => Call("changer la sortie audio par défaut", () =>
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        Check(policy.SetDefaultEndpoint(id, Role.Console));
        Check(policy.SetDefaultEndpoint(id, Role.Multimedia));
        return true;
    });

    private static IMMDeviceEnumerator Enumerator() => (IMMDeviceEnumerator)new MMDeviceEnumerator();

    private static string NameOf(IMMDevice device)
    {
        Check(device.OpenPropertyStore(StorageRead, out var properties));
        var key = FriendlyName;
        Check(properties.GetValue(ref key, out var value));
        try
        {
            return value.Type == VariantWideString ? Marshal.PtrToStringUni(value.Pointer) ?? "" : "";
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    private static T Call<T>(string what, Func<T> call)
    {
        try
        {
            return call();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            throw new AudioOutputException($"Windows n'a pas pu {what} ({ex.Message.Trim()}).", ex);
        }
    }

    // --- Core Audio, tel que Windows le déclare ---

    private const uint DeviceStateActive = 0x1;
    private const uint StorageRead = 0x0;
    private const ushort VariantWideString = 31;
    private const int NotFound = unchecked((int)0x80070490);

    private static readonly PropertyKey FriendlyName =
        new() { FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), PropertyId = 14 };

    private enum DataFlow { Render = 0 }

    private enum Role { Console = 0, Multimedia = 1 }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        private readonly ushort _reserved1, _reserved2, _reserved3;
        public IntPtr Pointer;
        private readonly IntPtr _second;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(DataFlow flow, uint stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(DataFlow flow, Role role, out IMMDevice? device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid interfaceId, uint context, IntPtr parameters, out IntPtr activated);
        [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient { }

    /// <summary>Seul SetDefaultEndpoint sert ; les méthodes qui le précèdent ne sont déclarées
    /// que pour qu'il tombe au bon rang dans l'interface.</summary>
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, Role role);
    }
}

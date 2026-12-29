# Crea MixSalidas (la salida virtual de Windows que usa Mini-Mixer) sin Voicemeeter: activa el altavoz virtual de
# AudioRelay, firmado por Microsoft, le pone el nombre "MixSalidas" y lo deja como salida predeterminada.
# El controlador debe estar ya en Windows; lo deja ahí el instalador de AudioRelay (https://audiorelay.net), y no
# hace falta tener abierto ese programa.
#
# Uso (pide permiso de administrador):
#   powershell -ExecutionPolicy Bypass -File tools\mixsalidas.ps1
#   powershell -ExecutionPolicy Bypass -File tools\mixsalidas.ps1 -Quitar     deshace todo
param([switch]$Quitar, [string]$Log = (Join-Path $env:TEMP 'mixsalidas.log'))
$ErrorActionPreference = 'Stop'

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
if (-not $admin) {
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Log `"$Log`""
    if ($Quitar) { $arguments += ' -Quitar' }
    if (Test-Path $Log) { Remove-Item $Log }
    Start-Process powershell -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList $arguments
    if (Test-Path $Log) { Get-Content $Log -Encoding UTF8 } else { 'No se hizo nada.' }
    return
}

function Write-Line($text) { Add-Content $Log $text -Encoding UTF8 }

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class VirtualDevice
{
    [StructLayout(LayoutKind.Sequential)] struct DevInfo { public int Size; public Guid Class; public uint Inst; public IntPtr Reserved; }
    [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid c, IntPtr w);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiCreateDeviceInfoW(IntPtr s, string name, ref Guid c, string desc, IntPtr w, int flags, ref DevInfo d);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr s, ref DevInfo d, int prop, byte[] data, int size);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiCallClassInstaller(int f, IntPtr s, ref DevInfo d);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("newdev.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool UpdateDriverForPlugAndPlayDevicesW(IntPtr w, string hwid, string inf, int flags, out bool reboot);

    static void Check(bool ok) { if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error()); }

    public static bool Create(string hwid, string inf)
    {
        var media = new Guid("4d36e96c-e325-11ce-bfc1-08002be10318");
        IntPtr set = SetupDiCreateDeviceInfoList(ref media, IntPtr.Zero);
        try
        {
            var d = new DevInfo(); d.Size = Marshal.SizeOf(typeof(DevInfo));
            Check(SetupDiCreateDeviceInfoW(set, "MEDIA", ref media, null, IntPtr.Zero, 1, ref d));
            byte[] id = System.Text.Encoding.Unicode.GetBytes(hwid + "\0\0");
            Check(SetupDiSetDeviceRegistryPropertyW(set, ref d, 1, id, id.Length));
            Check(SetupDiCallClassInstaller(0x19, set, ref d));
            bool reboot;
            if (!UpdateDriverForPlugAndPlayDevicesW(IntPtr.Zero, hwid, inf, 0, out reboot))
            {
                int error = Marshal.GetLastWin32Error();
                SetupDiCallClassInstaller(5, set, ref d); // no dejar un dispositivo a medias
                throw new Win32Exception(error);
            }
            return reboot;
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }
}

public static class Endpoints
{
    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Id; public int Pid; }
    [StructLayout(LayoutKind.Sequential)] struct Variant { public short Type; short a, b, c; public IntPtr Value; IntPtr d; }
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { void EnumAudioEndpoints(int flow, int state, out ICollection list); void GetDefaultAudioEndpoint(int flow, int role, out IDevice d); void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice d); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection { void GetCount(out int n); void Item(int i, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { void Activate(ref Guid i, int c, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); void OpenPropertyStore(int mode, out IStore s); void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStore { void GetCount(out int n); void GetAt(int i, out Key k); void GetValue(ref Key k, out Variant v); void SetValue(ref Key k, ref Variant v); void Commit(); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume { void a(); void b(); void c(); void d(); void SetScalar(float v, IntPtr context); void e(); void GetScalar(out float v); }
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfig { }
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }

    static Key Desc = new Key { Id = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 2 };
    static Key Adapter = new Key { Id = new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc"), Pid = 6 };

    static string Text(IDevice d, Key k) { IStore s; d.OpenPropertyStore(0, out s); Variant v; s.GetValue(ref k, out v); return v.Type == 31 ? Marshal.PtrToStringUni(v.Value) : ""; }

    /// Salidas activas: id | nombre | adaptador
    public static string[] List()
    {
        ICollection all; ((IEnumerator)new Enumerator()).EnumAudioEndpoints(0, 1, out all);
        int n; all.GetCount(out n); var r = new List<string>();
        for (int i = 0; i < n; i++) { IDevice d; all.Item(i, out d); string id; d.GetId(out id); r.Add(id + "|" + Text(d, Desc) + "|" + Text(d, Adapter)); }
        return r.ToArray();
    }
    public static string Default(int role) { IDevice d; ((IEnumerator)new Enumerator()).GetDefaultAudioEndpoint(0, role, out d); string id; d.GetId(out id); return id; }
    public static void SetDefault(string id, int role) { ((IPolicyConfig)new PolicyConfig()).SetDefaultEndpoint(id, role); }
    static IVolume Volume(string id) { IDevice d; ((IEnumerator)new Enumerator()).GetDevice(id, out d); object o; var g = typeof(IVolume).GUID; d.Activate(ref g, 23, IntPtr.Zero, out o); return (IVolume)o; }
    /// El dispositivo nuevo nace al 100 %: con el volumen del anterior no hay un golpe de sonido al cambiar
    public static void CopyVolume(string from, string to) { float v; Volume(from).GetScalar(out v); Volume(to).SetScalar(v, IntPtr.Zero); }
    public static void Rename(string id, string name)
    {
        IDevice d; ((IEnumerator)new Enumerator()).GetDevice(id, out d);
        IStore s; d.OpenPropertyStore(2, out s);
        var v = new Variant { Type = 31, Value = Marshal.StringToCoTaskMemUni(name) };
        try { s.SetValue(ref Desc, ref v); s.Commit(); } finally { Marshal.FreeCoTaskMem(v.Value); }
    }
}
'@

$hardwareId = '*AudioRelayVirtualSpeaker'
$state = Join-Path $env:ProgramData 'MiniMixer\mixsalidas.json'   # salida predeterminada anterior, para -Quitar

function Get-Speaker { Get-PnpDevice -Class MEDIA -PresentOnly | Where-Object { $_.HardwareID -contains $hardwareId } }
function Get-Endpoint { [Endpoints]::List() | Where-Object { $_.Split('|')[2] -match 'AudioRelay|Virtual Speaker' } | Select-Object -First 1 }

try {
    if ($Quitar) {
        if (Test-Path $state) {
            $before = Get-Content $state -Raw | ConvertFrom-Json
            foreach ($role in 0..2) { try { [Endpoints]::SetDefault($before.Default[$role], $role) } catch { Write-Line "Aviso: no se pudo reponer la salida anterior ($role)" } }
            Remove-Item $state
        }
        foreach ($d in @(Get-Speaker)) { & pnputil.exe /remove-device $d.InstanceId | Out-Null; Write-Line "Quitado: $($d.InstanceId)" }
        return
    }

    $before = @(0..2 | ForEach-Object { [Endpoints]::Default($_) })
    if (Get-Speaker) { Write-Line 'El altavoz virtual ya existía.' }
    else {
        $inf = Get-ChildItem "$env:SystemRoot\System32\DriverStore\FileRepository\audiorelay.virtual-speaker*\*.inf" -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $inf) { throw 'Falta el controlador: instala AudioRelay (https://audiorelay.net) con sus dispositivos virtuales y repite.' }
        $signature = Get-AuthenticodeSignature $inf.FullName
        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw "El controlador no tiene una firma válida de Microsoft ($($signature.Status))" }
        $reboot = [VirtualDevice]::Create($hardwareId, $inf.FullName)
        Write-Line "Altavoz virtual creado. Reinicio necesario: $reboot"
    }

    $endpoint = $null
    for ($i = 0; $i -lt 40 -and -not $endpoint; $i++) { $endpoint = Get-Endpoint; if (-not $endpoint) { Start-Sleep -Milliseconds 250 } }
    if (-not $endpoint) { throw 'Windows no muestra la salida nueva. Reinicia el PC y repite.' }
    $id = $endpoint.Split('|')[0]
    if (-not (Test-Path $state) -and $before[0] -ne $id) {
        New-Item -ItemType Directory -Force (Split-Path $state) | Out-Null
        @{ Default = $before } | ConvertTo-Json | Set-Content $state -Encoding UTF8
    }
    if ($before[0] -ne $id) { [Endpoints]::CopyVolume($before[0], $id) }
    [Endpoints]::Rename($id, 'MixSalidas')
    foreach ($role in 0, 1) { [Endpoints]::SetDefault($id, $role) }
    # Las llamadas (2) sólo se mueven si iban por la misma salida; si tenían la suya propia, se respeta
    if ($before[2] -eq $before[1]) { [Endpoints]::SetDefault($id, 2) }
    Write-Line "Listo: $([Endpoints]::List() | Where-Object { $_.StartsWith($id) })"
}
catch { Write-Line "ERROR: $($_.Exception.Message)" }

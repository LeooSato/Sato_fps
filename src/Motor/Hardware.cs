using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Sato_fps
{
    public class InfoGpu
    {
        public string Nome, Fabricante, PnpId, Driver;
        public long MemoriaMB;
    }

    public class InfoRam
    {
        public double TotalGB;
        public int Pentes, VelocidadeAtual, VelocidadeKit;
        public string Modelo;
    }

    public class InfoMonitor
    {
        public string Nome, Dispositivo;
        public int Largura, Altura, HzAtual, HzMaxNaResolucao, HzMax;
        public List<int[]> Modos = new List<int[]>();       // largura, altura e Hz de cada modo que o driver lista
    }

    public class Protecoes
    {
        public bool? SecureBoot, Tpm20, Vbs, Hvci;
    }

    public class InfoHags
    {
        public bool Suportado, Ligado, PadraoLigado;
    }

    public static class Hardware
    {
        public static string Cpu()
        {
            string n = Registro.LeTexto(Raiz.HKLM, @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
            return n == null ? "Processador desconhecido" : Regex.Replace(n.Trim(), @"\s+", " ");
        }

        public static int Nucleos() { return Environment.ProcessorCount; }

        static List<ManagementObject> Wmi(string escopo, string consulta)
        {
            var lista = new List<ManagementObject>();
            try
            {
                using (var b = new ManagementObjectSearcher(new ManagementScope(escopo), new ObjectQuery(consulta)))
                    foreach (ManagementObject o in b.Get()) lista.Add(o);
            }
            catch { }
            return lista;
        }

        // Testes: placas e bateria de mentira (null = volta a ler o PC)
        static bool? bateriaFalsa;
        public static void Simula(List<InfoGpu> placas, bool? bateria) { gpus = placas; bateriaFalsa = bateria; }

        static List<InfoGpu> gpus;
        public static List<InfoGpu> Gpus()
        {
            if (gpus != null) return gpus;
            var lista = new List<InfoGpu>();
            foreach (ManagementObject o in Wmi(@"\\.\root\cimv2", "SELECT Name, PNPDeviceID, DriverVersion, AdapterRAM FROM Win32_VideoController"))
            {
                string pnp = (o["PNPDeviceID"] as string) ?? "";
                if (!pnp.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)) continue;    // tela virtual, "Basica da Microsoft"...
                var g = new InfoGpu();
                g.Nome = ((o["Name"] as string) ?? "Placa de vídeo").Trim();
                g.PnpId = pnp;
                g.Driver = o["DriverVersion"] as string;
                g.Fabricante = pnp.IndexOf("VEN_1002", StringComparison.OrdinalIgnoreCase) >= 0 || pnp.IndexOf("VEN_1022", StringComparison.OrdinalIgnoreCase) >= 0 ? "AMD"
                             : pnp.IndexOf("VEN_10DE", StringComparison.OrdinalIgnoreCase) >= 0 ? "NVIDIA"
                             : pnp.IndexOf("VEN_8086", StringComparison.OrdinalIgnoreCase) >= 0 ? "Intel" : "Outra";
                g.MemoriaMB = MemoriaDedicada(pnp);
                if (g.MemoriaMB == 0 && o["AdapterRAM"] != null) g.MemoriaMB = Convert.ToInt64(o["AdapterRAM"]) / (1024 * 1024);
                lista.Add(g);
            }
            gpus = lista;
            return gpus;
        }

        // AdapterRAM do WMI para em 4 GB; o valor de 64 bits fica no registro da classe de video
        static long MemoriaDedicada(string pnp)
        {
            const string classe = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            // o PNPDeviceID tem SUBSYS no meio ("VEN_1002&DEV_73FF&SUBSYS_...&REV_C7"); compara so fabricante e modelo
            string placa = VenDev(pnp);
            if (placa == null) return 0;
            foreach (string sub in Registro.Subchaves(Raiz.HKLM, classe))
            {
                string id = Registro.LeTexto(Raiz.HKLM, classe + "\\" + sub, "MatchingDeviceId");
                if (id == null || !string.Equals(VenDev(id), placa, StringComparison.OrdinalIgnoreCase)) continue;
                object v = Registro.Le(Raiz.HKLM, classe + "\\" + sub, "HardwareInformation.qwMemorySize");
                if (v is long) return (long)v / (1024 * 1024);
                if (v is byte[] && ((byte[])v).Length >= 8) return BitConverter.ToInt64((byte[])v, 0) / (1024 * 1024);
            }
            return 0;
        }

        static string VenDev(string id)
        {
            Match m = Regex.Match(id ?? "", @"VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}", RegexOptions.IgnoreCase);
            return m.Success ? m.Value : null;
        }

        // A placa dedicada vem antes da integrada
        public static InfoGpu GpuPrincipal()
        {
            var lista = Gpus();
            return lista.OrderByDescending(g => g.Fabricante == "NVIDIA" || g.Fabricante == "AMD" ? 1 : 0)
                        .ThenByDescending(g => g.MemoriaMB).FirstOrDefault();
        }

        public static string FabricanteGpu() { var g = GpuPrincipal(); return g == null ? "Outra" : g.Fabricante; }

        static readonly Regex VelocidadeNoModelo = new Regex(@"(?<!\d)(2133|2400|2666|2667|2800|2933|3000|3200|3333|3466|3600|3733|3800|4000|4133|4266|4400|4600|4800|5200|5600|6000|6200|6400|6600|6800|7200|7600|8000)(?!\d)");

        public static InfoRam Ram()
        {
            var r = new InfoRam();
            var modelos = new List<string>();
            foreach (ManagementObject o in Wmi(@"\\.\root\cimv2", "SELECT Capacity, Speed, ConfiguredClockSpeed, PartNumber FROM Win32_PhysicalMemory"))
            {
                r.Pentes++;
                r.TotalGB += Convert.ToDouble(o["Capacity"] ?? 0UL) / (1024.0 * 1024 * 1024);
                int atual = Convert.ToInt32(o["ConfiguredClockSpeed"] ?? 0u);
                if (atual == 0) atual = Convert.ToInt32(o["Speed"] ?? 0u);
                if (atual > 0 && (r.VelocidadeAtual == 0 || atual < r.VelocidadeAtual)) r.VelocidadeAtual = atual;
                string modelo = ((o["PartNumber"] as string) ?? "").Trim();
                if (modelo.Length > 0 && !modelos.Contains(modelo)) modelos.Add(modelo);
                // o WMI mostra a velocidade em uso; a do kit vem do codigo do modelo (ex.: KF3200C16 = 3200)
                Match m = VelocidadeNoModelo.Match(modelo);
                int kit = m.Success ? int.Parse(m.Value) : Convert.ToInt32(o["Speed"] ?? 0u);
                if (kit > r.VelocidadeKit) r.VelocidadeKit = kit;
            }
            r.Modelo = string.Join(", ", modelos);
            return r;
        }

        // ---- monitor ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplaySettings(string dispositivo, int modo, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string dispositivo, uint indice, ref DISPLAY_DEVICE dd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int ChangeDisplaySettingsEx(string dispositivo, ref DEVMODE dm, IntPtr janela, uint flags, IntPtr param);

        public const int ModoAtual = -1;

        public static DEVMODE NovoModo() { var d = new DEVMODE(); d.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)); return d; }

        public static string TelaPrincipal()
        {
            for (uint i = 0; ; i++)
            {
                var dd = new DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & 0x4) != 0) return dd.DeviceName;     // DISPLAY_DEVICE_PRIMARY_DEVICE
            }
            return null;
        }

        // Frequencias que o driver oferece numa resolucao
        public static List<int> Frequencias(string tela, int largura, int altura)
        {
            var lista = new List<int>();
            var dm = NovoModo();
            for (int i = 0; EnumDisplaySettings(tela, i, ref dm); i++)
                if (dm.dmPelsWidth == largura && dm.dmPelsHeight == altura && dm.dmDisplayFrequency > 1 && !lista.Contains(dm.dmDisplayFrequency))
                    lista.Add(dm.dmDisplayFrequency);
            lista.Sort();
            return lista;
        }

        public static InfoMonitor Monitor()
        {
            var m = new InfoMonitor();
            m.Dispositivo = TelaPrincipal();
            var dm = NovoModo();
            if (EnumDisplaySettings(m.Dispositivo, ModoAtual, ref dm))
            {
                m.Largura = dm.dmPelsWidth; m.Altura = dm.dmPelsHeight; m.HzAtual = dm.dmDisplayFrequency;
            }
            var naRes = Frequencias(m.Dispositivo, m.Largura, m.Altura);
            m.HzMaxNaResolucao = naRes.Count > 0 ? naRes.Max() : m.HzAtual;
            var todos = NovoModo();
            for (int i = 0; EnumDisplaySettings(m.Dispositivo, i, ref todos); i++)
            {
                if (todos.dmDisplayFrequency > m.HzMax) m.HzMax = todos.dmDisplayFrequency;
                if (todos.dmDisplayFrequency > 1) m.Modos.Add(new[] { todos.dmPelsWidth, todos.dmPelsHeight, todos.dmDisplayFrequency });
            }
            m.Nome = NomeMonitor();
            return m;
        }

        static string NomeMonitor()
        {
            foreach (ManagementObject o in Wmi(@"\\.\root\wmi", "SELECT UserFriendlyName, Active FROM WmiMonitorID"))
            {
                var nome = o["UserFriendlyName"] as ushort[];
                if (nome == null) continue;
                string s = new string(nome.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
                if (s.Length > 0) return s;
            }
            return "Monitor";
        }

        // ---- protecoes que o FACEIT e o Vanguard exigem (o app so le) ----
        [StructLayout(LayoutKind.Sequential)]
        struct TPM_DEVICE_INFO { public uint structVersion, tpmVersion, tpmInterfaceType, tpmImpRevision; }
        [DllImport("tbs.dll")] static extern uint Tbsi_GetDeviceInfo(uint tamanho, ref TPM_DEVICE_INFO info);

        // Notebook: tem bateria (para avisar o que muda na energia)
        public static bool TemBateria()
        {
            if (bateriaFalsa.HasValue) return bateriaFalsa.Value;
            try { return Wmi(@"\\.\root\cimv2", "SELECT Name FROM Win32_Battery").Count > 0; }
            catch { return false; }
        }

        public static Protecoes Protecoes()
        {
            var p = new Protecoes();
            int? sb = Registro.LeInt(Raiz.HKLM, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
            p.SecureBoot = sb.HasValue ? sb.Value == 1 : (bool?)null;
            try
            {
                var t = new TPM_DEVICE_INFO(); t.structVersion = 1;
                uint rc = Tbsi_GetDeviceInfo((uint)Marshal.SizeOf(typeof(TPM_DEVICE_INFO)), ref t);
                p.Tpm20 = rc == 0 ? t.tpmVersion == 2 : (rc == 0x8028400F ? false : (bool?)null);
            }
            catch { p.Tpm20 = null; }
            foreach (ManagementObject o in Wmi(@"\\.\root\Microsoft\Windows\DeviceGuard", "SELECT * FROM Win32_DeviceGuard"))
            {
                p.Vbs = Convert.ToInt32(o["VirtualizationBasedSecurityStatus"] ?? 0) == 2;
                var rodando = o["SecurityServicesRunning"] as uint[];
                p.Hvci = rodando != null && rodando.Contains(2u);
            }
            return p;
        }

        // ---- HAGS (agendamento de GPU acelerado por hardware) ----
        [StructLayout(LayoutKind.Sequential)]
        struct ENUMADAPTERS2 { public uint NumAdapters; public IntPtr pAdapters; }
        [StructLayout(LayoutKind.Sequential)]
        struct ADAPTERINFO { public uint hAdapter; public uint LuidLow; public int LuidHigh; public uint NumOfSources; public int bPrecisePresentRegionsPreferred; }
        [StructLayout(LayoutKind.Sequential)]
        struct QUERYADAPTERINFO { public uint hAdapter; public int Type; public IntPtr pPrivateDriverData; public uint PrivateDriverDataSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct CLOSEADAPTER { public uint hAdapter; }

        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref ENUMADAPTERS2 e);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QUERYADAPTERINFO q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref CLOSEADAPTER c);

        public static InfoHags Hags()
        {
            var h = new InfoHags();
            try
            {
                var e = new ENUMADAPTERS2();
                if (D3DKMTEnumAdapters2(ref e) != 0 || e.NumAdapters == 0) return h;
                int tam = Marshal.SizeOf(typeof(ADAPTERINFO));
                e.pAdapters = Marshal.AllocHGlobal(tam * (int)e.NumAdapters);
                try
                {
                    if (D3DKMTEnumAdapters2(ref e) != 0) return h;
                    for (int i = 0; i < e.NumAdapters; i++)
                    {
                        var a = (ADAPTERINFO)Marshal.PtrToStructure(e.pAdapters + i * tam, typeof(ADAPTERINFO));
                        IntPtr caps = Marshal.AllocHGlobal(4);
                        try
                        {
                            Marshal.WriteInt32(caps, 0);
                            var q = new QUERYADAPTERINFO();
                            q.hAdapter = a.hAdapter; q.Type = 70; /* KMTQAITYPE_WDDM_2_7_CAPS */
                            q.pPrivateDriverData = caps; q.PrivateDriverDataSize = 4;
                            if (D3DKMTQueryAdapterInfo(ref q) == 0)
                            {
                                int v = Marshal.ReadInt32(caps);
                                if ((v & 1) != 0) h.Suportado = true;
                                if ((v & 2) != 0) h.Ligado = true;
                                if ((v & 4) != 0) h.PadraoLigado = true;
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(caps);
                            var c = new CLOSEADAPTER(); c.hAdapter = a.hAdapter; D3DKMTCloseAdapter(ref c);
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(e.pAdapters); }
            }
            catch { }
            return h;
        }
    }
}

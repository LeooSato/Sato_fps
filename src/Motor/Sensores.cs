using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Sato_fps
{
    // O que da para ler e em que unidade. A ordem nao importa: o arquivo da partida guarda o Id.
    public class Canal
    {
        public readonly string Id, Nome, Unidade;
        public Canal(string id, string nome, string unidade) { Id = id; Nome = nome; Unidade = unidade; }
    }

    // Uma leitura por segundo, sem driver proprio: placa AMD pela ADL (atiadlxx.dll), NVIDIA pela NVML (nvml.dll),
    // que vem com o driver de cada uma, e o resto pelos contadores do Windows.
    // Temperatura do processador fica de fora: exigiria um driver de kernel, que anti-cheat pode barrar.
    public sealed class Sensores : IDisposable
    {
        public const int GpuUso = 0, GpuTemp = 1, GpuClock = 2, GpuWatts = 3, GpuMemoria = 4, CpuUso = 5, CpuNucleo = 6, CpuClock = 7, MemoriaLivre = 8;

        public static readonly Canal[] Canais = {
            new Canal("gpu-uso", "Uso da placa de vídeo", "%"),
            new Canal("gpu-temp", "Temperatura da placa de vídeo", "°C"),
            new Canal("gpu-clock", "Velocidade da placa de vídeo", "MHz"),
            new Canal("gpu-watts", "Consumo da placa de vídeo", "W"),
            new Canal("gpu-memoria", "Memória de vídeo usada", "MB"),
            new Canal("cpu-uso", "Uso do processador", "%"),
            new Canal("cpu-nucleo", "Núcleo mais ocupado", "%"),
            new Canal("cpu-clock", "Velocidade do processador", "MHz"),
            new Canal("memoria-livre", "Memória livre", "MB") };

        // ---- contadores do Windows. PdhAddEnglishCounter aceita o nome em ingles em qualquer idioma ----
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string fonte, IntPtr dado, out IntPtr consulta);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr consulta, string caminho, IntPtr dado, out IntPtr contador);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr consulta);
        [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(IntPtr contador, uint formato, ref uint bytes, ref uint quantos, IntPtr itens);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr consulta);
        const uint Decimal = 0x00000200, SemTeto = 0x00008000;     // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100

        IntPtr consulta, usoNucleos, desempenho, frequencia, livre, memoriaVideo, motores;
        readonly bool amd, nvidia;
        IntPtr placa;
        IntPtr buffer; int tamanho;

        public Sensores()
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out consulta) != 0) consulta = IntPtr.Zero;
            usoNucleos = Contador(@"\Processor Information(*)\% Processor Time");
            desempenho = Contador(@"\Processor Information(_Total)\% Processor Performance");
            frequencia = Contador(@"\Processor Information(_Total)\Processor Frequency");
            livre = Contador(@"\Memory\Available MBytes");
            memoriaVideo = Contador(@"\GPU Adapter Memory(*)\Dedicated Usage");
            string fabricante = Hardware.FabricanteGpu();
            try { amd = fabricante == "AMD" && GpuAmd.Abre() && GpuAmd.Sensores() != null; } catch { }
            if (fabricante == "NVIDIA") nvidia = AbreNvidia();
            // sem a biblioteca do fabricante (Intel, placas antigas) sobra o uso que o Windows calcula
            if (!amd && !nvidia) motores = Contador(@"\GPU Engine(*engtype_3D)\Utilization Percentage");
            if (consulta != IntPtr.Zero) PdhCollectQueryData(consulta);     // a primeira so serve de base
        }

        IntPtr Contador(string caminho)
        {
            IntPtr c;
            return consulta != IntPtr.Zero && PdhAddEnglishCounterW(consulta, caminho, IntPtr.Zero, out c) == 0 ? c : IntPtr.Zero;
        }

        // Nome e valor de cada instancia (null = o contador nao existe ou ainda nao tem leitura)
        List<KeyValuePair<string, double>> Valores(IntPtr contador)
        {
            if (contador == IntPtr.Zero) return null;
            uint bytes = (uint)tamanho, n = 0;
            uint rc = PdhGetFormattedCounterArrayW(contador, Decimal | SemTeto, ref bytes, ref n, buffer);
            if (rc == 0x800007D2)       // PDH_MORE_DATA
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                tamanho = (int)bytes + 4096; buffer = Marshal.AllocHGlobal(tamanho);
                bytes = (uint)tamanho;
                rc = PdhGetFormattedCounterArrayW(contador, Decimal | SemTeto, ref bytes, ref n, buffer);
            }
            if (rc != 0) return null;
            var l = new List<KeyValuePair<string, double>>((int)n);
            for (int i = 0; i < n; i++)
            {
                // PDH_FMT_COUNTERVALUE_ITEM_W (x64): nome 0, CStatus 8, valor 16
                IntPtr item = buffer + i * 24;
                if ((uint)Marshal.ReadInt32(item, 8) > 1) continue;       // so PDH_CSTATUS_VALID_DATA e NEW_DATA
                l.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)), BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16))));
            }
            return l;
        }

        double Um(IntPtr contador)
        {
            var l = Valores(contador);
            return l == null || l.Count == 0 ? double.NaN : l[0].Value;
        }

        // NaN = nao deu para ler. Chamar uma vez por segundo: os contadores mostram a media desde a leitura anterior.
        public double[] Le()
        {
            var v = new double[Canais.Length];
            for (int i = 0; i < v.Length; i++) v[i] = double.NaN;
            if (consulta != IntPtr.Zero && PdhCollectQueryData(consulta) == 0)
            {
                var nucleos = Valores(usoNucleos);
                if (nucleos != null)
                    foreach (var kv in nucleos)
                    {
                        if (kv.Key == "_Total") v[CpuUso] = Entre(kv.Value, 0, 100);
                        else if (!kv.Key.EndsWith("_Total", StringComparison.Ordinal) && !(kv.Value <= v[CpuNucleo])) v[CpuNucleo] = Entre(kv.Value, 0, 100);
                    }
                // a mesma conta do Gerenciador de Tarefas: frequencia de base vezes o desempenho medido
                double d = Um(desempenho), f = Um(frequencia);
                if (d > 0 && f > 0) v[CpuClock] = f * d / 100;
                v[MemoriaLivre] = Um(livre);
                var mv = Valores(memoriaVideo);
                if (mv != null && mv.Count > 0) v[GpuMemoria] = mv.Max(x => x.Value) / (1024 * 1024);     // com duas placas, a que esta em uso
                var m = Valores(motores);
                if (m != null && m.Count > 0) v[GpuUso] = Entre(m.Sum(x => x.Value), 0, 100);
            }
            if (amd)
            {
                double[] a = GpuAmd.Sensores();
                if (a != null) Array.Copy(a, v, 4);
            }
            else if (nvidia) LeNvidia(v);
            return v;
        }

        // Para o diagnostico: de onde vem e quanto deu agora
        public static string Texto()
        {
            using (var s = new Sensores())
            {
                System.Threading.Thread.Sleep(500);
                double[] v = s.Le();
                return "placa " + (s.amd ? "pela ADL" : s.nvidia ? "pela NVML" : "pelo Windows") + " | " +
                    string.Join(", ", Canais.Select((c, i) => c.Id + " " + (double.IsNaN(v[i]) ? "sem leitura" : v[i].ToString("0") + " " + c.Unidade)));
            }
        }

        static double Entre(double v, double min, double max) { return Math.Max(min, Math.Min(max, v)); }

        // ---- NVIDIA: nvml.dll do driver (nvml.h). So da pasta do Windows, para ninguem por outra no lugar ----
        [StructLayout(LayoutKind.Sequential)] struct UsoNvidia { public uint Gpu, Memoria; }
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlShutdown();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint indice, out IntPtr placa);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUtilizationRates(IntPtr placa, out UsoNvidia uso);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(IntPtr placa, int sensor, out uint graus);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetClockInfo(IntPtr placa, int qual, out uint mhz);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetPowerUsage(IntPtr placa, out uint miliwatts);

        bool AbreNvidia()
        {
            try
            {
                if (nvmlInit_v2() != 0) return false;
                UsoNvidia u;
                if (nvmlDeviceGetHandleByIndex_v2(0, out placa) == 0 && nvmlDeviceGetUtilizationRates(placa, out u) == 0) return true;
                nvmlShutdown();
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (BadImageFormatException) { }
            return false;
        }

        void LeNvidia(double[] v)
        {
            UsoNvidia u; uint n;
            // cada leitura sozinha: numa placa de notebook, por exemplo, o consumo pode nao existir
            try { if (nvmlDeviceGetUtilizationRates(placa, out u) == 0) v[GpuUso] = u.Gpu; } catch (EntryPointNotFoundException) { }
            try { if (nvmlDeviceGetTemperature(placa, 0 /* NVML_TEMPERATURE_GPU */, out n) == 0) v[GpuTemp] = n; } catch (EntryPointNotFoundException) { }
            try { if (nvmlDeviceGetClockInfo(placa, 0 /* NVML_CLOCK_GRAPHICS */, out n) == 0) v[GpuClock] = n; } catch (EntryPointNotFoundException) { }
            try { if (nvmlDeviceGetPowerUsage(placa, out n) == 0) v[GpuWatts] = n / 1000.0; } catch (EntryPointNotFoundException) { }
        }

        public void Dispose()
        {
            if (consulta != IntPtr.Zero) { PdhCloseQuery(consulta); consulta = IntPtr.Zero; }
            if (buffer != IntPtr.Zero) { Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero; tamanho = 0; }
            if (placa != IntPtr.Zero) { placa = IntPtr.Zero; try { nvmlShutdown(); } catch { } }
        }
    }
}

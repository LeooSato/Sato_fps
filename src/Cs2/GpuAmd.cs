using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Sato_fps
{
    public class ItemOc
    {
        public string Nome { get; set; }
        public int Ajuste { get; set; }
        public int Antes { get; set; }
        public int Novo { get; set; }
        public int Min { get; set; }
        public int Max { get; set; }
        public bool Cabe { get; set; }
        public string Unidade { get; set; }
    }

    // Overclock de placas AMD pela DLL do proprio driver (ADL, Overdrive 8). Nao instala nada.
    public static class GpuAmd
    {
        const string DLL = "atiadlxx.dll";
        const int N = 19;                      // quantidade de ajustes que o Overdrive 8 descreve
        public const int Clock = 0, Memoria = 8, Energia = 9;

        delegate IntPtr Aloca(int tamanho);
        static readonly Aloca aloca = delegate(int tamanho) { return Marshal.AllocCoTaskMem(tamanho); };
        static IntPtr ctx;
        static int id;
        static bool aberto;
        static readonly object trava = new object();      // o vigia e o gravador da partida leem em threads diferentes

        [DllImport(DLL)] static extern int ADL2_Main_Control_Create(Aloca f, int soConectadas, ref IntPtr ctx);
        [DllImport(DLL)] static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr ctx, ref int total);
        [DllImport(DLL)] static extern int ADL2_Overdrive8_Init_SettingX2_Get(IntPtr ctx, int id, ref int caps, ref int n, ref IntPtr lista);
        [DllImport(DLL)] static extern int ADL2_Overdrive8_Current_SettingX2_Get(IntPtr ctx, int id, ref int n, ref IntPtr lista);
        [DllImport(DLL)] static extern int ADL2_Overdrive8_Setting_Set(IntPtr ctx, int id, IntPtr novo, IntPtr atual);
        [DllImport(DLL)] static extern int ADL2_New_QueryPMLogData_Get(IntPtr ctx, int id, IntPtr sensores);

        // ---- simulacao (testes): {min, max, atual} por ajuste ----
        static Dictionary<int, int[]> falsos;
        public static void Simula(Dictionary<int, int[]> limites) { falsos = limites; aberto = limites != null; }

        static IntPtr Zerado(int tam)
        {
            IntPtr p = Marshal.AllocCoTaskMem(tam);
            for (int i = 0; i < tam; i += 4) Marshal.WriteInt32(p, i, 0);
            return p;
        }

        public static bool Abre()
        {
            if (falsos != null) return true;
            if (aberto) return true;
            if (Hardware.FabricanteGpu() != "AMD") return false;
            lock (trava)
            try
            {
                if (aberto) return true;
                int total = 0;
                if (ADL2_Main_Control_Create(aloca, 1, ref ctx) != 0) return false;
                ADL2_Adapter_NumberOfAdapters_Get(ctx, ref total);
                for (id = 0; id < total; id++)
                    if (Le(Energia) != null || Le(Memoria) != null) { aberto = true; return true; }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return false;
        }

        // {min, max, atual}, ou null se o driver nao deixa mexer nesse ajuste
        public static int[] Le(int ajuste)
        {
            if (falsos != null) { int[] f; return falsos.TryGetValue(ajuste, out f) ? (int[])f.Clone() : null; }
            int caps = 0, n = N, m = N;
            IntPtr faixa = IntPtr.Zero, atual = IntPtr.Zero;
            if (ADL2_Overdrive8_Init_SettingX2_Get(ctx, id, ref caps, ref n, ref faixa) != 0) return null;
            if (ADL2_Overdrive8_Current_SettingX2_Get(ctx, id, ref m, ref atual) != 0) { Marshal.FreeCoTaskMem(faixa); return null; }
            int[] r = null;
            if (ajuste < n && ajuste < m)
                r = new[] { Marshal.ReadInt32(faixa, ajuste * 16 + 4), Marshal.ReadInt32(faixa, ajuste * 16 + 8), Marshal.ReadInt32(atual, ajuste * 4) };
            Marshal.FreeCoTaskMem(faixa); Marshal.FreeCoTaskMem(atual);
            return r != null && r[1] > r[0] ? r : null;
        }

        public static bool Muda(int ajuste, int valor)
        {
            if (falsos != null)
            {
                int[] f;
                if (!falsos.TryGetValue(ajuste, out f) || valor < f[0] || valor > f[1]) return false;
                f[2] = valor; return true;
            }
            IntPtr novo = Zerado(1024), atual = Zerado(1024);
            Marshal.WriteInt32(novo, 0, N); Marshal.WriteInt32(atual, 0, N);
            Marshal.WriteInt32(novo, 4 + ajuste * 12, valor); Marshal.WriteInt32(novo, 8 + ajuste * 12, 1);
            int rc = ADL2_Overdrive8_Setting_Set(ctx, id, novo, atual);
            Marshal.FreeCoTaskMem(novo); Marshal.FreeCoTaskMem(atual);
            int[] r = Le(ajuste);
            return rc == 0 && r != null && r[2] == valor;
        }

        // Uso da GPU em %, ou -1
        public static int Uso()
        {
            if (falsos != null || !aberto) return -1;
            IntPtr p = Zerado(4 + 256 * 8);
            int rc;
            lock (trava) rc = ADL2_New_QueryPMLogData_Get(ctx, id, p);
            int tem = Marshal.ReadInt32(p, 4 + 19 * 8), uso = Marshal.ReadInt32(p, 8 + 19 * 8);
            Marshal.FreeCoTaskMem(p);
            return rc == 0 && tem != 0 ? uso : -1;
        }

        // { uso %, temperatura °C, clock MHz, consumo W }, na ordem de Sensores.Canais; NaN = a placa nao informa.
        // Indices de ADL_PMLOG_SENSORS (adl_defines.h da AMD), conferidos numa RX 6600 com o que o Windows informa.
        public static double[] Sensores()
        {
            if (falsos != null || !aberto) return null;
            IntPtr p = Zerado(4 + 256 * 8);
            var v = new double[4];
            int[] indices = { 19, 8, 1, 23 };      // INFO_ACTIVITY_GFX, TEMPERATURE_EDGE, CLK_GFXCLK, ASIC_POWER
            int rc;
            lock (trava) rc = ADL2_New_QueryPMLogData_Get(ctx, id, p);
            for (int i = 0; i < v.Length; i++)
                v[i] = Marshal.ReadInt32(p, 4 + indices[i] * 8) != 0 ? Marshal.ReadInt32(p, 8 + indices[i] * 8) : double.NaN;
            Marshal.FreeCoTaskMem(p);
            return rc == 0 ? v : null;
        }

        // O que mudaria: valor de agora, valor novo e o que o driver aceita. 0 = nao mexe; energia -1 = maximo do driver
        public static List<ItemOc> Plano(int energia, int memoria, int clock)
        {
            var plano = new List<ItemOc>();
            if (!Abre()) return plano;
            Inclui(plano, "Limite de energia", Energia, energia, "%");
            Inclui(plano, "Memória", Memoria, memoria, "MHz");
            Inclui(plano, "Clock máximo", Clock, clock, "MHz");
            return plano;
        }

        static void Inclui(List<ItemOc> plano, string nome, int ajuste, int novo, string unidade)
        {
            if (novo == 0) return;
            int[] f = Le(ajuste);
            if (f == null) return;
            var i = new ItemOc();
            i.Nome = nome; i.Ajuste = ajuste; i.Antes = f[2]; i.Min = f[0]; i.Max = f[1]; i.Unidade = unidade;
            i.Novo = novo < 0 ? f[1] : novo;
            i.Cabe = i.Novo >= f[0] && i.Novo <= f[1];
            if (i.Novo != i.Antes) plano.Add(i);
        }

        public static string Mostra(IEnumerable<ItemOc> plano)
        {
            return string.Join("\n", plano.Select(i => i.Nome + ": " + i.Antes + " -> " + i.Novo + " " + i.Unidade +
                                                       " (o driver aceita de " + i.Min + " a " + i.Max + ")" + (i.Cabe ? "" : "  FORA DO LIMITE")));
        }

        // Aplica tudo ou nada: se o driver recusar um item, desfaz o que ja tinha mudado
        public static string Aplica(List<ItemOc> plano, List<ItemOc> ligados)
        {
            if (plano.Any(i => !i.Cabe)) return "valor fora do limite do driver: nada foi mudado";
            foreach (ItemOc i in plano)
            {
                ligados.Add(i);
                if (!Muda(i.Ajuste, i.Novo))
                {
                    Desfaz(ligados);
                    ligados.Clear();
                    return "o driver recusou " + i.Nome + ": desfiz o overclock";
                }
            }
            return null;
        }

        // Volta cada item ao valor de antes; devolve o que nao voltou
        public static List<string> Desfaz(IEnumerable<ItemOc> plano)
        {
            var falhas = new List<string>();
            foreach (ItemOc i in plano.Reverse())
            {
                Muda(i.Ajuste, i.Antes);
                int[] f = Le(i.Ajuste);
                if (f == null || f[2] != i.Antes) falhas.Add(i.Nome);
            }
            return falhas;
        }
    }
}

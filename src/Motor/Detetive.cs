using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Sato_fps
{
    // Um programa que gastou bem mais nos segundos com engasgo do que no resto da partida
    public class Achado
    {
        public string Programa { get; set; }
        public string Recurso { get; set; }       // processador, arquivos ou memoria
        public int Vezes { get; set; }            // momentos de engasgo em que ele estava gastando
        public int Momentos { get; set; }         // momentos de engasgo da partida
        public double NoEngasgo { get; set; }     // gasto medio nessas vezes: nucleos, ou MB por segundo
        public double Normal { get; set; }        // gasto medio nos segundos sem engasgo
    }

    public struct Gasto { public int Segundo; public float Processador, Arquivos, Memoria; }

    // Uma vez por segundo anota o que cada programa gastou. Uma chamada so ao Windows devolve todos os processos,
    // sem abrir nenhum: e leve, nao precisa de permissao e nao encosta no jogo.
    public sealed class Detetive : IDisposable
    {
        [DllImport("ntdll.dll")] static extern uint NtQuerySystemInformation(int classe, IntPtr buffer, int tamanho, out int usado);

        class Processo { public long Criado, Tempo, Bytes, Memoria; public string Nome; public int Visto; }

        readonly int jogo, eu;
        readonly Dictionary<int, Processo> processos = new Dictionary<int, Processo>();
        readonly Dictionary<string, List<Gasto>> gastos = new Dictionary<string, List<Gasto>>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> umPid = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);     // para achar a descricao no fim
        readonly Dictionary<string, Gasto> agora = new Dictionary<string, Gasto>(StringComparer.OrdinalIgnoreCase);
        IntPtr buffer = IntPtr.Zero; int tamanho = 512 * 1024;
        long antes; int volta;
        string nomeJogo;
        public int Segundos { get; private set; }     // segundos ja anotados

        public Detetive(int pidJogo)
        {
            jogo = pidJogo;
            using (Process p = Process.GetCurrentProcess()) eu = p.Id;
        }

        // Le todos os processos. A primeira vez so serve de base. Devolve false se o Windows recusou.
        public bool Le()
        {
            uint rc; int usado;
            if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(tamanho);
            while ((rc = NtQuerySystemInformation(5 /* SystemProcessInformation */, buffer, tamanho, out usado)) == 0xC0000004)
            {
                Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero;
                tamanho = Math.Max(usado, tamanho) + 256 * 1024;
                if (tamanho > 64 * 1024 * 1024) return false;
                buffer = Marshal.AllocHGlobal(tamanho);
            }
            if (rc != 0) return false;
            long quando = DateTime.UtcNow.ToFileTimeUtc();
            double seg = antes == 0 ? 0 : (quando - antes) / 1e7;
            volta++;
            agora.Clear();
            // SYSTEM_PROCESS_INFORMATION (x64): proximo 0, criado 32, usuario 40, nucleo 48, nome 56 (tamanho) e 64 (texto),
            // pid 80, memoria em uso 144, bytes lidos 232, gravados 240
            for (IntPtr p = buffer; ; )
            {
                int pid = (int)Marshal.ReadInt64(p, 80);
                if (pid != 0 && pid != eu) Anota(p, pid, seg);
                int proximo = Marshal.ReadInt32(p, 0);
                if (proximo == 0) break;
                p += proximo;
            }
            if (volta % 30 == 0)
                foreach (int pid in processos.Where(kv => kv.Value.Visto != volta).Select(kv => kv.Key).ToList()) processos.Remove(pid);
            if (antes != 0)
            {
                foreach (var kv in agora) Registra(kv.Key, kv.Value.Processador, kv.Value.Arquivos, kv.Value.Memoria);
                FechaSegundo();
            }
            antes = quando;
            return true;
        }

        void Anota(IntPtr p, int pid, double seg)
        {
            long criado = Marshal.ReadInt64(p, 32), tempo = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48);
            long bytes = Marshal.ReadInt64(p, 232) + Marshal.ReadInt64(p, 240), memoria = Marshal.ReadInt64(p, 144);
            Processo x;
            if (!processos.TryGetValue(pid, out x) || x.Criado != criado)
            {
                x = new Processo();
                x.Criado = criado;
                IntPtr texto = Marshal.ReadIntPtr(p, 64);
                x.Nome = texto == IntPtr.Zero ? "System" : Marshal.PtrToStringUni(texto, (ushort)Marshal.ReadInt16(p, 56) / 2);
                if (x.Nome.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) x.Nome = x.Nome.Substring(0, x.Nome.Length - 4);
                processos[pid] = x;
                if (pid == jogo) nomeJogo = x.Nome;
                // aberto neste segundo: tudo que ele gastou foi agora. Senao, esta leitura e so a base
                if (antes == 0 || criado < antes) { x.Tempo = tempo; x.Bytes = bytes; x.Memoria = memoria; }
            }
            if (seg > 0 && !string.Equals(x.Nome, nomeJogo, StringComparison.OrdinalIgnoreCase) && !x.Nome.Equals("Sato_fps", StringComparison.OrdinalIgnoreCase))
            {
                float cpu = (float)((tempo - x.Tempo) / 1e7 / seg), mb = (float)((bytes - x.Bytes) / 1048576.0 / seg), mem = (float)(Math.Max(0, memoria - x.Memoria) / 1048576.0 / seg);
                if (cpu > 0 || mb > 0 || mem > 0)
                {
                    Gasto g; agora.TryGetValue(x.Nome, out g);      // junta os processos do mesmo programa
                    g.Processador += Math.Max(0, cpu); g.Arquivos += Math.Max(0, mb); g.Memoria += mem;
                    agora[x.Nome] = g;
                    umPid[x.Nome] = pid;
                }
            }
            x.Tempo = tempo; x.Bytes = bytes; x.Memoria = memoria; x.Visto = volta;
        }

        // Gasto de um programa no segundo que esta aberto (separado de Le para os testes simularem)
        public void Registra(string programa, double processador, double arquivos, double memoria)
        {
            if (processador < 0.005 && arquivos < 0.05 && memoria < 1) return;      // quase nada: nao vale guardar
            List<Gasto> l;
            if (!gastos.TryGetValue(programa, out l)) gastos[programa] = l = new List<Gasto>();
            l.Add(new Gasto { Segundo = Segundos, Processador = (float)processador, Arquivos = (float)arquivos, Memoria = (float)memoria });
        }

        public void FechaSegundo() { Segundos++; }

        // ---- comparacao ----
        public const int MinimoDeVezes = 3, MinimoNormais = 10;
        static readonly string[] Recursos = { "processador", "arquivos", "memoria" };
        static readonly double[] MinimoDoRecurso = { 0.2, 5, 50 };      // 20% de um nucleo, 5 MB/s, 50 MB a mais em um segundo

        // engasgo[s]: true = o segundo s teve engasgo, false = normal, null = fora do jogo.
        // Segundos seguidos com engasgo contam como um momento so, para um carregamento nao valer por varias coincidencias.
        // So entra na lista quem coincidiu 3 vezes ou mais, gastou pelo menos o dobro do normal, e em que
        // o acaso nao explica (menos de 1% de chance, ja descontando quantos programas foram comparados).
        public List<Achado> Compara(bool?[] engasgo)
        {
            var achados = new List<Achado>();
            List<int[]> momentos = Momentos(engasgo);
            int normais = engasgo.Count(e => e == false), ruins = engasgo.Count(e => e == true);
            if (momentos.Count < MinimoDeVezes || normais < MinimoNormais) return achados;
            var candidatos = new List<KeyValuePair<Achado, double>>();
            int comparados = 0;
            foreach (var kv in gastos)
                for (int r = 0; r < Recursos.Length; r++)
                {
                    var v = new double[engasgo.Length];
                    double somaNormal = 0, somaRuim = 0, maior = 0;
                    foreach (Gasto g in kv.Value)
                    {
                        if (g.Segundo >= v.Length || engasgo[g.Segundo] == null) continue;
                        double x = r == 0 ? g.Processador : r == 1 ? g.Arquivos : g.Memoria;
                        v[g.Segundo] = x;
                        if (engasgo[g.Segundo] == true) somaRuim += x; else somaNormal += x;
                        maior = Math.Max(maior, x);
                    }
                    if (maior < MinimoDoRecurso[r]) continue;
                    comparados++;
                    double normal = somaNormal / normais, ruim = somaRuim / ruins, corte = Math.Max(MinimoDoRecurso[r], 2 * normal);
                    int vezes = 0, segundos = 0, picos = 0; double soma = 0;
                    foreach (int[] m in momentos)
                    {
                        bool bateu = false;
                        for (int s = m[0]; s < m[0] + m[1]; s++) if (v[s] >= corte) { bateu = true; segundos++; soma += v[s]; }
                        if (bateu) vezes++;
                    }
                    if (vezes < MinimoDeVezes || ruim < 2 * normal) continue;
                    for (int s = 0; s < v.Length; s++) if (engasgo[s] == false && v[s] >= corte) picos++;
                    var a = new Achado();
                    a.Programa = kv.Key; a.Recurso = Recursos[r]; a.Vezes = vezes; a.Momentos = momentos.Count;
                    a.NoEngasgo = Math.Round(soma / segundos, 3); a.Normal = Math.Round(normal, 3);
                    candidatos.Add(new KeyValuePair<Achado, double>(a, Acaso(momentos, vezes, (picos + 1.0) / (normais + 2.0))));
                }
            // um programa aparece uma vez so, pelo recurso em que a coincidencia e mais forte
            foreach (var c in candidatos.Where(x => x.Value * comparados < 0.01).OrderBy(x => x.Value))
                if (!achados.Any(a => a.Programa == c.Key.Programa)) achados.Add(c.Key);
            return achados.Take(5).ToList();
        }

        // { inicio, quantos segundos } de cada sequencia de segundos com engasgo
        public static List<int[]> Momentos(bool?[] engasgo)
        {
            var l = new List<int[]>();
            for (int s = 0; s < engasgo.Length; s++)
            {
                if (engasgo[s] != true) continue;
                if (s > 0 && engasgo[s - 1] == true) l[l.Count - 1][1]++; else l.Add(new[] { s, 1 });
            }
            return l;
        }

        // Chance de coincidir "vezes" ou mais so por acaso, se o programa tem picos numa fracao "taxa" dos segundos normais
        static double Acaso(List<int[]> momentos, int vezes, double taxa)
        {
            var p = new double[vezes + 1];       // p[k]: chance de k coincidencias ate aqui; a ultima junta "vezes ou mais"
            p[0] = 1;
            foreach (int[] m in momentos)
            {
                double q = 1 - Math.Pow(1 - taxa, m[1]);
                p[vezes] += p[vezes - 1] * q;
                for (int k = vezes - 1; k > 0; k--) p[k] = p[k] * (1 - q) + p[k - 1] * q;
                p[0] *= 1 - q;
            }
            return p[vezes];
        }

        // ---- nome que a pessoa reconhece ----
        static readonly Dictionary<string, string> Conhecidos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "System", "Windows (núcleo do sistema)" }, { "svchost", "Serviços do Windows (svchost)" }, { "MsMpEng", "Antivírus do Windows (Defender)" },
            { "dwm", "Janelas do Windows (dwm)" }, { "SearchIndexer", "Pesquisa do Windows" }, { "TiWorker", "Windows Update (TiWorker)" },
            { "Memory Compression", "Compactação de memória do Windows" }, { "audiodg", "Áudio do Windows" }, { "explorer", "Explorador de Arquivos" } };

        // So no fim da partida: ler a descricao de um .exe com o jogo aberto mexeria no disco
        public void DaNome(List<Achado> achados)
        {
            foreach (Achado a in achados)
            {
                string nome, processo = a.Programa; int pid;
                if (Conhecidos.TryGetValue(processo, out nome)) { a.Programa = nome; continue; }
                try
                {
                    string caminho = umPid.TryGetValue(processo, out pid) ? ModoJogo.CaminhoProcesso(pid) : null;
                    if (caminho == null || !Path.GetFileNameWithoutExtension(caminho).Equals(processo, StringComparison.OrdinalIgnoreCase)) continue;
                    string d = FileVersionInfo.GetVersionInfo(caminho).FileDescription;
                    if (!string.IsNullOrWhiteSpace(d) && d.Length <= 60 && !d.Trim().Equals(processo, StringComparison.OrdinalIgnoreCase)) a.Programa = d.Trim() + " (" + processo + ")";
                }
                catch { }
            }
        }

        public void Dispose()
        {
            if (buffer != IntPtr.Zero) { Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero; }
        }
    }
}

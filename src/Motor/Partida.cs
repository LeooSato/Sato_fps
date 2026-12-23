using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Sato_fps
{
    // O resumo de uma partida: e o que a lista mostra. Fica em texto no comeco do arquivo.
    // Sem nome de conta, de jogador ou caminho de pasta: so o jogo, os numeros, as pecas do PC e a nota que a pessoa escreveu.
    public class ResumoPartida
    {
        public string Quando { get; set; }          // hora do PC, 2026-12-23T21:30:00
        public string Jogo { get; set; }
        public string Nota { get; set; }
        public string Oc { get; set; }
        public string Processador { get; set; }
        public string Placa { get; set; }
        public int Quadros { get; set; }
        public double Segundos { get; set; }        // tempo contado, sem alt-tab e carregamento
        public double Media { get; set; }
        public double Low1 { get; set; }
        public double Pior1 { get; set; }
        public double Pior01 { get; set; }
        public double Engasgo { get; set; }         // % do tempo
        public int Engasgos { get; set; }
        public long Perdidos { get; set; }
        public List<Achado> Achados { get; set; }
        public bool Comparou { get; set; }          // o detetive leu os outros programas
        public ResumoPartida() { Achados = new List<Achado>(); }

        [ScriptIgnore]
        public DateTime Data
        {
            get { DateTime d; return DateTime.TryParseExact(Quando, "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue; }
        }
    }

    public class ItemPartida { public string Arquivo; public ResumoPartida Resumo; }

    public class Limitador { public string Quem, Titulo, Texto; }      // Quem: placa, processador, limite, misto ou vazio

    // Uma partida medida: tempo de cada quadro, sensores por segundo, achados do detetive e o resumo
    public class Partida
    {
        public ResumoPartida Resumo = new ResumoPartida();
        public double[] Fim = new double[0];        // quando cada quadro terminou, em segundos desde o comeco
        public float[] Ms = new float[0];
        public bool[] Travou = new bool[0];         // engasgo, pela regra de MedidorFps.AchaEngasgos
        public double[] Tempos = new double[0];     // hora de cada leitura dos sensores, em segundos desde o comeco
        public Dictionary<string, float[]> Sensores = new Dictionary<string, float[]>();     // pelo Id do Canal; NaN = nao deu para ler

        public double Duracao { get { return Math.Max(Fim.Length == 0 ? 0 : Fim[Fim.Length - 1], Tempos.Length == 0 ? 0 : Tempos[Tempos.Length - 1]); } }

        // ---- montar ----
        // trechos: horas dos quadros (100 ns); leituras: hora e valores dos sensores; detetive pode ser null
        public static Partida Monta(IEnumerable<List<long>> trechos, List<long> horas, List<double[]> leituras, Detetive detetive, ResultadoFps r)
        {
            var p = new Partida();
            var fim = new List<double>(); var ms = new List<float>(); var travou = new List<bool>();
            var listas = trechos.Where(t => t.Count > 0).ToList();
            foreach (List<long> t in listas) t.Sort();
            long zero = listas.Count == 0 ? 0 : listas.Min(t => t[0]);
            foreach (List<long> t in listas.OrderBy(t => t[0]))
            {
                // as mesmas contas de MedidorFps.Calcula: acima de 1 s e pausa e fica de fora
                var q = new List<double>();
                for (int i = 1; i < t.Count; i++)
                {
                    double d = (t[i] - t[i - 1]) / 10000.0;
                    if (d <= 0 || d > 1000) continue;
                    q.Add(d); fim.Add((t[i] - zero) / 1e7); ms.Add((float)d); travou.Add(false);
                }
                int base0 = travou.Count - q.Count;
                foreach (int i in MedidorFps.AchaEngasgos(q)) travou[base0 + i] = true;
            }
            p.Fim = fim.ToArray(); p.Ms = ms.ToArray(); p.Travou = travou.ToArray();

            double ultimo = p.Fim.Length == 0 ? 0 : p.Fim[p.Fim.Length - 1];
            var valem = new List<int>();
            for (int i = 0; i < horas.Count; i++) { double s = (horas[i] - zero) / 1e7; if (s > 0 && s <= ultimo + 1.5) valem.Add(i); }
            p.Tempos = valem.Select(i => (horas[i] - zero) / 1e7).ToArray();
            for (int c = 0; c < Sato_fps.Sensores.Canais.Length; c++)
            {
                var v = valem.Select(i => (float)leituras[i][c]).ToArray();
                if (v.Any(x => !float.IsNaN(x))) p.Sensores[Sato_fps.Sensores.Canais[c].Id] = v;
            }

            ResumoPartida z = p.Resumo;
            if (r != null)
            {
                z.Quadros = r.Quadros; z.Segundos = r.Segundos; z.Media = r.Media; z.Low1 = r.Low1; z.Pior1 = r.Pior1; z.Pior01 = r.Pior01;
                z.Engasgo = r.Engasgo; z.Engasgos = r.Engasgos; z.Perdidos = r.Perdidos;
            }
            if (detetive != null)
            {
                // o detetive anotou todos os segundos, inclusive os de antes do primeiro quadro
                z.Achados = detetive.Compara(p.SegundosComEngasgo(horas.Select(h => (h - zero) / 1e7).ToArray()));
                detetive.DaNome(z.Achados);
                z.Comparou = true;
            }
            return p;
        }

        // Para cada leitura: true = teve engasgo desde a leitura anterior, false = segundo normal, null = o jogo nao estava na tela.
        // O engasgo conta no segundo em que esta o meio dele.
        public bool?[] SegundosComEngasgo() { return segundos ?? (segundos = SegundosComEngasgo(Tempos)); }
        bool?[] segundos;       // a tela pergunta varias vezes

        bool?[] SegundosComEngasgo(double[] tempos)
        {
            var e = new bool?[tempos.Length];
            int s = 0;
            for (int i = 0; i < Fim.Length; i++)
            {
                double meio = Fim[i] - Ms[i] / 2000.0;
                while (s < tempos.Length && tempos[s] < meio) s++;
                if (s == tempos.Length) break;
                if (Travou[i]) e[s] = true; else if (e[s] == null) e[s] = false;
            }
            return e;
        }

        public int MomentosDeEngasgo() { return Detetive.Momentos(SegundosComEngasgo()).Count; }

        public float[] Sensor(int canal)
        {
            float[] v;
            return Sensores.TryGetValue(Sato_fps.Sensores.Canais[canal].Id, out v) ? v : null;
        }

        // ---- quem limita ----
        public const int PlacaNoLimite = 95;

        // Olha cada segundo com o jogo na tela. Metade ou mais com a placa em 95% ou mais: e a placa (a mesma regra da planilha,
        // que usa a mediana). Se sobra placa: FPS parado no mesmo numero e um limite de FPS; senao, e o processador.
        public Limitador QuemLimita()
        {
            var l = new Limitador();
            float[] uso = Sensor(Sato_fps.Sensores.GpuUso);
            bool?[] seg = SegundosComEngasgo();
            var valem = uso == null ? new List<int>() : Enumerable.Range(0, uso.Length).Where(i => seg[i] != null && !float.IsNaN(uso[i])).ToList();
            if (valem.Count < 10) { l.Titulo = "Não deu para saber"; l.Texto = "Faltou a leitura do uso da placa de vídeo nesta partida."; return l; }
            double cheia = 100.0 * valem.Count(i => uso[i] >= PlacaNoLimite) / valem.Count;
            string base1 = "A placa ficou em " + PlacaNoLimite + "% de uso ou mais em " + Math.Round(cheia) + "% do tempo";
            float[] nucleo = Sensor(Sato_fps.Sensores.CpuNucleo);
            var nucleos = nucleo == null ? new List<float>() : valem.Select(i => nucleo[i]).Where(x => !float.IsNaN(x)).OrderBy(x => x).ToList();
            string base2 = nucleos.Count == 0 ? "" : " O núcleo mais ocupado do processador ficou em " + Math.Round(nucleos[nucleos.Count / 2]) + "% na maior parte da partida.";
            double limite = LimiteDeFps();
            if (cheia >= 50)
            {
                l.Quem = "placa"; l.Titulo = "Placa de vídeo";
                l.Texto = base1 + ". Menos qualidade gráfica ou resolução deve dar mais FPS.";
            }
            else if (limite > 0)
            {
                l.Quem = "limite"; l.Titulo = "Parece um limite de FPS";
                l.Texto = base1 + " e o FPS ficou parado perto de " + Math.Round(limite) + ". Isso é típico de V-Sync, limite dentro do jogo ou limite do driver.";
            }
            else if (cheia >= 20)
            {
                l.Quem = "misto"; l.Titulo = "Um pouco de cada";
                l.Texto = base1 + ". No resto, sobrou placa e quem segurou foi o processador." + base2;
            }
            else
            {
                l.Quem = "processador"; l.Titulo = "Processador";
                l.Texto = base1 + ": sobrou placa." + base2 + " Diminuir a qualidade gráfica quase não muda o FPS.";
            }
            return l;
        }

        // FPS em que a partida ficou parada: 70% dos segundos a no maximo 2% da mediana. 0 = nao ficou
        public double LimiteDeFps()
        {
            var porSegundo = new Dictionary<int, double[]>();      // { quadros, ms }
            for (int i = 0; i < Fim.Length; i++)
            {
                double[] x; int s = (int)Fim[i];
                if (!porSegundo.TryGetValue(s, out x)) porSegundo[s] = x = new double[2];
                x[0]++; x[1] += Ms[i];
            }
            var fps = porSegundo.Values.Where(x => x[1] > 500).Select(x => x[0] * 1000 / x[1]).OrderBy(x => x).ToList();
            if (fps.Count < 10) return 0;
            double meio = fps[fps.Count / 2];
            return fps.Count(f => Math.Abs(f - meio) <= meio * 0.02) >= 0.7 * fps.Count ? meio : 0;
        }

        // ---- arquivo: "SATOFPS1", SHA-256 do resto, tamanho e texto do resumo, quadros e sensores compactados ----
        public static int Maximo = 60;                                  // partidas guardadas
        public static long MaximoBytes = 200L * 1024 * 1024;
        const string Extensao = ".partida";
        static readonly byte[] Marca = Encoding.ASCII.GetBytes("SATOFPS1");
        const int MaximoResumo = 256 * 1024, MaximoQuadros = 50 * 1000 * 1000;

        public static string Pasta { get { return Dados.Pasta == null ? null : Dados.Arquivo("partidas"); } }

        // Grava e apaga as mais antigas que passam do limite. Devolve o caminho.
        public string Grava()
        {
            Directory.CreateDirectory(Pasta);
            DateTime d = Resumo.Data == DateTime.MinValue ? DateTime.Now : Resumo.Data;
            string nome = Path.Combine(Pasta, d.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)), arq = nome + Extensao;
            for (int i = 2; File.Exists(arq); i++) arq = nome + "-" + i + Extensao;
            byte[] corpo = Corpo();
            string novo = arq + ".novo";
            using (var f = File.Create(novo))
            using (var sha = SHA256.Create())
            {
                f.Write(Marca, 0, Marca.Length);
                f.Write(sha.ComputeHash(corpo), 0, 32);
                f.Write(corpo, 0, corpo.Length);
            }
            File.Move(novo, arq);
            Limita();
            return arq;
        }

        byte[] Corpo()
        {
            var m = new MemoryStream();
            byte[] resumo = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(Resumo));
            m.Write(BitConverter.GetBytes(resumo.Length), 0, 4);
            m.Write(resumo, 0, resumo.Length);
            using (var z = new DeflateStream(m, CompressionLevel.Optimal, true))
            using (var b = new BufferedStream(z, 65536))
            {
                // quadros em passos de 0,01 ms. Cada sequencia sem buraco guarda o comeco; o arredondamento nao se acumula
                Numero(b, Ms.Length);
                int i = 0; long onde = 0;
                while (i < Ms.Length)
                {
                    int ate = i + 1;
                    while (ate < Ms.Length && Math.Abs(Fim[ate] - Ms[ate] / 1000.0 - Fim[ate - 1]) < 0.00002) ate++;
                    double inicio = Fim[i] - Ms[i] / 1000.0;
                    long marco = Math.Max(onde, Passos(inicio));
                    Numero(b, ate - i); Numero(b, marco - onde);
                    onde = marco;
                    for (; i < ate; i++)
                    {
                        long f = Math.Max(onde, Passos(Fim[i]));
                        Numero(b, (f - onde) << 1 | (Travou[i] ? 1L : 0));
                        onde = f;
                    }
                }
                Numero(b, Tempos.Length); Numero(b, Sensores.Count);
                foreach (double t in Tempos) b.Write(BitConverter.GetBytes((float)t), 0, 4);
                foreach (var kv in Sensores)
                {
                    byte[] id = Encoding.ASCII.GetBytes(kv.Key);
                    Numero(b, id.Length); b.Write(id, 0, id.Length);
                    foreach (float v in kv.Value) b.Write(BitConverter.GetBytes(v), 0, 4);
                }
            }
            return m.ToArray();
        }

        static long Passos(double segundos) { return (long)Math.Round(segundos * 100000); }

        // inteiro de tamanho variavel: 7 bits por byte
        static void Numero(Stream s, long v)
        {
            while (v >= 128) { s.WriteByte((byte)(v & 127 | 128)); v >>= 7; }
            s.WriteByte((byte)v);
        }

        static long LeNumero(Stream s)
        {
            long v = 0;
            for (int bits = 0; bits < 63; bits += 7)
            {
                int b = s.ReadByte();
                if (b < 0) break;
                v |= (long)(b & 127) << bits;
                if (b < 128) return v;
            }
            throw new InvalidDataException("o arquivo da partida está estragado");
        }

        static void LeTudo(Stream s, byte[] b, int quantos)
        {
            for (int n = 0; n < quantos; )
            {
                int k = s.Read(b, n, quantos - n);
                if (k <= 0) throw new InvalidDataException("o arquivo da partida está estragado");
                n += k;
            }
        }

        static ResumoPartida LeResumo(Stream f)
        {
            var b = new byte[4];
            LeTudo(f, b, 4);
            int n = BitConverter.ToInt32(b, 0);
            if (n < 2 || n > MaximoResumo) throw new InvalidDataException("o arquivo da partida está estragado");
            b = new byte[n];
            LeTudo(f, b, n);
            ResumoPartida r = null;
            try { r = new JavaScriptSerializer().Deserialize<ResumoPartida>(Encoding.UTF8.GetString(b)); } catch { }
            if (r == null || r.Data == DateTime.MinValue) throw new InvalidDataException("o arquivo da partida está estragado");
            if (r.Achados == null) r.Achados = new List<Achado>();
            return r;
        }

        // Le a partida inteira. Arquivo estragado: InvalidDataException
        public static Partida Le(string arquivo)
        {
            byte[] tudo = File.ReadAllBytes(arquivo);
            const int cabeca = 40;
            bool certo = tudo.Length > cabeca + 4 && tudo.Take(8).SequenceEqual(Marca);
            if (certo) using (var sha = SHA256.Create()) certo = sha.ComputeHash(tudo, cabeca, tudo.Length - cabeca).SequenceEqual(tudo.Skip(8).Take(32));
            if (!certo) throw new InvalidDataException("o arquivo da partida está estragado");
            var p = new Partida();
            using (var m = new MemoryStream(tudo, cabeca, tudo.Length - cabeca))
            {
                p.Resumo = LeResumo(m);
                using (var b = new BufferedStream(new DeflateStream(m, CompressionMode.Decompress), 65536))
                {
                    long total = LeNumero(b);
                    if (total > MaximoQuadros) throw new InvalidDataException("o arquivo da partida está estragado");
                    p.Fim = new double[total]; p.Ms = new float[total]; p.Travou = new bool[total];
                    long onde = 0;
                    for (int i = 0; i < total; )
                    {
                        long quantos = LeNumero(b);
                        if (quantos < 1 || i + quantos > total) throw new InvalidDataException("o arquivo da partida está estragado");
                        onde += LeNumero(b);
                        for (long k = 0; k < quantos; k++, i++)
                        {
                            long v = LeNumero(b);
                            onde += v >> 1;
                            p.Fim[i] = onde / 100000.0; p.Ms[i] = (v >> 1) / 100f; p.Travou[i] = (v & 1) != 0;
                        }
                    }
                    long leituras = LeNumero(b), canais = LeNumero(b);
                    if (leituras > 1000000 || canais > 64) throw new InvalidDataException("o arquivo da partida está estragado");
                    p.Tempos = Array.ConvertAll(Decimais(b, (int)leituras), x => (double)x);
                    for (int c = 0; c < canais; c++)
                    {
                        var id = new byte[Math.Min(64, LeNumero(b))];
                        LeTudo(b, id, id.Length);
                        p.Sensores[Encoding.ASCII.GetString(id)] = Decimais(b, (int)leituras);
                    }
                }
            }
            return p;
        }

        static float[] Decimais(Stream s, int quantos)
        {
            var b = new byte[quantos * 4]; var v = new float[quantos];
            LeTudo(s, b, b.Length);
            Buffer.BlockCopy(b, 0, v, 0, b.Length);
            return v;
        }

        // ---- lista, da mais nova para a mais antiga (o nome do arquivo e a data) ----
        static List<string> Arquivos()
        {
            if (Pasta == null || !Directory.Exists(Pasta)) return new List<string>();
            return Directory.GetFiles(Pasta, "*" + Extensao).Where(a => a.EndsWith(Extensao, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(a => Path.GetFileNameWithoutExtension(a), StringComparer.OrdinalIgnoreCase).ToList();
        }

        // So le o resumo de cada uma. Um arquivo estragado fica de fora, sem atrapalhar os outros.
        public static List<ItemPartida> Lista(int quantas)
        {
            var l = new List<ItemPartida>();
            foreach (string arq in Arquivos())
            {
                if (l.Count >= quantas) break;
                try
                {
                    using (var f = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        var b = new byte[40];
                        LeTudo(f, b, 40);
                        if (!b.Take(8).SequenceEqual(Marca)) continue;
                        l.Add(new ItemPartida { Arquivo = arq, Resumo = LeResumo(f) });
                    }
                }
                catch (Exception e) { Log.Escreve("fps", Path.GetFileName(arq), "partida não lida: " + e.Message); }
            }
            return l;
        }

        // Fica com as mais novas, ate o limite de quantidade e de espaco (a ultima sempre fica)
        static void Limita()
        {
            long soma = 0; int n = 0;
            foreach (string arq in Arquivos())
            {
                try
                {
                    n++; soma += new FileInfo(arq).Length;
                    if (n > 1 && (n > Maximo || soma > MaximoBytes)) File.Delete(arq);
                }
                catch (Exception e) { Log.Escreve("fps", Path.GetFileName(arq), "partida antiga não saiu: " + e.Message); }
            }
        }

        // Partida inventada, para conferir a tela (--capturas) e para os testes. Nunca e gravada na pasta de verdade.
        public static Partida Exemplo()
        {
            var sorte = new Random(7);
            var trecho = new List<long>(); var horas = new List<long>(); var leituras = new List<double[]>();
            long zero = new DateTime(2026, 1, 1, 21, 30, 0, DateTimeKind.Utc).ToFileTimeUtc(), t = zero;
            var trechos = new List<List<long>> { trecho };
            var detetive = new Detetive(0);
            int[] ruins = { 31, 74, 75, 122, 168, 214, 260, 301, 302, 355, 402, 431 };
            for (int s = 0; s < 480; s++)
            {
                bool fora = s >= 330 && s < 345;        // alt-tab
                double cena = 1 + 0.18 * Math.Sin(s / 23.0) + (s > 200 && s < 290 ? 0.35 : 0), ms = 4.1 * cena;
                if (s == 345) { trecho = new List<long>(); trechos.Add(trecho); t = zero + 345 * 10000000L; }
                long fim = zero + (s + 1) * 10000000L;
                bool ruim = ruins.Contains(s);
                for (int k = 0; !fora && t < fim; k++)
                {
                    double d = ms * (0.88 + 0.24 * sorte.NextDouble()) + (sorte.Next(140) == 0 ? ms * 0.9 : 0);
                    if (ruim && (k == 60 || k == 95)) d = 24 + sorte.Next(38);
                    t += (long)(d * 10000); trecho.Add(t);
                }
                double placa = fora ? 12 : Math.Min(99, 97 - 9 / cena + 3 * sorte.NextDouble() + (cena > 1.2 ? 6 : 0));
                horas.Add(fim);
                leituras.Add(new[] { Math.Round(placa), Math.Round(52 + 22 * (1 - Math.Exp(-s / 70.0)) + sorte.NextDouble()), fora ? 900 : 2400 + sorte.Next(90), fora ? 24 : 78 + placa / 5 + sorte.Next(4),
                    5200 + s * 1.6, 38 + 9 * sorte.NextDouble() + (ruim ? 12 : 0), Math.Min(100, 71 + 14 * sorte.NextDouble() + (ruim ? 15 : 0)), 4480 + sorte.Next(90), 6900 - s * 2.2 });
                detetive.Registra("Programa de exemplo", ruim && s != 122 ? 1.6 + sorte.NextDouble() / 2 : 0.03, 0.2, 0);
                detetive.Registra("Outro programa", 0.3 + sorte.NextDouble() / 5, 1, 0);
                detetive.FechaSegundo();
            }
            Partida p = Monta(trechos, horas, leituras, detetive, MedidorFps.Calcula(trechos));
            detetive.Dispose();
            ResumoPartida r = p.Resumo;
            r.Quando = "2026-01-01T21:30:00"; r.Jogo = "Jogo de exemplo"; r.Nota = "partida inventada"; r.Oc = "";
            r.Processador = "Processador de exemplo"; r.Placa = "Placa de exemplo";
            return p;
        }
    }

    // Le os sensores e os programas uma vez por segundo, enquanto o medidor conta os quadros
    public sealed class Gravador : IDisposable
    {
        readonly ManualResetEvent parar = new ManualResetEvent(false);
        readonly Thread fio;
        readonly List<long> horas = new List<long>();
        readonly List<double[]> leituras = new List<double[]>();
        readonly DateTime inicio = DateTime.Now;
        readonly Detetive detetive;
        bool semProgramas;

        public Gravador(int pidJogo)
        {
            detetive = new Detetive(pidJogo);
            fio = new Thread(Roda);
            fio.IsBackground = true; fio.Name = "gravador";
            fio.Start();
        }

        void Roda()
        {
            Sensores s = null;
            try
            {
                s = new Sensores();
                semProgramas = !detetive.Le();
                // hora pelo relogio de alta precisao, o mesmo dos eventos do medidor: numa sessao longa a hora do Windows
                // pode ser acertada no meio e trocar um engasgo de segundo
                long zero = DateTime.UtcNow.ToFileTimeUtc();
                var relogio = Stopwatch.StartNew();
                long proxima = 1000;
                while (!parar.WaitOne((int)Math.Max(1, proxima - relogio.ElapsedMilliseconds)))
                {
                    // cada leitura vale para o tempo desde a anterior; se atrasou, nao tenta recuperar
                    proxima = Math.Max(proxima + 1000, relogio.ElapsedMilliseconds + 500);
                    double[] v = s.Le();
                    if (!semProgramas && !detetive.Le()) semProgramas = true;
                    horas.Add(zero + relogio.Elapsed.Ticks); leituras.Add(v);
                }
            }
            catch (Exception e) { semProgramas = true; Log.Escreve("fps", "sensores", e.Message); }
            finally { if (s != null) s.Dispose(); }
        }

        public void Para()
        {
            parar.Set();
            if (fio.IsAlive) fio.Join(5000);
        }

        // Fecha a gravacao e guarda a partida. Chamar com o medidor ja parado. Uma falha aqui nao pode custar a planilha.
        public string Termina(List<List<long>> trechos, ResultadoFps r, string jogo, string nota, string oc)
        {
            try
            {
                Para();
                if (r == null || r.Segundos < 30 || Dados.Pasta == null) return null;
                Partida p = Partida.Monta(trechos, horas, leituras, semProgramas || detetive.Segundos != horas.Count ? null : detetive, r);
                p.Resumo.Quando = inicio.ToString("s", CultureInfo.InvariantCulture);
                p.Resumo.Jogo = jogo; p.Resumo.Nota = nota ?? ""; p.Resumo.Oc = oc ?? "";
                p.Resumo.Processador = Hardware.Cpu();
                InfoGpu g = Hardware.GpuPrincipal();
                p.Resumo.Placa = g == null ? "" : g.Nome;
                string arq = p.Grava();
                Log.Escreve("fps", "partida", Path.GetFileName(arq) + ", " + new FileInfo(arq).Length / 1024 + " KB, " + p.Resumo.Achados.Count + " achados");
                return arq;
            }
            catch (Exception e) { Log.Escreve("fps", "partida", "não guardou: " + Sistema.Explica(e)); return null; }
        }

        public void Dispose() { Para(); detetive.Dispose(); }
    }
}

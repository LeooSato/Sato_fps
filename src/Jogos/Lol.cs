using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Sato_fps
{
    public class LolInfo
    {
        public string Pasta, Cfg, Logs, RiotClient;
        public bool Instalado { get { return Pasta != null; } }
    }

    // Uma partida, como o proprio LoL anotou ao terminar
    public class PartidaLol
    {
        public DateTime Quando;
        public double Fps, Oscilacao, Pior;         // media, desvio do tempo de quadro (ms) e pior quadro (ms)
        public double QuadroMs, PlacaMs;            // tempo medio do quadro e quanto dele a placa trabalhou
        public double Segundos;
        public double Travadas;                     // quadros acima de 35 ms por minuto (-1 = sem dado)
        public string Patch, Tela;                  // "16.24", "Sem borda"
        public int Largura, Altura;
        public double Ping = -1, Jitter = -1;       // ms
        public long Perdidos = -1, Recebidos;

        public string Limite
        {
            get
            {
                if (QuadroMs <= 0 || PlacaMs <= 0) return null;
                if (Oscilacao > 0 && Oscilacao < 0.5) return "limite de FPS";        // quadros quase iguais: bateu num limite
                return PlacaMs / QuadroMs >= 0.85 ? "placa de vídeo" : "processador";
            }
        }
    }

    public class ResumoLol
    {
        public int Partidas;
        public double Fps, Oscilacao, Pior, Travadas, Ping;     // medianas
        public List<string> Patches = new List<string>(), Telas = new List<string>(), Resolucoes = new List<string>();
    }

    public class GruposLol
    {
        public List<PartidaLol> A, B;
        public string NomeA, NomeB;
    }

    // League of Legends: o jogo guarda sozinho o FPS e a rede de cada partida em Logs\GameLogs.
    public static class Lol
    {
        public const string Processo = "League of Legends";
        public const string Clientes = "LeagueClient|LeagueClientUx";
        public const string Secao = "Performance";

        public static LolInfo Acha() { return Acha(Valorant.RaizRiot); }

        public static LolInfo Acha(string raizRiot)
        {
            var i = new LolInfo();
            try
            {
                string pasta = Biblioteca.PastaRiot(raizRiot, "league_of_legends");
                if (pasta == null || !Directory.Exists(pasta)) return i;
                i.Pasta = pasta;
                i.RiotClient = Biblioteca.ClienteRiot(raizRiot);
                string cfg = Path.Combine(pasta, @"Config\game.cfg"), logs = Path.Combine(pasta, @"Logs\GameLogs");
                if (File.Exists(cfg)) i.Cfg = cfg;
                if (Directory.Exists(logs)) i.Logs = logs;
            }
            catch (Exception e) { Log.Escreve("lol", "achar", Sistema.Explica(e)); }
            return i;
        }

        // ---- registros das partidas ----
        static double Num(string s) { double d; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0; }

        static string Pega(string texto, string padrao)
        {
            Match m = Regex.Match(texto, padrao);
            return m.Success ? m.Groups[1].Value : null;
        }

        static string LeTexto(string arq)
        {
            using (var fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, Encoding.UTF8)) return sr.ReadToEnd();
        }

        // So os numeros: o registro tem o nome dos jogadores e nada disso e guardado nem mostrado
        public static PartidaLol LePartida(string texto, string rede)
        {
            string fps = Pega(texto, @"Average FPS:\s+([\d.]+)");
            if (fps == null) return null;                       // partida que nao terminou direito
            var p = new PartidaLol();
            p.Fps = Num(fps);
            p.QuadroMs = Num(Pega(texto, @"Average Frame Time:\s+([\d.]+)"));
            p.Oscilacao = Num(Pega(texto, @"\| StdDev Frame Time:\s+([\d.]+)"));
            p.Pior = Num(Pega(texto, @"\| Max Frame Time:\s+([\d.]+)"));
            p.PlacaMs = Num(Pega(texto, @"Ave GPU Frame Time:\s+([\d.]+)"));
            string ultimo = null;
            foreach (Match m in Regex.Matches(texto, @"(?m)^(\d+\.\d+)\|")) ultimo = m.Groups[1].Value;
            p.Segundos = Num(ultimo);
            Match v = Regex.Match(texto, @"Build Version: Version (\d+\.\d+)");
            p.Patch = v.Success ? v.Groups[1].Value : null;
            Match t = Regex.Match(texto, @"InitDevice\(XRes = (\d+), YRes = (\d+)[^)]*\) PresentMode: (\w+)");
            if (t.Success)
            {
                p.Largura = int.Parse(t.Groups[1].Value); p.Altura = int.Parse(t.Groups[2].Value);
                p.Tela = NomeTela(t.Groups[3].Value);
            }
            p.Travadas = -1;
            string faixas = Pega(texto, @"Histogram Buckets:\s+\[([^\]]+)\]"), contas = Pega(texto, @"\| Frame Time Histogram:\s+\[([^\]]+)\]");
            if (faixas != null && contas != null && p.Segundos > 0)
            {
                double[] f = faixas.Split(',').Select(Num).ToArray(), c = contas.Split(',').Select(Num).ToArray();
                // cada conta e dos quadros ATE o valor da faixa: acima de 35 ms sao as que vem depois do 35
                double n = 0;
                for (int i = 0; i < Math.Min(f.Length, c.Length); i++) if (f[i] > 35) n += c[i];
                p.Travadas = n / (p.Segundos / 60);
            }
            if (rede != null) LeRede(rede, p);
            return p;
        }

        static void LeRede(string csv, PartidaLol p)
        {
            string[] linhas = csv.Replace("\r\n", "\n").Split('\n');
            if (linhas.Length < 2) return;
            var cab = linhas[0].Split(',').ToList();
            int rtt = cab.IndexOf("network.rtt_average"), jit = cab.IndexOf("network.rtt_jitter"), per = cab.IndexOf("network.packets_lost"),
                rec = cab.IndexOf("network.packets_received"), st = cab.IndexOf("network.status");
            if (rtt < 0 || st < 0) return;
            var pings = new List<double>(); var jits = new List<double>();
            long perdidos = 0;
            foreach (string l in linhas.Skip(1))
            {
                string[] c = l.Split(',');
                if (c.Length < cab.Count - 1 || c[st] != "Connected") continue;
                double r = Num(c[rtt]) * 1000;
                if (r > 0) pings.Add(r);
                if (jit >= 0) jits.Add(Num(c[jit]) * 1000);
                if (per >= 0) perdidos += (long)Num(c[per]);
                if (rec >= 0) p.Recebidos += (long)Num(c[rec]);
            }
            if (pings.Count == 0) return;
            p.Ping = Mediana(pings); p.Jitter = jits.Count > 0 ? Mediana(jits) : -1; p.Perdidos = perdidos;
        }

        public static string NomeTela(string modo)
        {
            switch (modo)
            {
                case "FullscreenExclusive": return "Tela cheia";
                case "Borderless": return "Sem borda";
                case "Windowed": return "Janela";
                default: return modo;
            }
        }

        // Mais antiga primeiro
        public static List<PartidaLol> Partidas(LolInfo i)
        {
            var l = new List<PartidaLol>();
            if (i.Logs == null) return l;
            foreach (string d in Directory.GetDirectories(i.Logs))
            {
                string nome = Path.GetFileName(d);
                DateTime quando;
                if (!DateTime.TryParseExact(nome, "yyyy-MM-dd'T'HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out quando)) continue;
                string log = Path.Combine(d, nome + "_r3dlog.txt"), rede = Path.Combine(d, nome + "_netstats.csv");
                if (!File.Exists(log)) continue;
                try
                {
                    PartidaLol p = LePartida(LeTexto(log), File.Exists(rede) ? LeTexto(rede) : null);
                    if (p == null) continue;
                    p.Quando = quando;
                    l.Add(p);
                }
                catch (IOException) { }
            }
            return l.OrderBy(p => p.Quando).ToList();
        }

        public static double Mediana(IEnumerable<double> v)
        {
            var o = v.OrderBy(x => x).ToList();
            if (o.Count == 0) return 0;
            return o.Count % 2 == 1 ? o[o.Count / 2] : (o[o.Count / 2 - 1] + o[o.Count / 2]) / 2;
        }

        public static ResumoLol Resume(List<PartidaLol> l)
        {
            var r = new ResumoLol();
            r.Partidas = l.Count;
            if (l.Count == 0) return r;
            r.Fps = Mediana(l.Select(p => p.Fps)); r.Oscilacao = Mediana(l.Select(p => p.Oscilacao)); r.Pior = Mediana(l.Select(p => p.Pior));
            var t = l.Where(p => p.Travadas >= 0).Select(p => p.Travadas).ToList(); r.Travadas = t.Count == 0 ? -1 : Mediana(t);
            var g = l.Where(p => p.Ping >= 0).Select(p => p.Ping).ToList(); r.Ping = g.Count == 0 ? -1 : Mediana(g);
            r.Patches = l.Select(p => p.Patch).Where(x => x != null).Distinct().ToList();
            r.Telas = l.Select(p => p.Tela).Where(x => x != null).Distinct().ToList();
            r.Resolucoes = l.Where(p => p.Largura > 0).Select(p => p.Largura + "x" + p.Altura).Distinct().ToList();
            return r;
        }

        // Partidas jogadas depois do modo hard: a primeira ate 3 horas depois dele, e as seguintes enquanto
        // a pausa entre uma e outra for de ate 1 hora (a mesma sessao de jogo)
        public static HashSet<PartidaLol> ComHard(List<PartidaLol> l, List<DateTime> usos)
        {
            var com = new HashSet<PartidaLol>();
            PartidaLol antes = null;
            foreach (PartidaLol p in l)
            {
                bool perto = usos.Any(u => u <= p.Quando && (p.Quando - u).TotalHours <= 3);
                if (perto || (antes != null && com.Contains(antes) && (p.Quando - antes.Quando.AddSeconds(antes.Segundos)).TotalHours <= 1)) com.Add(p);
                antes = p;
            }
            return com;
        }

        // Divide as partidas em dois grupos: "patch" (o atual e o anterior), "hard" (sem e com o modo hard) ou "ultimas" (as 10 ultimas e as 10 de antes). null = faltam partidas (3 de cada lado).
        public static GruposLol Divide(string modo, List<PartidaLol> l, List<DateTime> usosHard)
        {
            var g = new GruposLol();
            if (modo == "patch")
            {
                var patches = l.Where(p => p.Patch != null).Select(p => p.Patch).Distinct().ToList();       // ja vem pela data
                if (patches.Count < 2) return null;
                g.NomeB = patches[patches.Count - 1]; g.NomeA = patches[patches.Count - 2];
                g.A = l.Where(p => p.Patch == g.NomeA).ToList(); g.B = l.Where(p => p.Patch == g.NomeB).ToList();
                g.NomeA = "Patch " + g.NomeA; g.NomeB = "Patch " + g.NomeB;
            }
            else if (modo == "hard")
            {
                var com = ComHard(l, usosHard);
                g.A = l.Where(p => !com.Contains(p)).ToList(); g.B = l.Where(com.Contains).ToList();
                g.NomeA = "Sem modo hard"; g.NomeB = "Com modo hard";
            }
            else
            {
                g.B = l.Skip(Math.Max(0, l.Count - 10)).ToList();
                g.A = l.Take(l.Count - g.B.Count).ToList(); g.A = g.A.Skip(Math.Max(0, g.A.Count - 10)).ToList();
                g.NomeA = "As " + g.A.Count + " de antes"; g.NomeB = "As " + g.B.Count + " últimas";
            }
            return g.A.Count < 3 || g.B.Count < 3 ? null : g;
        }

        // O que mudou junto entre dois periodos: com isto, a diferenca de FPS nao prova nada sozinha
        public static List<string> MudouJunto(ResumoLol a, ResumoLol b)
        {
            var l = new List<string>();
            Action<string, List<string>, List<string>> ve = (nome, x, y) =>
            {
                if (x.Count == 0 || y.Count == 0 || new HashSet<string>(x).SetEquals(y)) return;
                l.Add(nome + ": " + string.Join(" e ", x) + " → " + string.Join(" e ", y));
            };
            ve("patch", a.Patches, b.Patches); ve("modo de tela", a.Telas, b.Telas); ve("resolução", a.Resolucoes, b.Resolucoes);
            return l;
        }

        // ---- game.cfg ----
        // Numeros do FrameCapType: vem do WelFedTed/LoL-Config, da comunidade. A Riot nao documenta.
        public static string NomeLimite(string v)
        {
            switch (v)
            {
                case "2": return "240"; case "3": return "25"; case "4": return "30"; case "5": return "60"; case "6": return "80";
                case "7": return "120"; case "8": return "144"; case "9": return "200"; case "10": return "Sem limite";
                default: return v ?? "?";
            }
        }

        public static string NomeModo(string v) { return v == "0" ? "Tela cheia" : v == "1" ? "Janela" : v == "2" ? "Sem borda" : v ?? "?"; }

        public static string NomeQualidade(string v)
        {
            switch (v) { case "0": return "Muito baixa"; case "1": return "Baixa"; case "2": return "Média"; case "3": return "Alta"; case "4": return "Muito alta"; default: return v ?? "?"; }
        }

        public static List<Ajuste> Ajustes(LolInfo i, int hz)
        {
            var l = new List<Ajuste>();
            string arq = i.Cfg, processos = Processo + "|" + Clientes;
            var a = new Ajuste();
            a.Id = "lol-limite-fps"; a.Secao = "lol"; a.Icone = Icones.Velocidade;
            a.Titulo = "LoL sem limite de FPS";
            a.Descricao = "Tira o limite de quadros do jogo" + (hz > 0 ? ", que fica abaixo dos " + hz + " Hz do seu monitor" : "") + ". Só faz diferença nas horas em que o FPS encosta no limite.";
            a.Nota = "O valor vem da comunidade, a Riot não documenta. Depois de uma partida, confira aqui se o jogo aceitou. No jogo fica em Configurações > Vídeo > Limite de quadros.";
            a.Efeitos = new[] { "Mais FPS" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => new List<Op> { new OpIni(arq, Secao, "FrameCapType", "10", processos) };
            a.NaoSeAplica = () =>
            {
                if (arq == null) return "abra uma partida do LoL uma vez para ele criar as configurações";
                if (OpIni.AlgumAberto(processos) && !a.CriaOps().All(o => o.NoAlvo())) return "feche o LoL e o cliente antes (ele regrava o arquivo)";
                int limite;
                if (hz > 0 && int.TryParse(NomeLimite(Ini.Le(arq, Secao, "FrameCapType")), out limite) && limite >= hz) return "o limite de " + limite + " já passa dos " + hz + " Hz do monitor";
                return null;
            };
            l.Add(a);

            var v = new Ajuste();
            v.Id = "lol-vsync"; v.Secao = "lol"; v.Icone = Icones.Monitor;
            v.Titulo = "VSync desligado no LoL";
            v.Descricao = "Com VSync, o jogo espera o monitor antes de cada quadro, e o clique demora mais para aparecer.";
            v.Nota = "Sem VSync pode aparecer um corte na imagem em movimentos rápidos.";
            v.Efeitos = new[] { "Menos atraso" }; v.Prova = "Comprovado";
            v.CriaOps = () => new List<Op> { new OpIni(arq, "General", "WaitForVerticalSync", "0", processos) };
            v.NaoSeAplica = () => arq == null ? "abra uma partida do LoL uma vez para ele criar as configurações"
                                : OpIni.AlgumAberto(processos) && !v.CriaOps().All(o => o.NoAlvo()) ? "feche o LoL e o cliente antes (ele regrava o arquivo)" : null;
            l.Add(v);
            return l;
        }

        public static Ajuste Busca(string id)
        {
            if (id == null || !id.StartsWith("lol-")) return null;
            return Ajustes(Acha(), 0).FirstOrDefault(x => x.Id == id);
        }
    }
}

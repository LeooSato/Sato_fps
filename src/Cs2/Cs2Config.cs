using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Sato_fps
{
    public class Cs2Info
    {
        public string Steam, Pasta, Exe, Conta, ArquivoVideo;
        public string ArquivoUsuario, ArquivoMaquina;       // mira, arma e sensibilidade; radar e interface
        public bool Instalado { get { return Exe != null; } }
    }

    public static class Cs2Config
    {
        const string Relativo = @"game\bin\win64\cs2.exe";
        const string Video = @"730\local\cfg\cs2_video.txt";

        public static Cs2Info Acha()
        {
            var i = new Cs2Info();
            string steam = Registro.LeTexto(Raiz.HKCU, @"Software\Valve\Steam", "SteamPath")
                        ?? Registro.LeTexto(Raiz.HKLM, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
            if (steam != null)
            {
                steam = steam.Replace('/', '\\');
                if (Directory.Exists(steam)) i.Steam = steam;
            }

            foreach (string k in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 730",
                                         @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 730" })
            {
                string p = Registro.LeTexto(Raiz.HKLM, k, "InstallLocation");
                if (!string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, Relativo))) { i.Pasta = p; break; }
            }
            if (i.Pasta == null && i.Steam != null) i.Pasta = DasBibliotecas(i.Steam);
            if (i.Pasta != null) i.Exe = Path.Combine(i.Pasta, Relativo);

            if (i.Steam != null)
            {
                string userdata = Path.Combine(i.Steam, "userdata");
                int? ativa = Registro.LeInt(Raiz.HKCU, @"Software\Valve\Steam\ActiveProcess", "ActiveUser");
                string arq = null;
                if (ativa.HasValue && ativa.Value != 0)
                {
                    string f = Path.Combine(userdata, unchecked((uint)ativa.Value).ToString(), Video);
                    if (File.Exists(f)) arq = f;
                }
                if (arq == null && Directory.Exists(userdata))
                    arq = Directory.GetDirectories(userdata).Select(d => Path.Combine(d, Video))
                                   .Where(File.Exists).OrderByDescending(f => File.GetLastWriteTime(f)).FirstOrDefault();
                if (arq != null)
                {
                    i.ArquivoVideo = arq;
                    i.Conta = new DirectoryInfo(arq).Parent.Parent.Parent.Parent.Name;
                    i.ArquivoUsuario = AoLado(arq, "cs2_user_convars_0_slot0.vcfg");
                    i.ArquivoMaquina = AoLado(arq, "cs2_machine_convars.vcfg");
                }
            }
            return i;
        }

        static string AoLado(string arquivo, string nome)
        {
            string f = Path.Combine(Path.GetDirectoryName(arquivo), nome);
            return File.Exists(f) ? f : null;
        }

        // Steam com o jogo em outro disco: steamapps\libraryfolders.vdf lista as bibliotecas
        static string DasBibliotecas(string steam)
        {
            var bibliotecas = new List<string> { steam };
            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    bibliotecas.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            foreach (string b in bibliotecas)
            {
                string p = Path.Combine(b, @"steamapps\common\Counter-Strike Global Offensive");
                if (File.Exists(Path.Combine(p, Relativo))) return p;
            }
            return null;
        }

        public static bool AbertoSimulado;           // nos testes
        public static bool Rodando() { return Sistema.Simulado ? AbertoSimulado : Process.GetProcessesByName("cs2").Length > 0; }

        static readonly Regex Linha = new Regex("\"([^\"]+)\"\\s+\"([^\"]*)\"");

        public static Dictionary<string, string> Le(string arquivo)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (arquivo == null || !File.Exists(arquivo)) return d;
            foreach (Match m in Linha.Matches(File.ReadAllText(arquivo))) d[m.Groups[1].Value] = m.Groups[2].Value;
            return d;
        }

        // Muda um valor mantendo o resto do arquivo igual. A chave precisa abrir a linha: nome de jogador nao confunde.
        public static void Muda(string arquivo, string chave, string valor)
        {
            string texto = File.ReadAllText(arquivo);
            var rx = new Regex("^([ \\t]*\"" + Regex.Escape(chave) + "\"[ \\t]+\")([^\"\\r\\n]*)(\")", RegexOptions.IgnoreCase | RegexOptions.Multiline);
            if (rx.IsMatch(texto))
                texto = rx.Replace(texto, m => m.Groups[1].Value + valor + m.Groups[3].Value, 1);
            else if (EhVcfg(arquivo)) throw new InvalidDataException("o CS2 não tem mais o campo " + chave);
            else
            {
                string fimLinha = texto.Contains("\r\n") ? "\r\n" : "\n";
                int fim = texto.LastIndexOf('}');
                if (fim < 0) throw new InvalidDataException("cs2_video.txt em formato desconhecido");
                texto = texto.Substring(0, fim) + "\t\"" + chave + "\"\t\t\"" + valor + "\"" + fimLinha + texto.Substring(fim);
            }
            File.WriteAllText(arquivo, texto, new UTF8Encoding(false));
        }

        public static void Remove(string arquivo, string chave)
        {
            string texto = File.ReadAllText(arquivo);
            var rx = new Regex("^[ \\t]*\"" + Regex.Escape(chave) + "\"[ \\t]+\"[^\"\\r\\n]*\"[ \\t]*\\r?\\n?", RegexOptions.IgnoreCase | RegexOptions.Multiline);
            File.WriteAllText(arquivo, rx.Replace(texto, "", 1), new UTF8Encoding(false));
        }

        // Copia do arquivo antes da primeira mudanca do app
        public static void Copia(string arquivo)
        {
            string copia = Path.Combine(Path.GetDirectoryName(arquivo), Path.GetFileNameWithoutExtension(arquivo) + ".antes-do-sato_fps.txt");
            if (!File.Exists(copia)) File.Copy(arquivo, copia);
        }

        // Os .vcfg tem um bloco dentro do outro e o jogo decide o que existe la: o app so troca valor que ja esta no arquivo
        public static bool EhVcfg(string arquivo) { return arquivo.EndsWith(".vcfg", StringComparison.OrdinalIgnoreCase); }

        public static string ModoTela(Dictionary<string, string> v)
        {
            string tela, coop;
            v.TryGetValue("setting.fullscreen", out tela);
            v.TryGetValue("setting.coop_fullscreen", out coop);
            if (tela == "1") return coop == "1" ? "Tela cheia em janela" : "Tela cheia";
            return "Janela";
        }

        public static int Inteiro(Dictionary<string, string> v, string chave)
        {
            string s; int n;
            return v.TryGetValue(chave, out s) && int.TryParse(s, out n) ? n : 0;
        }

        // Ajustes do painel do CS2
        public static List<Ajuste> Ajustes(Cs2Info cs, InfoMonitor mon)
        {
            var l = new List<Ajuste>();
            if (cs.ArquivoVideo == null) return l;
            var v = Le(cs.ArquivoVideo);
            string arq = cs.ArquivoVideo;
            Func<string> fechado = () => Rodando() ? "feche o CS2 antes (ele regrava o arquivo ao sair)" : null;

            int w = Inteiro(v, "setting.defaultres"), h = Inteiro(v, "setting.defaultresheight");
            var hzs = Hardware.Frequencias(mon.Dispositivo, w, h);
            int max = hzs.Count > 0 ? hzs.Max() : 0;
            var a = new Ajuste();
            a.Id = "cs2-hz"; a.Secao = "cs2"; a.Icone = Icones.Monitor;
            a.Titulo = "Frequência do CS2 no máximo do monitor";
            a.Descricao = max > 0 ? "Em " + w + "x" + h + " o monitor aceita até " + max + " Hz. O CS2 está em " + Inteiro(v, "setting.refreshrate_numerator") + " Hz."
                                  : "A sua placa não lista " + w + "x" + h + ", então não sei a frequência máxima nela.";
            a.Nota = "Vale para Tela cheia. Em janela, o CS2 usa a frequência do Windows.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Comprovado";
            a.CriaOps = () => new List<Op> { new OpCs2(arq, "setting.refreshrate_numerator", max.ToString()), new OpCs2(arq, "setting.refreshrate_denominator", "1") };
            a.NaoSeAplica = () => max == 0 ? "a placa não lista essa resolução" : fechado();
            l.Add(a);

            string gpu = Hardware.FabricanteGpu();
            a = new Ajuste();
            a.Id = "cs2-latencia"; a.Secao = "cs2"; a.Icone = Icones.Velocidade;
            a.Titulo = gpu == "NVIDIA" ? "NVIDIA Reflex ligado" : "AMD Anti-Lag 2 ligado";
            a.Descricao = "Diminui o atraso entre o clique e a imagem, sem perder FPS.";
            a.Nota = "No jogo: Vídeo > Avançado > " + (gpu == "NVIDIA" ? "NVIDIA Reflex" : "AMD Anti-Lag 2.0") + ".";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Comprovado";
            a.CriaOps = () => new List<Op> { new OpCs2(arq, "setting.r_low_latency", "1") };
            a.NaoSeAplica = () => gpu == "AMD" || gpu == "NVIDIA" ? fechado() : "só existe em placas AMD e NVIDIA";
            l.Add(a);

            a = new Ajuste();
            a.Id = "hz-windows"; a.Secao = "cs2"; a.Icone = Icones.Monitor;
            a.Titulo = "Windows na frequência máxima";
            a.Descricao = "A área de trabalho está em " + mon.HzAtual + " Hz; o monitor aceita " + mon.HzMaxNaResolucao + " Hz em " + mon.Largura + "x" + mon.Altura + ".";
            a.Nota = "É a frequência que o CS2 usa em janela e tela cheia em janela.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Comprovado";
            a.CriaOps = () => new List<Op> { new OpHz(mon.Dispositivo, mon.HzMaxNaResolucao) };
            l.Add(a);
            return l;
        }
    }

    // Um valor do cs2_video.txt ou dos .vcfg do CS2
    public class OpCs2 : Op
    {
        public string Arquivo, Item, Valor;
        public OpCs2(string arquivo, string item, string valor) { Arquivo = arquivo; Item = item; Valor = valor; }

        public override string Tipo { get { return "cs2"; } }
        public override string Alvo { get { return Arquivo + "|" + Item; } }
        public override string Descricao { get { return "CS2: " + Item + " = " + Valor; } }

        public override bool NoAlvo()
        {
            string v;
            return Cs2Config.Le(Arquivo).TryGetValue(Item, out v) && MesmoValor(v, Valor);
        }

        // O jogo regrava do jeito dele: 1 ou 1.000000, true ou 1
        public static bool MesmoValor(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            double x, y;
            return Numero(a, out x) && Numero(b, out y) && Math.Abs(x - y) < 0.0005;
        }

        static bool Numero(string s, out double v)
        {
            if (s == "true" || s == "false") { v = s == "true" ? 1 : 0; return true; }
            return double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v);
        }

        public override Original Captura()
        {
            Original o = Novo();
            string v;
            o.Existia = Cs2Config.Le(Arquivo).TryGetValue(Item, out v);
            o.Valor = v;
            return o;
        }

        public override void Aplica(Original original)
        {
            if (Cs2Config.Rodando()) throw new InvalidOperationException("feche o CS2 antes");
            Cs2Config.Copia(Arquivo);
            Cs2Config.Muda(Arquivo, Item, Valor);
        }

        public static void Restaura(Original o)
        {
            if (Cs2Config.Rodando()) throw new InvalidOperationException("feche o CS2 antes");
            string[] p = o.Alvo.Split('|');
            if (!File.Exists(p[0])) return;
            if (Cs2Config.EhVcfg(p[0]) && !Cs2Config.Le(p[0]).ContainsKey(p[1])) return;        // o jogo tirou o campo: nada para voltar
            if (o.Existia) Cs2Config.Muda(p[0], p[1], o.Valor);
            else Cs2Config.Remove(p[0], p[1]);
        }
    }

    // Frequencia da tela do Windows
    public class OpHz : Op
    {
        public string Tela;
        public int Hz;
        public OpHz(string tela, int hz) { Tela = tela; Hz = hz; }

        static Dictionary<string, int> falsos = new Dictionary<string, int>();
        public static void Simula(string tela, int hz) { falsos[tela ?? ""] = hz; }

        public override string Tipo { get { return "hz"; } }
        public override string Alvo { get { return Tela ?? ""; } }
        public override string Descricao { get { return "tela do Windows em " + Hz + " Hz"; } }

        static int Atual(string tela)
        {
            if (Sistema.Simulado) { int f; return falsos.TryGetValue(tela ?? "", out f) ? f : 60; }
            var dm = Hardware.NovoModo();
            return Hardware.EnumDisplaySettings(tela, Hardware.ModoAtual, ref dm) ? dm.dmDisplayFrequency : 0;
        }

        public override bool NoAlvo() { return Atual(Tela) >= Hz; }

        public override Original Captura()
        {
            Original o = Novo();
            o.Existia = true;
            o.Valor = Atual(Tela).ToString();
            return o;
        }

        public override void Aplica(Original original) { Define(Tela, Hz); }

        public static void Restaura(Original o)
        {
            int hz;
            if (int.TryParse(o.Valor, out hz) && hz > 1) Define(o.Alvo.Length == 0 ? null : o.Alvo, hz);
        }

        static void Define(string tela, int hz)
        {
            if (Sistema.Simulado) { falsos[tela ?? ""] = hz; return; }
            var dm = Hardware.NovoModo();
            if (!Hardware.EnumDisplaySettings(tela, Hardware.ModoAtual, ref dm)) throw new InvalidOperationException("não achei a tela");
            if (!Hardware.Frequencias(tela, dm.dmPelsWidth, dm.dmPelsHeight).Contains(hz))
                throw new InvalidOperationException("o monitor não aceita " + hz + " Hz nessa resolução");
            dm.dmDisplayFrequency = hz;
            dm.dmFields = 0x400000;          // DM_DISPLAYFREQUENCY
            int rc = Hardware.ChangeDisplaySettingsEx(tela, ref dm, IntPtr.Zero, 0x01 /* CDS_UPDATEREGISTRY */, IntPtr.Zero);
            if (rc != 0) throw new InvalidOperationException("o Windows recusou a frequência (código " + rc + ")");
        }
    }
}

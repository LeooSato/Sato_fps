using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;

namespace Sato_fps
{
    public class JogoInstalado
    {
        public string Id, Nome, Launcher, Pasta;
        public string Icone;                // .exe ou .ico
        public string Url;                  // steam://, com.epicgames... ou shell:AppsFolder\...
        public string Exe, Argumentos;      // quando abre por um .exe
        public string Painel;               // pagina propria no app: cs2, valorant, lol
        public bool DaParaAbrir { get { return Url != null || (Exe != null && File.Exists(Exe)); } }

        // Como a pessoa, nao como administrador: launcher e jogo nao devem abrir elevados
        public void Abre()
        {
            if (Url != null) Sistema.AbreEnderecoComoUsuario(Url);
            else Sistema.AbreComoUsuario(Exe, Argumentos);
        }
    }

    // Jogos instalados neste PC, pelos arquivos que cada launcher deixa. So leitura.
    public static class Biblioteca
    {
        // Vem na Steam mas nao sao jogos
        static readonly HashSet<string> SteamNaoEJogo = new HashSet<string> {
            "228980", "431960", "629520", "250820", "365670", "993090", "1905180", "388080", "1070560", "1391110", "1628350",
            "1493710", "2180100", "1826330", "1161040", "223850", "1066890", "891390", "667720", "1173510", "1840", "431730" };

        static readonly object trava = new object();
        static List<JogoInstalado> lidos;

        public static List<JogoInstalado> Lista(bool deNovo)
        {
            lock (trava)
            {
                if (lidos != null && !deNovo) return lidos;
                exes.Clear();
                var l = new List<JogoInstalado>();
                foreach (Func<List<JogoInstalado>> fonte in new Func<List<JogoInstalado>>[] { () => Steam(PastaSteam()), () => Riot(Valorant.RaizRiot), () => Epic(PastaEpic), Ea, Gog, Xbox })
                {
                    try { l.AddRange(fonte()); }
                    catch (Exception e) { Log.Escreve("biblioteca", fonte.Method.Name, Sistema.Explica(e)); }
                }
                lidos = l.GroupBy(j => j.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                         .OrderBy(j => j.Painel == null).ThenBy(j => j.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
                return lidos;
            }
        }

        public static JogoInstalado Busca(string id)
        {
            return Lista(false).FirstOrDefault(j => string.Equals(j.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        // O jogo da biblioteca que mora na pasta deste programa
        public static JogoInstalado DoCaminho(string caminho)
        {
            if (caminho == null) return null;
            return Lista(false).Where(j => j.Pasta != null && caminho.StartsWith(j.Pasta.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                               .OrderByDescending(j => j.Pasta.Length).FirstOrDefault();
        }

        // ---- o programa que desenha o jogo ----
        static readonly Dictionary<string, string> exes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Regex NaoEJogo = new Regex("unins|setup|install|crash|launcher|redist|dxwebsetup|dotnet|anticheat|battleye|beservice|helper|updater|report|cefprocess|subprocess|prereq|touchup|cleanup|activation|benchmark|server|editor|^vc_", RegexOptions.IgnoreCase);
        static readonly Regex Amostra = new Regex(@"(trial|showcase|demo)\.exe$", RegexOptions.IgnoreCase);     // ao lado do jogo completo, fica por ultimo
        static readonly Regex PastaDeApoio = new Regex(@"^[_.]|redist|anticheat|battleye|directx|installer|^(engine|support|tools|sdk)$", RegexOptions.IgnoreCase);

        // E o .exe do jogo, nao o do launcher, que o Windows usa nas preferencias por programa. null = nao achou.
        // Jogo do Xbox fica de fora: ele nao e guardado pelo caminho do .exe.
        public static string ExeDoJogo(JogoInstalado j)
        {
            if (j.Pasta == null || j.Launcher == "Xbox") return null;
            lock (trava)
            {
                string exe;
                if (exes.TryGetValue(j.Pasta, out exe)) return exe;
                string conhecido = j.Painel == "cs2" ? @"game\bin\win64\cs2.exe" : j.Painel == "lol" ? @"Game\League of Legends.exe"
                                 : j.Painel == "valorant" ? @"live\ShooterGame\Binaries\Win64\" + Valorant.Processo + ".exe" : null;
                if (conhecido != null) exe = File.Exists(Path.Combine(j.Pasta, conhecido)) ? Path.Combine(j.Pasta, conhecido) : null;
                else exe = ProcuraExe(j.Pasta);
                exes[j.Pasta] = exe;
                return exe;
            }
        }

        // Jogo feito na Unreal: o "...-Shipping.exe". Nos outros, o maior .exe da pasta mais rasa que tiver um.
        public static string ProcuraExe(string raiz)
        {
            var nivel = new List<string> { raiz };
            string raso = null;
            for (int fundo = 0, vistas = 0; fundo < 6 && nivel.Count > 0; fundo++)
            {
                var achados = new List<FileInfo>();
                var proximo = new List<string>();
                foreach (string pasta in nivel)
                {
                    if (++vistas > 600) break;        // jogo com milhares de pastas: o .exe nao esta tao escondido
                    try
                    {
                        achados.AddRange(new DirectoryInfo(pasta).GetFiles("*.exe").Where(f => !NaoEJogo.IsMatch(f.Name)));
                        proximo.AddRange(Directory.GetDirectories(pasta).Where(d => !PastaDeApoio.IsMatch(Path.GetFileName(d))));
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (IOException) { }
                }
                FileInfo maior = achados.OrderBy(f => Amostra.IsMatch(f.Name)).ThenByDescending(f => f.Length).FirstOrDefault();
                FileInfo unreal = achados.Where(f => f.Name.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f.Length).FirstOrDefault();
                if (unreal != null) return unreal.FullName;
                if (raso == null && maior != null) raso = maior.FullName;
                nivel = proximo;
            }
            return raso;
        }

        // Tira (TM), (R) e espacos a mais dos nomes
        public static string Limpa(string nome)
        {
            return Regex.Replace(Regex.Replace(nome ?? "", "[\u2122\u00AE\u00A9]", ""), @"\s+", " ").Trim();
        }

        // ---- Steam: steamapps\appmanifest_<id>.acf em cada biblioteca ----
        static string PastaSteam() { string s = Limpeza.PastaSteam(); return s; }

        static string Vdf(string texto, string chave)
        {
            Match m = Regex.Match(texto, "\"" + chave + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        public static List<JogoInstalado> Steam(string steam)
        {
            var l = new List<JogoInstalado>();
            if (steam == null || !Directory.Exists(steam)) return l;
            var bibliotecas = new List<string> { steam };
            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    bibliotecas.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            foreach (string b in bibliotecas.Select(x => x.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string apps = Path.Combine(b, "steamapps");
                if (!Directory.Exists(apps)) continue;
                foreach (string arq in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    string t = File.ReadAllText(arq, Encoding.UTF8);
                    string id = Vdf(t, "appid"), pasta = Vdf(t, "installdir"), nome = Limpa(Vdf(t, "name"));
                    int estado; int.TryParse(Vdf(t, "StateFlags"), out estado);
                    if (id == null || pasta == null || nome.Length == 0 || (estado & 4) == 0) continue;      // 4 = instalado
                    if (SteamNaoEJogo.Contains(id) || Regex.IsMatch(nome, "^(Proton|Steam Linux Runtime|Steamworks)|Dedicated Server|\\bSDK\\b", RegexOptions.IgnoreCase)) continue;
                    var j = new JogoInstalado();
                    j.Id = "steam-" + id; j.Nome = nome; j.Launcher = "Steam";
                    j.Pasta = Path.Combine(apps, "common", pasta);
                    if (!Directory.Exists(j.Pasta)) continue;
                    j.Url = "steam://rungameid/" + id;
                    string ico = Registro.LeTexto(Raiz.HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + id, "DisplayIcon");
                    j.Icone = ico != null && File.Exists(ico) ? ico : null;
                    if (id == "730") j.Painel = "cs2";
                    l.Add(j);
                }
            }
            return l;
        }

        // ---- Riot: Metadata\<produto>.live\*.product_settings.yaml ----
        static readonly string[][] ProdutosRiot = {
            new[] { "league_of_legends", "League of Legends", "lol", "LeagueClient.exe" },
            new[] { "valorant", "Valorant", "valorant", @"VALORANT.exe" },
            new[] { "teamfighttactics", "Teamfight Tactics", null, null },
            new[] { "bacon", "Legends of Runeterra", null, "LoR.exe" },
            new[] { "lion", "2XKO", null, null } };

        public static List<JogoInstalado> Riot(string raiz)
        {
            var l = new List<JogoInstalado>();
            string client = ClienteRiot(raiz);
            if (client == null) return l;
            foreach (string[] p in ProdutosRiot)
            {
                string pasta = PastaRiot(raiz, p[0]);
                if (pasta == null || !Directory.Exists(pasta)) continue;
                var j = new JogoInstalado();
                j.Id = "riot-" + p[0]; j.Nome = p[1]; j.Launcher = "Riot"; j.Painel = p[2];
                // o Valorant informa ...\VALORANT\live; a raiz do jogo e a pasta de cima
                j.Pasta = string.Equals(Path.GetFileName(pasta), "live", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(pasta) : pasta;
                j.Exe = client; j.Argumentos = "--launch-product=" + p[0] + " --launch-patchline=live";
                string exe = p[3] == null ? null : Path.Combine(pasta, p[3]);
                if (exe == null || !File.Exists(exe)) exe = PrimeiroExe(pasta);
                j.Icone = exe ?? client;
                l.Add(j);
            }
            return l;
        }

        public static string PastaRiot(string raiz, string produto)
        {
            string yaml = Path.Combine(raiz, "Metadata", produto + ".live", produto + ".live.product_settings.yaml");
            if (!File.Exists(yaml)) return null;
            Match m = Regex.Match(File.ReadAllText(yaml), "product_install_full_path:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value.Replace('/', '\\').TrimEnd('\\') : null;
        }

        public static string ClienteRiot(string raiz)
        {
            string json = Path.Combine(raiz, "RiotClientInstalls.json");
            if (!File.Exists(json)) return null;
            Match m = Regex.Match(File.ReadAllText(json), "\"rc_default\"\\s*:\\s*\"([^\"]+)\"");
            string exe = m.Success ? m.Groups[1].Value.Replace('/', '\\') : null;
            return exe != null && File.Exists(exe) ? exe : null;
        }

        static string PrimeiroExe(string pasta)
        {
            try { return Directory.GetFiles(pasta, "*.exe").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault(); }
            catch { return null; }
        }

        // ---- Epic: um .item (JSON) por jogo ----
        static readonly string PastaEpic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");

        public static List<JogoInstalado> Epic(string manifestos)
        {
            var l = new List<JogoInstalado>();
            if (!Directory.Exists(manifestos)) return l;
            foreach (string arq in Directory.GetFiles(manifestos, "*.item"))
            {
                Dictionary<string, object> d;
                try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(arq, Encoding.UTF8)); }
                catch { continue; }
                Func<string, string> v = k => { object o; return d.TryGetValue(k, out o) && o != null ? o.ToString() : null; };
                string app = v("AppName"), nome = Limpa(v("DisplayName")), pasta = v("InstallLocation");
                if (app == null || nome.Length == 0 || pasta == null || !Directory.Exists(pasta)) continue;
                if (string.Equals(v("bIsIncompleteInstall"), "True", StringComparison.OrdinalIgnoreCase)) continue;
                if (app.StartsWith("UE_", StringComparison.OrdinalIgnoreCase) || v("MainGameAppName") != null && v("MainGameAppName") != app && v("MainGameAppName").Length > 0) continue;  // motor Unreal e DLC
                var j = new JogoInstalado();
                j.Id = "epic-" + app; j.Nome = nome; j.Launcher = "Epic"; j.Pasta = pasta.Replace('/', '\\').TrimEnd('\\');
                string ns = v("CatalogNamespace"), item = v("CatalogItemId");
                string alvo = !string.IsNullOrEmpty(ns) && !string.IsNullOrEmpty(item) ? ns + "%3A" + item + "%3A" + app : app;
                j.Url = "com.epicgames.launcher://apps/" + alvo + "?action=launch&silent=true";
                string exe = v("LaunchExecutable");
                if (!string.IsNullOrEmpty(exe)) { exe = Path.Combine(j.Pasta, exe.Replace('/', '\\')); if (File.Exists(exe)) j.Icone = exe; }
                l.Add(j);
            }
            return l;
        }

        // ---- EA: <jogo>\__Installer\installerdata.xml ----
        static List<JogoInstalado> Ea()
        {
            var pastas = new List<string>();
            foreach (string raiz in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
                foreach (string nome in new[] { "EA Games", "Origin Games" })
                {
                    string d = Path.Combine(raiz, nome);
                    if (Directory.Exists(d)) pastas.AddRange(Directory.GetDirectories(d));
                }
            foreach (string marca in new[] { @"SOFTWARE\EA Games", @"SOFTWARE\EA Sports", @"SOFTWARE\Respawn", @"SOFTWARE\WOW6432Node\EA Games", @"SOFTWARE\WOW6432Node\EA Sports", @"SOFTWARE\WOW6432Node\Respawn" })
                foreach (string jogo in Registro.Subchaves(Raiz.HKLM, marca))
                {
                    string d = Registro.LeTexto(Raiz.HKLM, marca + "\\" + jogo, "Install Dir");
                    if (!string.IsNullOrEmpty(d) && d.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) < 0) pastas.Add(d);
                }
            return Ea(pastas);
        }

        public static List<JogoInstalado> Ea(IEnumerable<string> pastas)
        {
            var l = new List<JogoInstalado>();
            foreach (string pasta in pastas.Select(p => p.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string xml = Path.Combine(pasta, @"__Installer\installerdata.xml");
                if (!File.Exists(xml)) continue;
                try
                {
                    var doc = new XmlDocument();
                    doc.XmlResolver = null;
                    using (var r = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) doc.Load(r);
                    XmlNode titulo = doc.SelectSingleNode("//gameTitle[@locale='pt_BR']") ?? doc.SelectSingleNode("//gameTitle[@locale='en_US']") ?? doc.SelectSingleNode("//gameTitle");
                    string exe = null;
                    foreach (XmlNode n in doc.SelectNodes("//launcher"))
                    {
                        XmlNode teste = n.SelectSingleNode("trial"), arq = n.SelectSingleNode("filePath");
                        if (arq == null || (teste != null && teste.InnerText.Trim() == "1")) continue;
                        string f = Path.Combine(pasta, Regex.Replace(arq.InnerText.Trim(), @"^\[[^\]]*\]", "").TrimStart('\\'));
                        if (File.Exists(f)) { exe = f; break; }
                    }
                    if (exe == null) continue;
                    var j = new JogoInstalado();
                    j.Nome = Limpa(titulo == null ? Path.GetFileName(pasta) : titulo.InnerText);
                    XmlNode id = doc.SelectSingleNode("//contentID[text()]");
                    j.Id = "ea-" + (id == null ? Path.GetFileName(pasta) : id.InnerText.Trim());
                    j.Launcher = "EA"; j.Pasta = pasta; j.Exe = exe; j.Argumentos = "";
                    // o .exe do anti-cheat nao tem o icone do jogo
                    string maior = PrimeiroExe(pasta);
                    j.Icone = maior ?? exe;
                    l.Add(j);
                }
                catch (Exception e) { Log.Escreve("biblioteca", "ea", Path.GetFileName(pasta) + ": " + Sistema.Explica(e)); }
            }
            return l;
        }

        // ---- GOG: registro ----
        static List<JogoInstalado> Gog()
        {
            var l = new List<JogoInstalado>();
            const string k = @"SOFTWARE\WOW6432Node\GOG.com\Games";
            foreach (string id in Registro.Subchaves(Raiz.HKLM, k))
            {
                string pasta = Registro.LeTexto(Raiz.HKLM, k + "\\" + id, "path"), exe = Registro.LeTexto(Raiz.HKLM, k + "\\" + id, "exe");
                string nome = Limpa(Registro.LeTexto(Raiz.HKLM, k + "\\" + id, "gameName"));
                if (!string.IsNullOrEmpty(Registro.LeTexto(Raiz.HKLM, k + "\\" + id, "dependsOn"))) continue;      // DLC
                if (pasta == null || exe == null || nome.Length == 0 || !File.Exists(exe)) continue;
                var j = new JogoInstalado();
                j.Id = "gog-" + id; j.Nome = nome; j.Launcher = "GOG"; j.Pasta = pasta.TrimEnd('\\');
                j.Exe = exe; j.Argumentos = Registro.LeTexto(Raiz.HKLM, k + "\\" + id, "launchParam") ?? ""; j.Icone = exe;
                l.Add(j);
            }
            return l;
        }

        // ---- Xbox: <disco>:\XboxGames\<jogo>\Content\appxmanifest.xml ----
        static List<JogoInstalado> Xbox()
        {
            var l = new List<JogoInstalado>();
            const string pacotes = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            string[] instalados = null;
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                string raiz = Path.Combine(d.Name, "XboxGames");
                if (d.DriveType != DriveType.Fixed || !Directory.Exists(raiz)) continue;
                if (instalados == null) instalados = Registro.Subchaves(Raiz.HKCU, pacotes);
                foreach (string pasta in Directory.GetDirectories(raiz))
                {
                    try
                    {
                        string man = Path.Combine(pasta, @"Content\appxmanifest.xml");
                        if (!File.Exists(man)) continue;
                        string t = File.ReadAllText(man, Encoding.UTF8);
                        Match id = Regex.Match(t, "<Identity[^>]*\\bName=\"([^\"]+)\""), app = Regex.Match(t, "<Application[^>]*\\bId=\"([^\"]+)\"");
                        if (!id.Success || !app.Success) continue;
                        string cheio = instalados.FirstOrDefault(p => p.StartsWith(id.Groups[1].Value + "_", StringComparison.OrdinalIgnoreCase));
                        if (cheio == null) continue;
                        string familia = id.Groups[1].Value + "_" + cheio.Substring(cheio.LastIndexOf('_') + 1);
                        var j = new JogoInstalado();
                        j.Id = "xbox-" + id.Groups[1].Value; j.Nome = Limpa(Path.GetFileName(pasta)); j.Launcher = "Xbox"; j.Pasta = pasta;
                        j.Url = "shell:AppsFolder\\" + familia + "!" + app.Groups[1].Value;
                        j.Icone = PrimeiroExe(Path.Combine(pasta, "Content"));
                        l.Add(j);
                    }
                    catch (UnauthorizedAccessException) { }
                }
            }
            return l;
        }

        // ---- atalho "Jogo no hard" na area de trabalho ----
        public static string NomeAtalho(JogoInstalado j)
        {
            string nome = new string((j.Nome + " no hard").Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray());
            return nome + ".lnk";
        }

        public static string CriaAtalho(JogoInstalado j, string exeDoApp, string pasta)
        {
            string arq = Path.Combine(pasta, NomeAtalho(j));
            Sistema.CriaAtalho(arq, exeDoApp, "--jogar " + j.Id, Path.GetDirectoryName(exeDoApp), j.Icone ?? exeDoApp,
                               "Fecha tudo e abre o " + j.Nome + " (Sato_fps)");
            return arq;
        }
    }
}

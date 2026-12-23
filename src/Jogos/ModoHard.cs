using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Sato_fps
{
    public class JogoAberto
    {
        public int Pid;
        public string Processo, Nome, Caminho;
        public string Id;               // id na Biblioteca (null = jogo que nao esta nela)
        // onde ficam guardadas as escolhas deste jogo
        public string Chave { get { return Id ?? Processo; } }
        public int Pontos;              // 60 ou mais: quase certo que e o jogo
        public string Motivo;           // por que parece jogo (para a tela)
        public bool Provavel { get { return Pontos >= 60; } }
    }

    // Modo hard: fecha todos os programas e deixa so o jogo, o launcher dele, o anti-cheat e o Windows.
    // Nao para servicos e nao fica vigiando: o que fechou so volta quando a pessoa abrir de novo.
    public static class ModoHard
    {
        static readonly string[] JogosConhecidos = {
            "cs2", "VALORANT-Win64-Shipping", "FortniteClient-Win64-Shipping", "r5apex", "r5apex_dx12", "GTA5", "GTA5_Enhanced",
            "PlayGTAV", "RDR2", "RainbowSix", "RainbowSix_BE", "RainbowSix_Vulkan", "Overwatch", "cod", "cod23-cod", "League of Legends",
            "dota2", "RocketLeague", "TslGame", "deadlock", "Marvel-Win64-Shipping", "Discovery", "eldenring", "bf2042", "bf6*",
            "RustClient", "EscapeFromTarkov", "Minecraft.Windows", "FC2*", "FC25", "FC26", "eafc*", "PathOfExile*", "Warframe*",
            "destiny2", "Cyberpunk2077", "starfield", "HorizonForbiddenWest", "Palworld*", "witcher3", "ArenaBreakoutInfinite*" };

        // Pastas onde os launchers instalam os jogos. A pasta logo depois do marcador e a "raiz" do jogo.
        static readonly string[] PastasDeJogos = {
            @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\EA Games\", @"\Origin Games\",
            @"\Ubisoft Game Launcher\games\", @"\XboxGames\", @"\GOG Galaxy\Games\", @"\GOG Games\" };

        // Launcher que o jogo precisa: marcador da pasta e processos dele
        static readonly string[][] Launchers = {
            new[] { @"\steamapps\", "steam", "steamwebhelper", "steamservice", "gameoverlayui", "gameoverlayui64", "steamerrorreporter*" },
            new[] { @"\Riot Games\", "Riot*", "RiotClient*" },
            new[] { @"\Epic Games\", "EpicGamesLauncher", "EpicWebHelper", "EpicOnlineServices*", "EOSOverlayRenderer*" },
            new[] { @"\EA Games\", "EADesktop", "EABackgroundService", "EALocalHostSvc", "EAConnect*", "Origin*" },
            new[] { @"\Origin Games\", "EADesktop", "EABackgroundService", "EALocalHostSvc", "Origin*" },
            new[] { @"\Ubisoft Game Launcher\", "upc", "UbisoftConnect", "UplayWebCore", "UbisoftGameLauncher*" },
            new[] { @"\XboxGames\", "XboxPcApp*", "GamingServices*" },
            new[] { @"\GOG Galaxy\", "GalaxyClient*", "GOG Galaxy*" },
            new[] { @"\Battle.net\", "Battle.net*", "Agent", "BlizzardError" },
            new[] { @"\Rockstar Games\", "SocialClubHelper", "RockstarService", "RockstarErrorHandler", "Launcher", "LauncherPatcher" } };

        // Ficam ate no modo hard: sem eles o som some (mesa de som virtual) ou o controle para de funcionar
        static readonly string[] SempreFicam = {
            "Voicemeeter*", "VBVoicemeeter*", "SteelSeriesSonar*", "DS4Windows", "DSX", "DualSenseX*", "AntiMicroX", "JoyToKey", "x360ce*" };

        public static bool SempreFica(string nome) { return ModoJogo.Bate(nome, SempreFicam); }

        static IEnumerable<string> TodosLaunchers() { return Launchers.SelectMany(l => l.Skip(1)).Distinct(StringComparer.OrdinalIgnoreCase); }

        // Processos do launcher do jogo. Jogo fora das pastas conhecidas: todos os launchers ficam.
        public static List<string> LaunchersDe(string caminho)
        {
            if (caminho != null)
                foreach (string[] l in Launchers)
                    if (caminho.IndexOf(l[0], StringComparison.OrdinalIgnoreCase) >= 0) return l.Skip(1).ToList();
            return TodosLaunchers().ToList();
        }

        static string[] Do(string marcador) { return Launchers.First(l => l[0].IndexOf(marcador, StringComparison.OrdinalIgnoreCase) >= 0).Skip(1).ToArray(); }

        // Jogo da EA, da Ubisoft ou da Rockstar comprado na Steam ou na Epic: precisa dos dois launchers.
        // Fechar o segundo derrubaria o jogo.
        public static List<string> LaunchersExtras(string raiz)
        {
            var l = new List<string>();
            try
            {
                if (raiz == null || !Directory.Exists(raiz)) return l;
                Func<string, bool> tem = padrao => Directory.EnumerateFiles(raiz, padrao).Any();
                if (File.Exists(Path.Combine(raiz, @"__Installer\installerdata.xml"))) l.AddRange(Do("EA Games"));
                if (tem("uplay_*.dll") || tem("upc_*.dll")) l.AddRange(Do("Ubisoft"));
                if (tem("PlayGTAV.exe") || tem("PlayRDR2.exe")) l.AddRange(Do("Rockstar"));
            }
            catch { }
            return l;
        }

        // Pasta do jogo: o que vem logo depois de steamapps\common\, Epic Games\ etc. Senao, a pasta do .exe.
        public static string Raiz(string caminho)
        {
            if (string.IsNullOrEmpty(caminho)) return null;
            foreach (string m in PastasDeJogos)
            {
                int i = caminho.IndexOf(m, StringComparison.OrdinalIgnoreCase);
                if (i < 0) continue;
                int fim = caminho.IndexOf('\\', i + m.Length);
                if (fim > 0) return caminho.Substring(0, fim + 1);
            }
            return Path.GetDirectoryName(caminho).TrimEnd('\\') + "\\";
        }

        public static bool NaPastaDeJogos(string caminho)
        {
            return caminho != null && PastasDeJogos.Any(m => caminho.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // ---- janelas ----
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);

        static bool TelaInteira(IntPtr h)
        {
            try
            {
                RECT r;
                if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h, out r)) return false;
                var mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return false;
                return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
            }
            catch { return false; }
        }

        // Programas abertos que podem ser o jogo, do mais provavel para o menos
        public static List<JogoAberto> Jogos()
        {
            int sessao = Process.GetCurrentProcess().SessionId, eu = Process.GetCurrentProcess().Id;
            string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
            var porNome = new Dictionary<string, JogoAberto>(StringComparer.OrdinalIgnoreCase);
            var launchers = TodosLaunchers().ToArray();
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        if (p.SessionId != sessao || p.Id == eu) continue;
                        string nome = p.ProcessName;
                        if (MedidorFps.NaoEJogo(nome) || ModoJogo.Bate(nome, launchers) || ModoJogo.EhVoz(nome) || SempreFica(nome)) continue;
                        string caminho = ModoJogo.CaminhoProcesso(p.Id);
                        if (caminho == null || caminho.StartsWith(w, StringComparison.OrdinalIgnoreCase)) continue;
                        IntPtr janela = p.MainWindowHandle;
                        int pontos = 0; var motivos = new List<string>();
                        if (ModoJogo.Bate(nome, JogosConhecidos)) { pontos += 100; motivos.Add("jogo conhecido"); }
                        if (NaPastaDeJogos(caminho)) { pontos += 60; motivos.Add("instalado por um launcher de jogos"); }
                        if (janela != IntPtr.Zero && TelaInteira(janela)) { pontos += 40; motivos.Add("ocupa a tela inteira"); }
                        // ajudantes e overlays sem janela visivel nao sao "o jogo"
                        if (pontos < 100 && (janela == IntPtr.Zero || !IsWindowVisible(janela))) continue;
                        JogoAberto ja;
                        if (porNome.TryGetValue(nome, out ja) && ja.Pontos >= pontos) continue;
                        ja = new JogoAberto();
                        ja.Pid = p.Id; ja.Processo = nome; ja.Caminho = caminho; ja.Pontos = pontos;
                        ja.Nome = MedidorFps.NomeDoJogo(p.Id);
                        ja.Motivo = motivos.Count == 0 ? null : string.Join(", ", motivos);
                        porNome[nome] = ja;
                    }
                    catch { }
                }
            }
            return Agrupa(porNome.Values);
        }

        // Varios programas da mesma pasta de jogo sao um jogo so (LeagueClient, LeagueClientUx e League of Legends)
        public static List<JogoAberto> Agrupa(IEnumerable<JogoAberto> abertos)
        {
            var l = new List<JogoAberto>();
            foreach (var g in abertos.GroupBy(j => NaPastaDeJogos(j.Caminho) ? Raiz(j.Caminho) : j.Processo, StringComparer.OrdinalIgnoreCase))
            {
                JogoAberto j = g.OrderByDescending(x => x.Pontos).ThenBy(x => x.Processo.Length).First();
                JogoInstalado da = Biblioteca.DoCaminho(j.Caminho);
                if (da != null) { j.Id = da.Id; j.Nome = da.Nome; }
                l.Add(j);
            }
            return l.OrderByDescending(j => j.Pontos).ThenBy(j => j.Nome).ToList();
        }

        // Um jogo da biblioteca, aberto ou nao (Pid 0)
        public static JogoAberto De(JogoInstalado j)
        {
            var a = new JogoAberto();
            a.Id = j.Id; a.Nome = j.Nome; a.Processo = ""; a.Caminho = j.Pasta.TrimEnd('\\') + "\\jogo.exe"; a.Pontos = 100;
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        string c = ModoJogo.CaminhoProcesso(p.Id);
                        if (c == null || !c.StartsWith(j.Pasta.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                        if (p.MainWindowHandle == IntPtr.Zero) continue;
                        // com o jogo e o cliente abertos, fica o jogo
                        if (a.Pid == 0 || ModoJogo.Bate(p.ProcessName, JogosConhecidos)) { a.Pid = p.Id; a.Processo = p.ProcessName; }
                    }
                    catch { }
                }
            }
            return a;
        }

        public static List<Candidato> ParaFechar(JogoAberto jogo, bool manterVoz)
        {
            return ParaFechar(jogo, manterVoz, jogo == null ? new List<string>() : Config.Atual.ManterNo(jogo.Chave));
        }

        // Tudo que fecha: todos os candidatos do modo jogo, protegendo o jogo, a pasta dele e o launcher
        public static List<Candidato> ParaFechar(JogoAberto jogo, bool manterVoz, List<string> manter)
        {
            var protegidos = new List<string>(SempreFicam);
            if (jogo != null)
            {
                protegidos.Add(jogo.Processo);
                protegidos.AddRange(ProcessosNaPasta(Raiz(jogo.Caminho)));
                protegidos.AddRange(LaunchersDe(jogo.Caminho));
                protegidos.AddRange(LaunchersExtras(Raiz(jogo.Caminho)));
            }
            else protegidos.AddRange(TodosLaunchers());
            var j = new Jogo();
            j.Id = "hard"; j.Nome = jogo == null ? "jogo" : jogo.Nome; j.Processo = jogo == null ? "" : jogo.Processo;
            j.Launcher = ""; j.Travados = protegidos.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var lista = ModoJogo.Candidatos(null, j);
            foreach (Candidato c in lista)
            {
                bool voz = manterVoz && ModoJogo.EhVoz(c.Nome);
                bool escolha = manter.Contains(c.Nome, StringComparer.OrdinalIgnoreCase) && !c.SempreFecha;
                c.Fechar = !voz && !escolha;
                c.Motivo = voz ? "voz" : escolha ? "você escolheu manter neste jogo" : null;
            }
            return lista;
        }

        static List<string> ProcessosNaPasta(string raiz)
        {
            var l = new List<string>();
            if (raiz == null) return l;
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        string c = ModoJogo.CaminhoProcesso(p.Id);
                        if (c != null && c.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) l.Add(p.ProcessName);
                    }
                    catch { }
                }
            }
            return l;
        }

        // Fecha tudo e abre o jogo (ou traz para a frente, se ele ja estava aberto)
        public static Resultado ExecutaEAbre(JogoInstalado j, bool manterVoz, Action<string> progresso)
        {
            JogoAberto aberto = De(j);
            Resultado r = Executa(aberto, manterVoz, progresso);
            if (!r.Ok || aberto.Pid != 0) return r;
            progresso("Abrindo " + j.Nome + "...");
            try { j.Abre(); }
            catch (Exception e) { return Resultado.Falha(r.Mensagem + ", mas o jogo não abriu: " + Sistema.Explica(e)); }
            return r;
        }

        // Horarios em que o modo hard foi usado, do acoes.log
        public static List<DateTime> Usos()
        {
            var l = new List<DateTime>();
            string arq = Dados.Pasta == null ? null : Dados.Arquivo("acoes.log");
            if (arq == null || !File.Exists(arq)) return l;
            using (var fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs))
            {
                string linha; DateTime d;
                while ((linha = sr.ReadLine()) != null)
                    if (linha.IndexOf(" | modo-hard | ", StringComparison.Ordinal) == 19 &&
                        DateTime.TryParseExact(linha.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d)) l.Add(d);
            }
            return l;
        }

        public static Resultado Executa(JogoAberto jogo, bool manterVoz, Action<string> progresso)
        {
            if (!Sistema.EhAdmin) return Resultado.Falha("Abra o Sato_fps como administrador para usar o modo hard.");
            progresso("Vendo o que está aberto...");
            var fechar = ParaFechar(jogo, manterVoz).Where(c => c.Fechar).ToList();
            long mb = fechar.Sum(c => c.MemoriaMB);
            progresso("Fechando " + U2.Plural(fechar.Count, "programa", "programas") + "...");
            int forcados = ModoJogo.FechaProgramas(fechar);
            if (jogo != null && jogo.Pid > 0)
            {
                try
                {
                    using (Process p = Process.GetProcessById(jogo.Pid))
                    {
                        if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);   // restaura
                        SetForegroundWindow(p.MainWindowHandle);
                    }
                }
                catch { }
            }
            string texto = U2.Plural(fechar.Count, "programa fechado", "programas fechados") + (forcados > 0 ? " (" + forcados + " à força)" : "") +
                           ", uns " + Limpeza.Tamanho(mb << 20) + " de memória liberados";
            Log.Escreve("modo-hard", jogo == null ? "sem jogo" : jogo.Processo.Length > 0 ? jogo.Processo : jogo.Nome, texto + ": " + string.Join(", ", fechar.Select(c => c.Nome)));
            return Resultado.Sucesso(texto);
        }
    }
}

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
            new[] { @"\Battle.net\", "Battle.net*", "Agent", "BlizzardError" } };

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
            return porNome.Values.OrderByDescending(j => j.Pontos).ThenBy(j => j.Nome).ToList();
        }

        // Tudo que fecha: todos os candidatos do modo jogo, protegendo o jogo, a pasta dele e o launcher
        public static List<Candidato> ParaFechar(JogoAberto jogo, bool manterVoz)
        {
            var protegidos = new List<string>(SempreFicam);
            if (jogo != null)
            {
                protegidos.Add(jogo.Processo);
                protegidos.AddRange(ProcessosNaPasta(Raiz(jogo.Caminho)));
                protegidos.AddRange(LaunchersDe(jogo.Caminho));
            }
            else protegidos.AddRange(TodosLaunchers());
            var j = new Jogo();
            j.Id = "hard"; j.Nome = jogo == null ? "jogo" : jogo.Nome; j.Processo = jogo == null ? "" : jogo.Processo;
            j.Launcher = ""; j.Travados = protegidos.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var lista = ModoJogo.Candidatos(null, j);
            foreach (Candidato c in lista)
            {
                bool voz = manterVoz && ModoJogo.EhVoz(c.Nome);
                c.Fechar = !voz;
                c.Motivo = voz ? "voz" : null;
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

        public static Resultado Executa(JogoAberto jogo, bool manterVoz, Action<string> progresso)
        {
            if (!Sistema.EhAdmin) return Resultado.Falha("Abra o Sato_fps como administrador para usar o modo hard.");
            progresso("Vendo o que está aberto...");
            var fechar = ParaFechar(jogo, manterVoz).Where(c => c.Fechar).ToList();
            long mb = fechar.Sum(c => c.MemoriaMB);
            progresso("Fechando " + U2Plural(fechar.Count, "programa", "programas") + "...");
            int forcados = ModoJogo.FechaProgramas(fechar);
            if (jogo != null)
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
            string texto = U2Plural(fechar.Count, "programa fechado", "programas fechados") + (forcados > 0 ? " (" + forcados + " à força)" : "") +
                           ", uns " + mb + " MB de memória liberados";
            Log.Escreve("modo-hard", jogo == null ? "sem jogo" : jogo.Processo, texto + ": " + string.Join(", ", fechar.Select(c => c.Nome)));
            return Resultado.Sucesso(texto);
        }

        static string U2Plural(int n, string um, string varios) { return n + " " + (n == 1 ? um : varios); }
    }
}

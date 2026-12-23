using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Sato_fps
{
    public class Candidato
    {
        public string Nome, Descricao, Motivo, Caminho;
        public int Quantos;
        public long MemoriaMB;
        public bool Fechar, SempreFecha;
        public List<int> Pids = new List<int>();
    }

    public class Sessao
    {
        public string Inicio { get; set; }
        public List<string> Parados { get; set; }
        public bool Religar { get; set; }
        public bool Medir { get; set; }
        public string Nota { get; set; }
        public string LogCs2 { get; set; }
        public string Jogo { get; set; }          // id do jogo (cs2, valorant); vazio nas sessoes antigas = cs2
        public bool MedirFps { get; set; }        // medidor do Windows (jogos sem log de FPS)
        public bool VozBaixa { get; set; }        // Discord e TeamSpeak em prioridade abaixo do normal
        public List<ItemOc> Oc { get; set; }
        public Sessao() { Parados = new List<string>(); Oc = new List<ItemOc>(); }
    }

    // Modo jogo: fecha programas, para servicos de fundo, abre o jogo e vigia ate ele fechar.
    // Mesma logica do modo-cs2.ps1, com a lista de programas escolhida na tela.
    public static class ModoJogo
    {
        // Nunca fecha, em nenhum jogo (anti-cheat e o proprio app). O launcher e o jogo vem de Jogo.Travados.
        static readonly string[] Travados = {
            "vgc", "vgtray", "FACEIT", "faceitclient", "FaceitService", "EasyAntiCheat*", "BEService*", "BEDaisy",
            "GamersClub*", "ESEA*", "Sato_fps", Sistema.MeuNome };

        // Voz: ficam abertos, mas abaixo do jogo na fila do processador (opcao "VozBaixa")
        static readonly string[] AppsDeVoz = { "Discord", "DiscordPTB", "DiscordCanary", "ts3client_win64", "ts3client_win32", "TeamSpeak", "Mumble" };

        // Fica aberto, a menos que a pessoa desmarque (voz, perifericos, monitoramento)
        static readonly string[] MantidosPorPadrao = {
            "ts3client_win64", "ts3client_win32", "TeamSpeak", "Discord", "DiscordPTB", "DiscordCanary", "Mumble",
            "iCUE", "Corsair*", "lghub", "lghub_agent", "lghub_system_tray", "RazerAppEngine", "Razer*", "SteelSeries*",
            "Wooting*", "HyperX*", "NGenuity*", "MSIAfterburner", "RTSS", "Voicemeeter*", "audiodg" };

        public static bool EhVoz(string nome) { return Bate(nome, AppsDeVoz); }

        // Modo hard: fecha tudo da lista, menos a voz se a pessoa pediu para manter
        public static bool VaiFechar(Candidato c, Config cfg)
        {
            if (cfg == null || !cfg.Hard) return c.Fechar;
            if (c.SempreFecha) return true;
            return !(cfg.HardManterVoz && EhVoz(c.Nome)) && !ModoHard.SempreFica(c.Nome);
        }

        // Sempre fecha: gravador e painel da AMD (o Replay Instantaneo grava a tela o tempo todo)
        static readonly string[] FecharSempre = { "AMDRSServ", "RadeonSoftware" };

        static readonly string[] PararServicos = {
            "postgresql*", "MySQL*", "MariaDB*", "MongoDB*", "Redis*", "MSSQL*", "SQLAgent*",
            "SQLBrowser", "SQLWriter", "OracleService*", "OracleOraDB*",
            "com.docker.service", "docker", "RabbitMQ", "elasticsearch*", "Jenkins",
            "Apache*", "wampapache*", "nginx", "Tomcat*", "W3SVC",
            "AdobeARMservice", "AdobeUpdateService", "gupdate", "gupdatem",
            "edgeupdate", "edgeupdatem", "MicrosoftEdgeElevationService",
            "DiagTrack", "WSearch", "SysMain",
            "wuauserv", "UsoSvc", "DoSvc", "BITS", "InstallService" };

        static readonly string[] ManterServicos = {
            "Steam Client Service",
            "*GamersClub*", "*Gamers Club*", "FACEIT*", "EasyAntiCheat*", "BEService", "vgc", "vgk", "ESEA*",
            "NVDisplay*", "Nv*", "AMD*", "amd*", "Intel*", "igfx*", "cplspcon",
            "Rtk*", "Realtek*", "Audiosrv", "AudioEndpointBuilder",
            "Dnscache", "Dhcp", "nsi", "WlanSvc", "Netman", "NlaSvc", "netprofm",
            "mpssvc", "WinDefend", "MDCoreSvc", "WdNisSvc", "Sense", "BFE", "RpcSs", "PlugPlay", "Power",
            "iCUE*", "Corsair*", "LGHUB*", "Razer*", "SteelSeries*", "Wooting*" };

        static readonly string[] SistemaProcessos = {
            "System", "Idle", "Registry", "Memory Compression", "smss", "csrss", "wininit",
            "winlogon", "services", "lsass", "lsaiso", "svchost", "fontdrvhost", "dwm",
            "explorer", "sihost", "taskhostw", "ctfmon", "RuntimeBroker", "conhost",
            "powershell", "pwsh", "cmd", "WindowsTerminal", "OpenConsole", "audiodg",
            "MsMpEng", "NisSrv", "SecurityHealthService", "SecurityHealthSystray",
            "MpDefender*", "DefenderSessionHelper", "MpCopyAccelerator", "MsSense*", "SenseNdr", "SecHealthUI",
            "smartscreen", "SgrmBroker", "spoolsv", "LsaIso",
            "nvcontainer", "NVDisplay.Container", "atiesrxx", "atieclxx", "igfxEM",
            "TextInputHost", "StartMenuExperienceHost", "ShellExperienceHost", "SearchHost", "Widgets", "dllhost",
            // teclado do Windows e winget: voltam sozinhos na hora, fechar nao adianta
            "TabTip", "TabTip32", "WindowsPackageManagerServer" };

        public static bool Bate(string nome, IEnumerable<string> padroes)
        {
            foreach (string p in padroes)
            {
                if (p.IndexOf('*') < 0) { if (string.Equals(nome, p, StringComparison.OrdinalIgnoreCase)) return true; continue; }
                string rx = "^" + Regex.Escape(p).Replace(@"\*", ".*") + "$";
                if (Regex.IsMatch(nome ?? "", rx, RegexOptions.IgnoreCase)) return true;
            }
            return false;
        }

        // ---- caminho do executavel de um processo (funciona ate para processos elevados) ----
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint acesso, bool herda, int pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder texto, ref int tamanho);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        public static string CaminhoProcesso(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int tam = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref tam) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        static bool DentroDoWindows(string caminho)
        {
            string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
            return caminho != null && caminho.StartsWith(w, StringComparison.OrdinalIgnoreCase);
        }

        // Programas que podem ser fechados, ja com a escolha padrao (ou a que a pessoa salvou)
        public static List<Candidato> Candidatos(Config cfg) { return Candidatos(cfg, Jogo.Cs2); }

        public static List<Candidato> Candidatos(Config cfg, Jogo jogo)
        {
            int sessao = Process.GetCurrentProcess().SessionId, eu = Process.GetCurrentProcess().Id;
            var grupos = new Dictionary<string, Candidato>(StringComparer.OrdinalIgnoreCase);
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        if (p.SessionId != sessao || p.Id == eu) continue;
                        string nome = p.ProcessName;
                        if (Bate(nome, SistemaProcessos) || Bate(nome, Travados) || (jogo != null && Bate(nome, jogo.Travados))) continue;
                        bool sempre = Bate(nome, FecharSempre);
                        string caminho = CaminhoProcesso(p.Id);
                        if (!sempre && (caminho == null || DentroDoWindows(caminho))) continue;
                        Candidato c;
                        if (!grupos.TryGetValue(nome, out c))
                        {
                            c = new Candidato();
                            c.Nome = nome; c.SempreFecha = sempre;
                            c.Descricao = Descricao(caminho, nome); c.Caminho = caminho;
                            grupos[nome] = c;
                        }
                        c.Quantos++;
                        c.Pids.Add(p.Id);
                        try { c.MemoriaMB += p.WorkingSet64 / (1024 * 1024); } catch { }
                    }
                    catch { }
                }
            }
            foreach (Candidato c in grupos.Values)
            {
                bool padraoManter = Bate(c.Nome, MantidosPorPadrao);
                if (c.SempreFecha) { c.Fechar = true; c.Motivo = "Gravador da AMD: sempre fecha"; }
                else if (cfg != null && cfg.Manter.Contains(c.Nome, StringComparer.OrdinalIgnoreCase)) c.Fechar = false;
                else if (cfg != null && cfg.Fechar.Contains(c.Nome, StringComparer.OrdinalIgnoreCase)) c.Fechar = true;
                else c.Fechar = !padraoManter;
                if (padraoManter && c.Motivo == null) c.Motivo = "Voz, periférico ou monitoramento";
            }
            return grupos.Values.OrderByDescending(c => c.MemoriaMB).ToList();
        }

        static string Descricao(string caminho, string nome)
        {
            try
            {
                if (caminho != null)
                {
                    var v = FileVersionInfo.GetVersionInfo(caminho);
                    if (!string.IsNullOrWhiteSpace(v.FileDescription)) return v.FileDescription.Trim();
                    if (!string.IsNullOrWhiteSpace(v.ProductName)) return v.ProductName.Trim();
                }
            }
            catch { }
            return nome;
        }

        // Servicos rodando que o modo jogo para (mesma regra do script)
        public static List<InfoServico> ServicosAlvo(bool agressivo)
        {
            var lista = new List<InfoServico>();
            foreach (InfoServico s in Servicos.Lista())
            {
                if (!s.Rodando) continue;
                if (Bate(s.Nome, ManterServicos) || Bate(s.Exibicao, ManterServicos)) continue;
                if (Bate(s.Nome, PararServicos)) { lista.Add(s); continue; }
                if (agressivo && s.Caminho != null && !DentroDoWindows(s.Caminho) && !s.Caminho.EndsWith(".sys", StringComparison.OrdinalIgnoreCase))
                    lista.Add(s);
            }
            return lista.OrderBy(s => s.Nome, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static bool TemWsl() { return Servicos.Existe("WSLService") || Servicos.Existe("LxssManager"); }

        public static string Simula(Config cfg) { return Simula(cfg, Jogo.Cs2); }

        public static string Simula(Config cfg, Jogo jogo)
        {
            var sb = new StringBuilder();
            sb.AppendLine("[SIMULACAO] " + jogo.Nome + ": nada foi fechado nem parado");
            if (TemWsl()) sb.AppendLine("WSL e Docker: wsl --shutdown");
            var servicos = ServicosAlvo(cfg.Agressivo);
            sb.AppendLine("Serviços que seriam parados (" + servicos.Count + (cfg.Agressivo ? ", modo agressivo" : "") + "):");
            foreach (InfoServico s in servicos) sb.AppendLine("  - " + s.Nome + "  (" + s.Exibicao + ")");
            var cands = Candidatos(cfg, jogo);
            sb.AppendLine("Programas que seriam fechados" + (cfg.Hard ? " (modo hard)" : "") + ":");
            foreach (Candidato c in cands.Where(x => VaiFechar(x, cfg))) sb.AppendLine("  - " + c.Nome + " (" + c.Quantos + "x, " + c.MemoriaMB + " MB)  " + c.Descricao);
            sb.AppendLine("Programas que ficam abertos:");
            foreach (Candidato c in cands.Where(x => !VaiFechar(x, cfg))) sb.AppendLine("  - " + c.Nome + "  " + (c.Motivo ?? "escolha salva"));
            if (cfg.VozBaixa) sb.AppendLine("Discord e TeamSpeak que ficarem abertos: prioridade abaixo do normal durante o jogo");
            if (cfg.Oc)
            {
                var plano = GpuAmd.Plano(cfg.OcEnergia, cfg.OcMemoria, cfg.OcClock);
                sb.AppendLine("Overclock da GPU:");
                sb.AppendLine(plano.Count == 0 ? "  nada a mudar (sem placa AMD compatível ou tudo em 0)" : "  " + GpuAmd.Mostra(plano).Replace("\n", "\n  "));
            }
            return sb.ToString();
        }

        public static string ArquivoSessao { get { return Dados.Arquivo("sessao.json"); } }

        public static Resultado Inicia(Config cfg, List<Candidato> escolha, Action<string> progresso, bool abrirJogo)
        {
            return Inicia(Jogo.Cs2, cfg, escolha, progresso, abrirJogo);
        }

        // Prepara o PC e abre o jogo. Devolve o resumo; o vigia continua em outro processo.
        public static Resultado Inicia(Jogo jogo, Config cfg, List<Candidato> escolha, Action<string> progresso, bool abrirJogo)
        {
            if (!Sistema.EhAdmin) return Resultado.Falha("Abra o Sato_fps como administrador para usar o modo jogo.");
            Cs2Info cs = jogo == Jogo.Cs2 ? Cs2Config.Acha() : null;
            string riot = jogo.ClienteRiot();
            if (abrirJogo && !jogo.Instalado()) return Resultado.Falha("Não achei o " + jogo.Nome + " instalado.");
            if (abrirJogo && jogo.ProdutoRiot != null && riot == null) return Resultado.Falha("Não achei o Riot Client.");
            var resumo = new List<string>();
            var sessao = new Sessao();
            sessao.Inicio = DateTime.Now.ToString("o");
            sessao.Jogo = jogo.Id;
            sessao.Religar = cfg.Religar; sessao.Nota = cfg.Nota; sessao.VozBaixa = cfg.VozBaixa;

            // WSL primeiro: o "wsl --shutdown" liga o WSLService de novo se ele ja estiver parado
            if (TemWsl())
            {
                progresso("Desligando WSL e Docker...");
                try { int c; Sistema.Executa(Path.Combine(Environment.SystemDirectory, "wsl.exe"), "--shutdown", out c, 30000); } catch { }
            }

            progresso("Parando serviços...");
            var alvos = ServicosAlvo(cfg.Agressivo);
            var tarefas = alvos.Select(s => Task.Run(() =>
            {
                try { Servicos.Para(s.Nome, false); lock (sessao.Parados) sessao.Parados.Add(s.Nome); }
                catch (Exception e) { Log.Escreve("modo-jogo", s.Nome, "não parou: " + Sistema.Explica(e)); }
            })).ToArray();
            Task.WaitAll(tarefas, TimeSpan.FromSeconds(40));
            resumo.Add(sessao.Parados.Count + " serviços parados");

            progresso("Fechando programas...");
            var fechar = escolha.Where(c => VaiFechar(c, cfg) && !Bate(c.Nome, jogo.Travados)).ToList();
            int forcados = FechaProgramas(fechar);
            resumo.Add(fechar.Count + " programas fechados" + (cfg.Hard ? " (modo hard)" : "") + (forcados > 0 ? ", " + forcados + " à força" : ""));

            // Overclock depois de fechar o painel da AMD, que poderia desfazer
            if (cfg.Oc)
            {
                progresso("Overclock da placa de vídeo...");
                var plano = GpuAmd.Plano(cfg.OcEnergia, cfg.OcMemoria, cfg.OcClock);
                if (plano.Count > 0)
                {
                    var ligados = new List<ItemOc>();
                    string erro = GpuAmd.Aplica(plano, ligados);
                    sessao.Oc = ligados;
                    resumo.Add(erro ?? "overclock ligado: " + string.Join(", ", ligados.Select(i => i.Nome + " " + i.Novo + " " + i.Unidade)));
                }
                else resumo.Add("overclock: nada a mudar nesta placa");
            }

            if (!abrirJogo)
            {
                Salva(sessao);
                return Resultado.Sucesso(string.Join("\n", resumo) + "\nO " + jogo.Nome + " não foi aberto. Para voltar ao normal, reinicie o PC.");
            }

            string url = "steam://rungameid/730";
            if (cfg.Medir && !jogo.AnotaSozinho)
            {
                if (jogo.Rodando()) resumo.Add("o " + jogo.Nome + " já estava aberto: não dá para medir desta vez");
                else if (jogo.MedeComLog)
                {
                    sessao.Medir = true;
                    sessao.LogCs2 = Path.Combine(cs.Pasta, @"game\csgo\medicao-fps.log");
                    try { File.Delete(sessao.LogCs2); } catch { }
                    url = "steam://run/730//-con_logfile%20medicao-fps.log/";
                    resumo.Add("medição ligada: se a Steam pedir para confirmar a opção de inicialização, aceite");
                }
                else
                {
                    sessao.MedirFps = true;
                    resumo.Add("medição ligada");
                }
            }
            if (sessao.VozBaixa) resumo.Add("Discord e TeamSpeak abaixo do jogo na prioridade");
            Salva(sessao);

            progresso("Abrindo o " + jogo.Nome + "...");
            // como a pessoa, nao como administrador: a Steam e o Riot Client nao devem abrir elevados
            if (jogo == Jogo.Cs2) Process.Start(new ProcessStartInfo("explorer.exe", url) { UseShellExecute = false });
            else Sistema.AbreComoUsuario(riot, "--launch-product=" + jogo.ProdutoRiot + " --launch-patchline=live");
            var vigia = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--vigia");
            vigia.UseShellExecute = false; vigia.CreateNoWindow = true;
            Process.Start(vigia);
            Log.Escreve("modo-jogo", "inicio", jogo.Id + ": " + string.Join(" | ", resumo));
            return Resultado.Sucesso(string.Join("\n", resumo));
        }

        static void Salva(Sessao s) { Dados.GravaJson("sessao.json", s); }

        class Fechando { public Process P; public int Programa; public bool Janela; public DateTime SemJanela = DateTime.MaxValue; }

        // Primeiro "pelo X" (o programa pode salvar e sair). So quem tem janela ganha ate 5 s; quem foi para perto
        // do relogio, 1,5 s. Depois encerra o resto, inclusive o que roda sem janela.
        // Devolve quantos PROGRAMAS com janela nao fecharam sozinhos.
        public static int FechaProgramas(List<Candidato> fechar)
        {
            var lista = new List<Fechando>();
            for (int i = 0; i < fechar.Count; i++)
                foreach (int pid in fechar[i].Pids)
                {
                    try { lista.Add(new Fechando { P = Process.GetProcessById(pid), Programa = i }); } catch { }
                }
            foreach (Fechando f in lista)
            {
                try { if (f.P.MainWindowHandle != IntPtr.Zero) f.Janela = f.P.CloseMainWindow(); } catch { }
            }
            var prazo = DateTime.Now.AddSeconds(5);
            while (DateTime.Now < prazo && lista.Any(f => f.Janela && Esperar(f))) Thread.Sleep(100);
            var forcados = new HashSet<int>();
            foreach (Fechando f in lista)
            {
                try
                {
                    if (!f.P.HasExited)
                    {
                        f.P.Refresh();
                        if (f.Janela && f.P.MainWindowHandle != IntPtr.Zero) forcados.Add(f.Programa);
                        f.P.Kill();
                    }
                }
                catch { }
                f.P.Dispose();
            }
            return forcados.Count;
        }

        static bool Esperar(Fechando f)
        {
            try
            {
                if (f.P.HasExited) return false;
                f.P.Refresh();
                if (f.P.MainWindowHandle != IntPtr.Zero) { f.SemJanela = DateTime.MaxValue; return true; }
                if (f.SemJanela == DateTime.MaxValue) f.SemJanela = DateTime.Now;
                return (DateTime.Now - f.SemJanela).TotalSeconds < 1.5;
            }
            catch { return false; }
        }

        // ---- vigia: roda escondido enquanto o jogo esta aberto ----
        public static void Vigia()
        {
            var sessao = Dados.LeJson<Sessao>("sessao.json");
            if (sessao == null) return;
            Jogo jogo = Jogo.Busca(sessao.Jogo) ?? Jogo.Cs2;
            MedidorFps medidor = null;
            Gravador gravador = null;
            // no CS2 a planilha sai do log do jogo; o medidor entra so para guardar a partida (grafico, sensores e detetive)
            if (sessao.MedirFps || sessao.Medir)
            {
                try { medidor = new MedidorFps(); }
                catch (Exception e) { Log.Escreve("modo-jogo", "medidor", Sistema.Explica(e)); }
            }
            // medindo, o vigia fica na prioridade normal para o Windows nao descartar eventos
            try { Process.GetCurrentProcess().PriorityClass = medidor != null ? ProcessPriorityClass.Normal : ProcessPriorityClass.BelowNormal; } catch { }
            var voltas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var usos = new List<int>();
            var baixados = new HashSet<int>();
            bool ocAberto = sessao.Oc.Count > 0 && GpuAmd.Abre();
            bool medirUso = (sessao.Medir || medidor != null) && (Hardware.FabricanteGpu() != "AMD" || GpuAmd.Abre());
            int passo = 0;
            try
            {
                var limite = DateTime.Now.AddMinutes(15);     // a Steam ou o Riot Client podem atualizar o jogo antes
                while (!jogo.Aberto() && DateTime.Now < limite) Thread.Sleep(2000);
                int fechado = 0;
                while (true)
                {
                    int pid = jogo.Pid();
                    if (pid == 0 && !jogo.Aberto())
                    {
                        // o cliente do LoL some por alguns segundos quando se atualiza ou volta de uma partida
                        if (jogo.Cliente == null || ++fechado > 15) break;
                        Thread.Sleep(1000);
                        continue;
                    }
                    fechado = 0;
                    if (medidor != null)
                    {
                        if (medidor.Alvo != pid && pid != 0)
                        {
                            medidor.MudaAlvo(pid);
                            if (gravador != null) gravador.Dispose();
                            gravador = new Gravador(pid);
                        }
                        medidor.Contando = MedidorFps.PidEmPrimeiroPlano() == pid;     // alt-tab e minimizado nao contam
                        medidor.Contagem();
                    }
                    if (passo % 30 == 0) { Repara(sessao, voltas); if (sessao.VozBaixa) BaixaVoz(baixados); }   // a cada 30 s
                    if (medirUso && pid != 0 && passo % 5 == 0) { int u = UsoGpu(pid); if (u >= 0) usos.Add(u); }
                    passo++;
                    Thread.Sleep(1000);
                }
            }
            finally
            {
                if (medidor != null) medidor.Dispose();
                if (gravador != null) gravador.Para();
                VoltaVoz(baixados);
                if (ocAberto)
                {
                    var falhas = GpuAmd.Desfaz(sessao.Oc);
                    Log.Escreve("modo-jogo", "overclock", falhas.Count == 0 ? "desfeito" : "não voltou: " + string.Join(", ", falhas) + " (reinicie o PC)");
                }
                if (sessao.Religar)
                    foreach (string s in sessao.Parados)
                    {
                        try { Servicos.Inicia(s); } catch { }
                    }
            }

            if ((sessao.Medir || medidor != null) && passo > 0)
            {
                int? mediana = null;
                if (usos.Count > 0) { usos.Sort(); mediana = usos[usos.Count / 2]; }
                string oc = string.Join(", ", sessao.Oc.Select(i => i.Nome + " " + i.Novo));
                var medidas = new List<Medida>();
                ResultadoFps r = medidor == null ? null : medidor.Resultado();
                if (sessao.Medir) medidas = Medicao.LeLog(sessao.LogCs2);
                else if (r != null && r.Segundos >= 30) medidas.Add(Medicao.De(r));
                if (r != null) Log.Escreve("modo-jogo", "medidor", r.Quadros + " quadros, " + (int)r.Segundos + " s, " + r.Perdidos + " eventos perdidos");
                if (medidas.Count > 0) Medicao.Grava(jogo.Nome, sessao.Nota, oc, medidas, mediana);
                if (gravador != null) gravador.Termina(medidor.Trechos(), r, jogo.Nome, sessao.Nota, oc);     // por ultimo: a planilha ja esta salva
                Log.Escreve("modo-jogo", "medicao", medidas.Count + " resultados, GPU " + (mediana.HasValue ? mediana + "%" : "?"));
            }
            if (gravador != null) gravador.Dispose();
            try { File.Delete(ArquivoSessao); } catch { }
            Log.Escreve("modo-jogo", "fim", jogo.Nome + " fechou" + (sessao.Religar ? "; serviços religados" : ""));

            // mostra o resultado
            bool janelaFechada;     // o mutex so e novo se a janela do app nao estiver aberta
            using (var m = new Mutex(false, Sistema.NomeMutex, out janelaFechada)) { }
            if (janelaFechada)
            {
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--pagina " + jogo.Id);
                psi.UseShellExecute = false;
                try { Process.Start(psi); } catch { }
            }
        }

        // Discord e TeamSpeak continuam abertos, mas o jogo vem antes na fila do processador
        static void BaixaVoz(HashSet<int> baixados)
        {
            foreach (string nome in AppsDeVoz)
                foreach (Process p in Process.GetProcessesByName(nome))
                {
                    try
                    {
                        if (p.PriorityClass == ProcessPriorityClass.Normal) { p.PriorityClass = ProcessPriorityClass.BelowNormal; baixados.Add(p.Id); }
                    }
                    catch { }
                    p.Dispose();
                }
        }

        static void VoltaVoz(HashSet<int> baixados)
        {
            foreach (int pid in baixados)
            {
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                        if (p.PriorityClass == ProcessPriorityClass.BelowNormal) p.PriorityClass = ProcessPriorityClass.Normal;
                }
                catch { }
            }
            baixados.Clear();
        }

        // Para de novo o que voltou. So mexe no que o modo jogo parou e na lista fixa;
        // depois de 3 vezes desiste, para nao brigar com o Windows.
        static void Repara(Sessao sessao, Dictionary<string, int> voltas)
        {
            foreach (InfoServico s in Servicos.Lista())
            {
                if (!s.Rodando) continue;
                if (!sessao.Parados.Contains(s.Nome, StringComparer.OrdinalIgnoreCase) && !Bate(s.Nome, PararServicos)) continue;
                if (Bate(s.Nome, ManterServicos) || Bate(s.Exibicao, ManterServicos)) continue;
                int n; voltas.TryGetValue(s.Nome, out n);
                if (n >= 3) continue;
                voltas[s.Nome] = n + 1;
                try { Servicos.Para(s.Nome, false); } catch { voltas[s.Nome] = 3; }
            }
            foreach (string nome in FecharSempre)
                foreach (Process p in Process.GetProcessesByName(nome))
                {
                    try { p.Kill(); } catch { }
                    p.Dispose();
                }
        }

        // Uso da GPU: na AMD pelo driver; nas outras pelo contador "GPU Engine" do Windows
        static Dictionary<string, PerformanceCounter> contadores = new Dictionary<string, PerformanceCounter>();

        public static int UsoGpuDe(int pid) { return UsoGpu(pid); }

        static int UsoGpu(int pid)
        {
            if (Hardware.FabricanteGpu() == "AMD") return GpuAmd.Uso();
            try
            {
                var cat = new PerformanceCounterCategory("GPU Engine");
                string marca = "pid_" + pid + "_";
                float soma = 0; bool achou = false;
                foreach (string inst in cat.GetInstanceNames())
                {
                    if (inst.IndexOf(marca, StringComparison.Ordinal) < 0 || !inst.EndsWith("engtype_3D", StringComparison.Ordinal)) continue;
                    PerformanceCounter c;
                    if (!contadores.TryGetValue(inst, out c))
                    {
                        c = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true);
                        c.NextValue();
                        contadores[inst] = c;
                        continue;
                    }
                    soma += c.NextValue(); achou = true;
                }
                return achou ? (int)Math.Min(100, Math.Round(soma)) : -1;
            }
            catch { return -1; }
        }
    }
}

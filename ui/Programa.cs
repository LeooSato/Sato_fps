using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Sato_fps.Ui;

namespace Sato_fps
{
    public static class Programa
    {
        static string[] argumentos = new string[0];
        static Mutex trava;

        static string PastaDados
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sato_fps"); }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            argumentos = args;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Escreve("erro", "app", e.ExceptionObject.ToString());
            TaskScheduler.UnobservedTaskException += (s, e) => { Log.Escreve("erro", "tarefa", e.Exception.ToString()); e.SetObserved(); };
            try
            {
                if (Tem("--vigia"))
                {
                    PreparaDados();
                    try { ModoJogo.Vigia(); } catch (Exception e) { Log.Escreve("vigia", "erro", e.ToString()); }
                    return 0;
                }
                if (Tem("--medir-fps"))
                {
                    PreparaDados();
                    try { MedirQualquer.Roda(); } catch (Exception e) { Log.Escreve("fps", "erro", e.ToString()); }
                    return 0;
                }
                if (Tem("--laboratorio"))
                {
                    PreparaDados();
                    try { return Laboratorio.Roda(); } catch (Exception e) { Log.Escreve("lab", "erro", e.ToString()); }
                    return 1;
                }
                if (Tem("--diagnostico"))
                {
                    PreparaDados(); Sistema.Inicia(); Backup.Carrega();
                    Escreve(Diagnostico(), Valor("--saida"));
                    return 0;
                }
                if (Tem("--relatorio"))
                {
                    PreparaDados(); Sistema.Inicia(); Backup.Carrega();
                    Escreve(Relatorio(), Valor("--saida"));
                    return 0;
                }
                if (Tem("--simular"))
                {
                    PreparaDados();
                    Jogo j = Jogo.Busca(Valor("--simular") ?? "") ?? Jogo.Cs2;
                    Escreve(ModoJogo.Simula(Config.Atual, j), Valor("--saida"));
                    return 0;
                }
                if (Tem("--desfazer-tudo")) return DesfazerTudo();
                if (Tem("--jogar")) return Jogar(Valor("--jogar"));
                return AbreJanela();
            }
            catch (Exception e)
            {
                Log.Escreve("erro", "inicio", e.ToString());
                string capturas = Valor("--capturas");
                if (capturas != null)
                {
                    // modo de teste: nada de janela de erro na tela de quem esta usando o PC
                    try { Directory.CreateDirectory(capturas); File.WriteAllText(Path.Combine(capturas, "erro.txt"), e.ToString()); } catch { }
                    return 1;
                }
                MessageBox.Show("O Sato_fps não abriu: " + e.Message, "Sato_fps", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        static bool Tem(string opcao) { return argumentos.Any(a => string.Equals(a, opcao, StringComparison.OrdinalIgnoreCase)); }

        static string Valor(string opcao)
        {
            for (int i = 0; i < argumentos.Length - 1; i++)
                if (string.Equals(argumentos[i], opcao, StringComparison.OrdinalIgnoreCase)) return argumentos[i + 1];
            return null;
        }

        // Administrador: pasta protegida. Sem administrador: so le, nem cria a pasta.
        static void PreparaDados()
        {
            if (Sistema.EhAdmin)
            {
                try { Dados.Prepara(PastaDados, true); return; }
                catch (Exception e) { Log.Escreve("dados", PastaDados, "não protegeu a pasta: " + e.Message); }
            }
            Dados.Pasta = PastaDados;
        }

        // ---- janela ----
        static int AbreJanela()
        {
            string capturas = Valor("--capturas");
            bool semAdmin = Tem("--sem-admin") || capturas != null;
            if (!semAdmin && !Sistema.EhAdmin)
            {
                if (JaAberta()) { TrazParaFrente(); return 0; }
                if (Eleva(argumentos)) return 0;
                // recusou o UAC: abre so para ver
            }
            if (capturas == null)
            {
                bool nova;
                try { trava = new Mutex(true, Sistema.NomeMutex, out nova); }
                catch (UnauthorizedAccessException) { nova = false; }
                if (!nova) { TrazParaFrente(); return 0; }
            }
            PreparaDados();
            Sistema.Inicia();
            Backup.Carrega();
            LimpaMedidorEsquecido();

            var app = CriaApp();
            app.DispatcherUnhandledException += (s, e) =>
            {
                try { if (Principal.Instancia != null) Principal.Instancia.Mostra(Resultado.Falha("Algo deu errado: " + e.Exception.Message)); } catch { }
            };

            var cs2 = new PaginaCs2();
            var valorant = new PaginaValorant();
            var lol = new PaginaLol();
            var fps = new PaginaFps();
            var paginas = new List<Pagina> { new PaginaInicio(), new PaginaJogos() };
            bool temCs2 = false, temValorant = false, temLol = false, temDiscord = false;
            try { temCs2 = Cs2Config.Acha().Instalado; } catch { }
            try { temValorant = Valorant.Acha().Instalado; } catch { }
            try { temLol = Lol.Acha().Instalado; } catch { }
            try { temDiscord = Discord.Acha().Instalado; } catch { }
            if (temCs2) paginas.Add(cs2);
            if (temValorant) paginas.Add(valorant);
            if (temLol) paginas.Add(lol);
            paginas.Add(fps);
            paginas.Add(new PaginaPartida());
            paginas.Add(new PaginaLaboratorio());
            paginas.Add(new PaginaAjustes());
            paginas.Add(new PaginaEfeitos());
            paginas.Add(new PaginaInicializacao());
            if (temDiscord) paginas.Add(new PaginaDiscord());
            paginas.Add(new PaginaSaude());
            paginas.Add(new PaginaRestaurar());
            paginas.Add(new PaginaAjuda());
            // o menu mostra os grupos nesta ordem; dentro do grupo vale a ordem em que foram postas aqui
            string[] grupos = { "Jogar", "Otimizar", "PC" };
            Principal.Vitrine = capturas != null && Tem("--vitrine");
            var p = new Principal(paginas.OrderBy(x => Array.IndexOf(grupos, x.Grupo)).ToList());

            string inicial = Valor("--pagina") ?? (capturas == null && Laboratorio.EsperandoContinuar() ? "laboratorio" : "inicio");
            if (inicial == "cs2") cs2.MostrarResultado = true;
            if (inicial == "valorant") valorant.MostrarResultado = true;
            if (inicial == "lol") lol.MostrarResultado = true;
            if (inicial == "fps") fps.MostrarResultado = true;
            if (capturas != null) Capturas.Prepara(app, p, capturas, Valor("--so"));
            else app.Startup += (s, e) => p.Vai(inicial);     // dentro do app.Run: o "await" das paginas volta na thread da janela
            string senha = Valor("--atualizado");
            if (senha != null) p.Janela.ContentRendered += (s, e) => AcabouDeAtualizar(p, senha);
            app.Run(p.Janela);
            GC.KeepAlive(trava);
            return 0;
        }

        // O aplicativo WPF com os estilos, para a janela principal e para a do atalho "no hard"
        static Application CriaApp()
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            // Antes do app.Run ainda nao existe contexto da janela: sem isto, o "await" das paginas
            // abertas agora (a Inicio) voltava em outra thread e a tela ficava em "carregando"
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(app.Dispatcher));
            app.DispatcherUnhandledException += (s, e) => { Log.Escreve("erro", "tela", e.Exception.ToString()); e.Handled = true; };
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Principal.Carrega("Estilos.xaml"));
            return app;
        }

        // Atalho "<jogo> no hard" da area de trabalho
        static int Jogar(string id)
        {
            if (!Sistema.EhAdmin && Eleva(argumentos)) return 0;       // recusou o UAC: oferece abrir so o jogo
            bool nova;
            try { trava = new Mutex(true, "Local\\Sato_fps_jogar", out nova); } catch (UnauthorizedAccessException) { nova = false; }
            if (!nova) return 0;                                       // dois cliques no atalho
            PreparaDados();
            Sistema.Inicia();
            var app = CriaApp();
            var j = new JogarDireto(Biblioteca.Busca(id ?? ""), Sistema.EhAdmin);
            app.Startup += (s, e) => j.Comeca(null);
            app.Run(j.Janela);
            GC.KeepAlive(trava);
            return 0;
        }

        // Primeira vez que a versao nova abre: avisa a antiga (que ainda esta na memoria) e apaga o .exe dela
        static void AcabouDeAtualizar(Principal p, string senha)
        {
            Atualizacao.AvisaQueAbriu(senha);
            p.Avisa("Atualizado para a versão " + Versao.Texto + ".", "verde");
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            Task.Run(() => Atualizacao.ApagaAntigo(exe));
        }

        // Uma sessao do medidor de FPS que ficou ligada (o processo morreu no meio) para aqui
        static void LimpaMedidorEsquecido()
        {
            if (!Sistema.EhAdmin) return;
            try
            {
                if (MedirQualquer.Atual() != null || Laboratorio.Rodando() != null || File.Exists(ModoJogo.ArquivoSessao)) return;
                MedidorFps.Para(MedidorFps.NomeSessao);
                Dpc.Para();
            }
            catch { }
        }

        static bool JaAberta()
        {
            try
            {
                Mutex m;
                if (!Mutex.TryOpenExisting(Sistema.NomeMutex, out m)) return false;
                m.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException) { return true; }
            catch { return false; }
        }

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr janela);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr janela, int modo);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr janela);

        static void TrazParaFrente()
        {
            Process eu = Process.GetCurrentProcess();
            foreach (Process p in Process.GetProcessesByName(eu.ProcessName))
            {
                using (p)
                {
                    try
                    {
                        if (p.Id == eu.Id || p.MainWindowHandle == IntPtr.Zero) continue;
                        if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);
                        SetForegroundWindow(p.MainWindowHandle);
                    }
                    catch { }
                }
            }
        }

        static string Junta(IEnumerable<string> args)
        {
            return string.Join(" ", args.Select(a => a.Length == 0 || a.Contains(" ") || a.Contains("\"") ? "\"" + a.Replace("\"", "\\\"") + "\"" : a));
        }

        static bool Eleva(IEnumerable<string> args)
        {
            var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, Junta(args));
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WorkingDirectory = Environment.CurrentDirectory;
            try { Process.Start(psi); return true; }
            catch (Win32Exception e)
            {
                if (e.NativeErrorCode != 1223) Log.Escreve("elevar", "erro", e.Message);   // 1223 = a pessoa recusou o UAC
                return false;
            }
        }

        // Botao "Abrir como administrador" do modo so leitura
        public static void ReabreComoAdmin()
        {
            SoltaTrava();
            var args = argumentos.Where(a => !string.Equals(a, "--sem-admin", StringComparison.OrdinalIgnoreCase)).ToList();
            if (Eleva(args)) { Application.Current.Shutdown(); return; }
            PegaTrava();
        }

        // A "trava" e o que faz so abrir uma janela do app de cada vez
        public static void SoltaTrava()
        {
            if (trava != null) { try { trava.ReleaseMutex(); } catch { } trava.Dispose(); trava = null; }
        }

        public static void PegaTrava()
        {
            bool nova;
            try { trava = new Mutex(true, Sistema.NomeMutex, out nova); } catch { }
        }

        // ---- desfazer tudo sem abrir a janela ----
        static int DesfazerTudo()
        {
            if (!Sistema.EhAdmin)
            {
                if (Eleva(argumentos)) return 0;
                MessageBox.Show("Para desfazer, o Sato_fps precisa de administrador.", "Sato_fps", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
            PreparaDados(); Sistema.Inicia(); Backup.Carrega();
            Resultado r = Ajuste.DesfazerTudo(Catalogo.Busca);
            Escreve(r.Mensagem + Environment.NewLine, Valor("--saida"));
            if (!Tem("--silencioso"))
                MessageBox.Show(r.Mensagem, "Sato_fps", MessageBoxButton.OK, r.Ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
            return r.Ok ? 0 : 1;
        }

        // ---- saida de texto (o exe e de janela, entao pega o console de quem chamou) ----
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);
        [DllImport("kernel32.dll")] static extern int GetFileType(IntPtr h);

        static void Escreve(string texto, string arquivo)
        {
            if (arquivo != null) File.WriteAllText(arquivo, texto, new UTF8Encoding(true));
            IntPtr h = GetStdHandle(-11);
            int tipo = h == IntPtr.Zero || h == new IntPtr(-1) ? 0 : GetFileType(h);
            try
            {
                if (tipo == 1 || tipo == 3)        // arquivo ou pipe: UTF-8
                {
                    byte[] b = new UTF8Encoding(false).GetBytes(texto);
                    using (Stream s = Console.OpenStandardOutput()) s.Write(b, 0, b.Length);
                }
                else if (AttachConsole(-1)) Console.Out.Write(texto);
            }
            catch { }
        }

        // ---- diagnostico: so le e lista tudo ----
        static void Linha(StringBuilder sb, string nome, Func<string> valor)
        {
            string v;
            try { v = valor(); } catch (Exception e) { v = "erro: " + e.Message; }
            sb.AppendLine(nome + ": " + v);
        }

        static string Sn(bool? b) { return b == true ? "sim" : b == false ? "não" : "?"; }

        static string NomeEstado(Situacao s)
        {
            switch (s.Estado)
            {
                case Estado.Ativo: return "Ativo";
                case Estado.JaEstava: return "Já estava assim";
                case Estado.NaoSeAplica: return "Não se aplica";
                default: return "Disponível";
            }
        }

        static void Estados(StringBuilder sb, IEnumerable<Ajuste> ajustes)
        {
            foreach (Ajuste a in ajustes)
            {
                Situacao s = a.Le();
                sb.AppendLine(string.Format("  {0,-22} {1,-16} {2}{3}{4}", a.Id, NomeEstado(s), a.Titulo,
                    s.Motivo != null ? " (" + s.Motivo + ")" : "", s.Reiniciar ? " [reinicie o PC]" : ""));
            }
        }

        static string Diagnostico() { return Diagnostico(false); }

        // Relatorio para amigos mandarem: o diagnostico sem nome de usuario e conta, e o fim do registro de acoes
        public static string Relatorio()
        {
            var sb = new StringBuilder(Diagnostico(true));
            sb.AppendLine();
            sb.AppendLine("Últimas ações do app:");
            try
            {
                string log = Dados.Pasta == null ? null : Dados.Arquivo("acoes.log");
                if (log != null && File.Exists(log))
                {
                    string[] linhas;
                    using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var sr = new StreamReader(fs, Encoding.UTF8)) linhas = sr.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                    // erros longos: so as 3 primeiras linhas do rastreamento
                    var curtas = new List<string>();
                    int seguidas = 0;
                    foreach (string l in linhas)
                    {
                        bool continuacao = l.StartsWith(" ") || l.StartsWith("\t") || l.StartsWith("---");
                        seguidas = continuacao ? seguidas + 1 : 0;
                        if (seguidas <= 3) curtas.Add(l);
                    }
                    foreach (string l in curtas.Skip(Math.Max(0, curtas.Count - 60))) sb.AppendLine("  " + l);
                }
                else sb.AppendLine("  (nenhuma)");
            }
            catch (Exception e) { sb.AppendLine("  erro: " + e.Message); }
            return Esconde(sb.ToString());
        }

        // Tira o nome da conta do Windows dos caminhos
        static string Esconde(string texto)
        {
            string perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(perfil)) texto = texto.Replace(perfil, "%USERPROFILE%").Replace(perfil.ToLowerInvariant(), "%USERPROFILE%");
            string usuario = Environment.UserName;
            if (!string.IsNullOrEmpty(usuario) && usuario.Length >= 3)
                texto = System.Text.RegularExpressions.Regex.Replace(texto, "\\\\" + System.Text.RegularExpressions.Regex.Escape(usuario) + "(?=\\\\|$)", "\\<usuário>",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline);
            return texto;
        }

        static string Diagnostico(bool relatorio)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Sato_fps " + Versao.Texto + " - " + (relatorio ? "relatório do PC" : "diagnóstico (só leitura)") + " - " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            Linha(sb, "Windows", () => Sistema.Versao());
            sb.AppendLine("Administrador: " + (Sistema.EhAdmin ? "sim" : "não") + (Sistema.UsuarioDiferente != null ? " | " + Sistema.UsuarioDiferente : ""));
            sb.AppendLine("Pasta de dados: " + Dados.Pasta);
            Linha(sb, "Processador", () => Hardware.Cpu() + " (" + Environment.ProcessorCount + " threads)");
            Linha(sb, "Placas de vídeo", () => string.Join("; ", Hardware.Gpus().Select(g => g.Nome + " [" + g.Fabricante + "] driver " + g.Driver + ", " + g.MemoriaMB + " MB")));
            Linha(sb, "Sensores", () => Sensores.Texto());
            Linha(sb, "Memória", () =>
            {
                InfoRam r = Hardware.Ram();
                return r.TotalGB.ToString("0.0") + " GB, " + r.Pentes + " pentes, " + r.VelocidadeAtual + " MT/s (kit " + r.VelocidadeKit + ") " + r.Modelo;
            });
            Linha(sb, "Monitor", () =>
            {
                InfoMonitor m = Hardware.Monitor();
                return m.Nome + " " + m.Largura + "x" + m.Altura + " @ " + m.HzAtual + " Hz (máximo nessa resolução " + m.HzMaxNaResolucao + ", máximo geral " + m.HzMax + ")";
            });
            Linha(sb, "Proteções", () =>
            {
                Protecoes p = Hardware.Protecoes();
                return "Secure Boot " + Sn(p.SecureBoot) + ", TPM 2.0 " + Sn(p.Tpm20) + ", VBS " + Sn(p.Vbs) + ", HVCI " + Sn(p.Hvci);
            });
            Linha(sb, "HAGS", () => { InfoHags h = Hardware.Hags(); return "suportado " + Sn(h.Suportado) + ", ligado " + Sn(h.Ligado) + ", padrão ligado " + Sn(h.PadraoLigado); });
            Linha(sb, "Plano de energia", () => Energia.Nome(Energia.Ativo()) + " {" + Energia.Ativo() + "}");
            Linha(sb, "BitLocker", () => { int b = Sistema.BitLocker(); return b == 1 ? "ligado" : b == 0 ? "desligado" : "não deu para saber"; });

            sb.AppendLine();
            sb.AppendLine("Saúde do PC:");
            foreach (ItemSaude i in Saude.Le(false).Itens) sb.AppendLine("  " + i.Titulo + ": " + i.Valor + " [" + PaginaSaude.NomeNivel(i.Estado) + "]");

            sb.AppendLine();
            sb.AppendLine("Recomendados:");
            Estados(sb, Catalogo.Secao(Catalogo.Recomendados));
            sb.AppendLine("Populares:");
            Estados(sb, Catalogo.Secao(Catalogo.Populares));
            Linha(sb, "Efeitos visuais", () =>
            {
                var at = Efeitos.Atual();
                return Efeitos.NomePerfil(Efeitos.PerfilDe(at)) + " - ligados: " + string.Join(", ", at.Where(kv => kv.Value).Select(kv => kv.Key));
            });

            sb.AppendLine();
            sb.AppendLine("Inicialização:");
            try
            {
                foreach (ItemInicio i in Inicializacao.Lista())
                    sb.AppendLine("  " + (i.Ligado ? "[ligado]    " : "[desligado] ") + i.Exibicao + " - " + i.OrigemTexto +
                                  (i.Aviso != null ? " (" + i.Aviso + ")" : "") + (i.Travado ? " [travado]" : ""));
            }
            catch (Exception e) { sb.AppendLine("  erro: " + e.Message); }
            sb.AppendLine("Limpeza:");
            foreach (AlvoLimpeza a in Limpeza.Alvos())
            {
                try
                {
                    Limpeza.Mede(a);
                    sb.AppendLine("  " + a.Nome + ": " + (a.SemMedida ? "-" : a.Bytes < 0 ? "precisa de administrador para medir" : Limpeza.Tamanho(a.Bytes) + " em " + a.Arquivos + " arquivos"));
                }
                catch (Exception e) { sb.AppendLine("  " + a.Nome + ": " + e.Message); }
            }

            sb.AppendLine();
            try
            {
                Cs2Info cs = Cs2Config.Acha();
                sb.AppendLine("CS2: " + (cs.Instalado ? cs.Exe : "não encontrado"));
                if (cs.Instalado)
                {
                    sb.AppendLine("  Steam: " + cs.Steam + (relatorio ? "" : " | conta " + cs.Conta));
                    sb.AppendLine("  Vídeo: " + (cs.ArquivoVideo == null ? "não encontrado" : relatorio ? "cs2_video.txt encontrado" : cs.ArquivoVideo));
                    if (cs.ArquivoVideo != null)
                    {
                        var v = Cs2Config.Le(cs.ArquivoVideo);
                        sb.AppendLine("  " + Cs2Config.ModoTela(v) + ", " + Cs2Config.Inteiro(v, "setting.defaultres") + "x" + Cs2Config.Inteiro(v, "setting.defaultresheight") +
                                      ", " + Cs2Config.Inteiro(v, "setting.refreshrate_numerator") + " Hz, r_low_latency " + Cs2Config.Inteiro(v, "setting.r_low_latency"));
                        Estados(sb, Cs2Config.Ajustes(cs, Hardware.Monitor()));
                    }
                }
            }
            catch (Exception e) { sb.AppendLine("CS2: erro " + e.Message); }

            Linha(sb, "Jogos", () => string.Join(", ", Biblioteca.Lista(false).GroupBy(j => j.Launcher).Select(g => g.Key + " " + g.Count())));
            Linha(sb, "League of Legends", () =>
            {
                LolInfo lol = Lol.Acha();
                if (!lol.Instalado) return "não encontrado";
                var partidas = Lol.Partidas(lol); ResumoLol r = Lol.Resume(partidas);
                return partidas.Count + " partidas, mediana " + Math.Round(r.Fps) + " FPS, oscilação " + r.Oscilacao.ToString("0.0") + " ms, ping " + Math.Round(r.Ping) + " ms, limite " +
                       Lol.NomeLimite(Ini.Le(lol.Cfg, Lol.Secao, "FrameCapType")) + ", " + Lol.NomeModo(Ini.Le(lol.Cfg, "General", "WindowMode")).ToLowerInvariant();
            });
            try
            {
                ValorantInfo va = Valorant.Acha();
                sb.AppendLine("Valorant: " + (va.Instalado ? va.Exe : "não encontrado"));
                if (va.Instalado)
                {
                    sb.AppendLine("  Riot Client: " + (va.RiotClient ?? "não encontrado"));
                    var m = Ini.Le(va.ArquivoMaquina);
                    var c = Ini.Le(va.ArquivoConta);
                    sb.AppendLine("  " + Valorant.ModoTela(Valorant.Valor(m, "PreferredFullscreenMode")) + ", " + Valorant.Valor(m, "ResolutionSizeX") + "x" + Valorant.Valor(m, "ResolutionSizeY") +
                                  ", VSync " + (Valorant.Valor(m, "bUseVSync") ?? "?") + ", limite " + (Valorant.Valor(m, "FrameRateLimit") ?? "?") +
                                  ", materiais " + Valorant.Qualidade(Valorant.Conta(c, "Int", "MaterialQuality")) + ", nitidez " + (Valorant.Conta(c, "Bool", "ImproveClarity") ?? "padrão"));
                    Estados(sb, Valorant.Ajustes(va));
                }
            }
            catch (Exception e) { sb.AppendLine("Valorant: erro " + e.Message); }

            try
            {
                DiscordInfo di = Discord.Acha();
                sb.AppendLine("Discord: " + (di.Instalado ? "versão " + (di.Versao ?? "?") + (Discord.Rodando() ? ", aberto (" + Discord.MemoriaMB() + " MB)" : ", fechado") : "não encontrado"));
                if (di.Instalado) Estados(sb, new List<Ajuste> { Discord.AjusteAceleracao() });
            }
            catch (Exception e) { sb.AppendLine("Discord: erro " + e.Message); }

            Linha(sb, "Modo hard (simulação)", () =>
            {
                var jogos = ModoHard.Jogos();
                JogoAberto jogo = jogos.FirstOrDefault(x => x.Provavel);
                var f = ModoHard.ParaFechar(jogo, Config.Atual.HardManterVoz).Where(c => c.Fechar).ToList();
                return "jogo: " + (jogo == null ? "nenhum aberto" : jogo.Nome + " [" + jogo.Processo + "] (" + jogo.Motivo + ")") +
                       " | outras janelas: " + string.Join(", ", jogos.Where(x => x != jogo).Take(5).Select(x => x.Processo)) +
                       " | fechariam " + f.Count + ": " + string.Join(", ", f.Select(c => c.Nome));
            });
            Linha(sb, "Hibernação", () => (Hibernacao.Ligada() ? "ligada" : "desligada") + ", hiberfil.sys " + Limpeza.Tamanho(Hibernacao.Tamanho()) + " | " + NomeEstado(Limpeza.AjusteHibernacao().Le()));
            Linha(sb, "Driver da placa (para os shaders)", () => (Limpeza.VersaoDriver() ?? "?") + " | visto antes: " + (Config.Atual.DriverVisto ?? "nunca"));
            Linha(sb, "Teste de memória", () =>
            {
                ResultadoMemoria r = TesteMemoria.Ultimo();
                return r == null ? "nunca rodou" : r.Texto + " em " + r.Quando.ToString("dd/MM/yyyy HH:mm") + " (evento " + r.Codigo + ")";
            });
            try
            {
                var med = Medicao.Historico(5);
                if (med.Count > 0) sb.AppendLine("Medições de FPS:");
                foreach (LinhaMedicao m in med)
                    sb.AppendLine("  " + m.Data + " " + m.Jogo + ": " + m.FpsMedio + " FPS, 1% low " + m.Fps1Low + ", GPU " + m.UsoGpu + "%, " + m.Segundos + " s " + m.Nota);
            }
            catch { }

            sb.AppendLine();
            sb.AppendLine("Valores guardados pelo app: " + Backup.Todos().Count);
            foreach (Pendente p in Backup.Pendentes()) sb.AppendLine("  Reinício pendente: " + p.Titulo);
            return sb.ToString();
        }
    }
}

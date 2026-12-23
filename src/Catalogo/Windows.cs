using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Sato_fps
{
    // Glifos da fonte de icones do Windows (Segoe Fluent Icons / Segoe MDL2 Assets)
    public static class Icones
    {
        public const string Inicio = "\uE80F", Raio = "\uE945", Ajustes = "\uE713", Efeitos = "\uE790", Ligar = "\uE7E8";
        public const string Vassoura = "\uEA99", Jogo = "\uE7FC", Restaurar = "\uE777", Desfazer = "\uE7A7", Ajuda = "\uE897";
        public const string Ok = "\uE73E", Escudo = "\uEA18", Aviso = "\uE7BA", Info = "\uE946", Video = "\uE714";
        public const string Monitor = "\uE7F4", Rede = "\uE968", Mouse = "\uE962", Busca = "\uE721", Chip = "\uE950";
        public const string Velocidade = "\uEC4A", Equalizador = "\uE9E9", Janela = "\uE737", Mensagem = "\uE8BD", Relogio = "\uE823";
        public const string Pasta = "\uE8B7", Lixeira = "\uE74D", Bloqueio = "\uE72E", Grafico = "\uE9D9", Copilot = "\uE99A";
        public const string Mira = "\uF272", Fone = "\uE95B", Salvar = "\uE74E", Parar = "\uE71A", Disco = "\uEDA2", Lua = "\uE708";
        public const string Baixar = "\uE896", Saude = "\uE95E", Biblioteca = "\uE8F1", Lab = "\uE9A1", Voltar = "\uE72B";
        public const string Tocar = "\uE768", Atalho = "\uE71B", Internet = "\uE774", Mao = "\uE7C9", Filtro = "\uE71C";
        public const string Teclado = "\uE765", Widgets = "\uE8A9", Exportar = "\uE898", Importar = "\uE8B5", Fechar = "\uE711";
    }

    public static partial class Catalogo
    {
        public const string Recomendados = "recomendados", Populares = "populares";

        static List<Ajuste> todos;

        public static List<Ajuste> Todos()
        {
            if (todos == null)
            {
                var l = new List<Ajuste>();
                l.AddRange(MontaRecomendados());
                l.AddRange(MontaPopulares());
                todos = l;
            }
            return todos;
        }

        public static void Recarrega() { todos = null; bitlocker = null; }

        public static List<Ajuste> Secao(string secao) { return Todos().Where(a => a.Secao == secao).ToList(); }

        public static Ajuste Busca(string id)
        {
            Ajuste a = Todos().FirstOrDefault(x => x.Id == id);
            if (a != null) return a;
            if (id == Efeitos.IdAjuste) return Efeitos.AjusteAtual();
            if (id == Discord.IdAceleracao) return Discord.AjusteAceleracao();
            if (id == Limpeza.IdHibernacao) return Limpeza.AjusteHibernacao();
            return Lol.Busca(id) ?? Valorant.Busca(id);
        }

        // ---- busca da pagina de ajustes: sem ligar para acento nem maiuscula ----
        public static string Simples(string texto)
        {
            var sb = new StringBuilder();
            foreach (char c in (texto ?? "").Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        // Todas as palavras procuradas tem que aparecer no titulo, na descricao ou na nota
        public static bool Combina(Ajuste a, string procura)
        {
            string texto = Simples(a.Titulo + "\n" + a.Descricao + "\n" + a.Nota);
            return Simples(procura).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).All(texto.Contains);
        }

        static Ajuste Novo(string id, string titulo, string secao, string icone)
        {
            var a = new Ajuste();
            a.Id = id; a.Titulo = titulo; a.Secao = secao; a.Icone = icone;
            return a;
        }

        static List<Op> Lista(params Op[] ops) { return new List<Op>(ops); }

        static OpRegistro Hkcu(string caminho, string nome, long valor, long? padrao) { return OpRegistro.Dword(Raiz.HKCU, caminho, nome, valor, padrao); }
        static OpRegistro Hklm(string caminho, string nome, long valor, long? padrao) { return OpRegistro.Dword(Raiz.HKLM, caminho, nome, valor, padrao); }

        const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        const string ExplorerAvancado = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string GameConfig = @"System\GameConfigStore";
        const string Mouse = @"Control Panel\Mouse";

        const string Pacotes = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

        static bool CopilotInstalado()
        {
            if (Registro.Subchaves(Raiz.HKCU, Pacotes).Any(p => p.StartsWith("Microsoft.Copilot_", StringComparison.OrdinalIgnoreCase))) return true;
            if (Sistema.Build == 22621 || Sistema.Build == 22631) return true;        // Copilot antigo, na lateral
            return Registro.LeInt(Raiz.HKCU, ExplorerAvancado, "ShowCopilotButton") == 1;
        }

        // Navegador instalado, pelo registro que o Windows usa para achar programas
        static bool TemPrograma(string exe)
        {
            const string k = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";
            string caminho = Registro.LeTexto(Raiz.HKLM, k + exe, "") ?? Registro.LeTexto(Raiz.HKCU, k + exe, "");
            return caminho != null && File.Exists(caminho.Trim('"'));
        }

        static List<Op> OpsNavegadores()
        {
            const string edge = @"SOFTWARE\Policies\Microsoft\Edge", chrome = @"SOFTWARE\Policies\Google\Chrome";
            var ops = new List<Op>();
            if (TemPrograma("msedge.exe"))
            {
                // sem a regra, quem decide e a pessoa nas opcoes do navegador: por isso nao tem padrao aqui
                ops.Add(Hklm(edge, "StartupBoostEnabled", 0, null));
                ops.Add(Hklm(edge, "BackgroundModeEnabled", 0, null));
            }
            if (TemPrograma("chrome.exe")) ops.Add(Hklm(chrome, "BackgroundModeEnabled", 0, null));
            foreach (OpRegistro o in ops) o.Rotulo = (o.Caminho == edge ? "Edge: " : "Chrome: ") + o.Nome + " = 0";
            return ops;
        }

        // Atalhos de acessibilidade do teclado que abrem uma janela no meio do jogo
        static OpAtalho[] AtalhosTeclado()
        {
            return new[] { new OpAtalho("StickyKeys", 510, "Shift 5 vezes"), new OpAtalho("Keyboard Response", 126, "segurar o Shift direito"),
                           new OpAtalho("ToggleKeys", 62, "segurar o Num Lock") };
        }

        static string TeclasEmUso()
        {
            string[] nomes = { "Teclas de Aderência", "Teclas de Filtro", "Teclas de Alternância" };
            OpAtalho[] ops = AtalhosTeclado();
            var usa = nomes.Where((n, i) => (ops[i].Flags() & OpAtalho.Ligado) != 0).ToList();
            return usa.Count == 0 ? null : string.Join(" e ", usa);
        }

        // Preferencia "alto desempenho" para cada jogo da biblioteca (2 = DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE)
        static List<Op> OpsPlacaPorJogo()
        {
            return Biblioteca.Lista(false).Select(Biblioteca.ExeDoJogo).Where(e => e != null).Distinct(StringComparer.OrdinalIgnoreCase)
                             .Select(e => (Op)new OpDirectX(e, "GpuPreference", "2")).ToList();
        }

        public static void MouseAoVivo()
        {
            int vel, l1, l2;
            int.TryParse(Registro.LeTexto(Raiz.HKCU, Mouse, "MouseSpeed") ?? "1", out vel);
            int.TryParse(Registro.LeTexto(Raiz.HKCU, Mouse, "MouseThreshold1") ?? "6", out l1);
            int.TryParse(Registro.LeTexto(Raiz.HKCU, Mouse, "MouseThreshold2") ?? "10", out l2);
            Spi.DefineMouse(new[] { l1, l2, vel });
        }

        static List<Ajuste> MontaRecomendados()
        {
            var l = new List<Ajuste>();
            Ajuste a;

            a = Novo("plano-maximo", "Desempenho Máximo", Recomendados, Icones.Raio);
            a.Descricao = "Ativa o plano de energia Desempenho Máximo: o processador não entra em economia nem demora para acelerar.";
            a.Nota = "Gasta um pouco mais de energia com o PC parado. Desfazer volta ao plano que você usava.";
            a.Efeitos = new[] { "Mais FPS", "Menos atraso" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(new OpPlano());
            a.NaoSeAplica = () => Energia.Nome(Energia.Maximo) == null && !Energia.Planos().Any(Energia.EhMaximo)
                ? "este Windows não tem o plano Desempenho Máximo" : null;
            l.Add(a);

            a = Novo("modo-jogo", "Modo de Jogo do Windows", Recomendados, Icones.Jogo);
            a.Descricao = "Deixa o Windows dar prioridade ao jogo aberto e segurar atualizações e notificações durante a partida.";
            a.Nota = "Já vem ligado na maioria dos PCs; aqui só garante.";
            a.Efeitos = new[] { "Mais FPS" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(Hkcu(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, 1));
            l.Add(a);

            a = Novo("gravacao-xbox", "Gravação do Xbox desligada", Recomendados, Icones.Video);
            a.Descricao = "Desliga a gravação em segundo plano e os clipes da Xbox Game Bar.";
            a.Nota = "A Game Bar continua abrindo com Win+G. Para gravar clipes, desfaça.";
            a.Efeitos = new[] { "Menos coisa rodando", "Mais FPS" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(
                Hkcu(GameConfig, "GameDVR_Enabled", 0, 1),
                Hkcu(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, 1),
                Hkcu(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0, 0));
            l.Add(a);

            a = Novo("hags", "Agendamento de GPU (HAGS)", Recomendados, Icones.Chip);
            a.Descricao = "A própria placa de vídeo organiza a fila de trabalho, em vez do processador.";
            a.Nota = "Varia de PC para PC: meça o FPS antes e depois. Necessário para o DLSS 3 com geração de quadros.";
            a.Efeitos = new[] { "Menos atraso", "Mais FPS" }; a.Prova = "Efeito pequeno";
            a.PedeReinicio = true;
            a.CriaOps = () => Lista(Hklm(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, Hardware.Hags().PadraoLigado ? 2 : 1));
            a.NaoSeAplica = () =>
            {
                if (Sistema.Build < 19041) return "precisa do Windows 10 2004 ou mais novo";
                return Hardware.Hags().Suportado ? null : "a placa de vídeo ou o driver não suporta";
            };
            l.Add(a);

            a = Novo("janela-otimizada", "Jogos em janela otimizados", Recomendados, Icones.Janela);
            a.Descricao = "Faz jogos DirectX 10 e 11 em janela ou sem borda usarem o modo de apresentação moderno, com menos atraso.";
            a.Nota = "Só muda algo em janela ou tela cheia em janela. Em tela cheia normal não faz diferença.";
            a.Efeitos = new[] { "Menos atraso" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(new OpDirectX("SwapEffectUpgradeEnable", "1"));
            a.NaoSeAplica = () => Sistema.Win11 ? null : "só existe no Windows 11";
            l.Add(a);

            a = Novo("apps-segundo-plano", "Apps da Store em segundo plano", Recomendados, Icones.Ajustes);
            a.Descricao = "Impede que aplicativos da Microsoft Store fiquem rodando escondidos.";
            a.Nota = "Apps da Store (Clima, Fotos, Xbox) podem parar de mostrar notificações. Programas normais, como Steam e Discord, não mudam.";
            a.Efeitos = new[] { "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () =>
            {
                var ops = Lista(Hklm(@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2, null));
                if (!Sistema.Win11) ops.Add(Hkcu(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, 0));
                return ops;
            };
            l.Add(a);

            a = Novo("dicas-anuncios", "Dicas, sugestões e anúncios", Recomendados, Icones.Mensagem);
            a.Descricao = "Desliga sugestões no Iniciar, dicas, propaganda no Explorador, instalação automática de apps sugeridos e o ID de anúncios.";
            a.Nota = "Não muda o FPS; deixa o Windows mais limpo e com menos coisa baixando sozinha.";
            a.Efeitos = new[] { "Menos coisa rodando", "Privacidade" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(
                Hkcu(Cdm, "SubscribedContent-338388Enabled", 0, 1),
                Hkcu(Cdm, "SubscribedContent-338389Enabled", 0, 1),
                Hkcu(Cdm, "SubscribedContent-338393Enabled", 0, 1),
                Hkcu(Cdm, "SubscribedContent-353694Enabled", 0, 1),
                Hkcu(Cdm, "SubscribedContent-353696Enabled", 0, 1),
                Hkcu(Cdm, "SubscribedContent-310093Enabled", 0, 1),
                Hkcu(Cdm, "SystemPaneSuggestionsEnabled", 0, 1),
                Hkcu(Cdm, "SoftLandingEnabled", 0, 1),
                Hkcu(Cdm, "SilentInstalledAppsEnabled", 0, 1),
                Hkcu(Cdm, "RotatingLockScreenOverlayEnabled", 0, 1),
                Hkcu(ExplorerAvancado, "Start_IrisRecommendations", 0, 1),
                Hkcu(ExplorerAvancado, "ShowSyncProviderNotifications", 0, 1),
                Hkcu(@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0, 1),
                Hkcu(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, 1),
                Hkcu(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1));
            a.DepoisDeMudar = Sistema.AvisaMudancas;
            l.Add(a);

            a = Novo("copilot", "Desativar Copilot", Recomendados, Icones.Copilot);
            a.Descricao = "Esconde o botão do Copilot e bloqueia o Copilot do Windows.";
            a.Nota = "O app novo do Copilot pode ser desinstalado em Configurações > Aplicativos.";
            a.Efeitos = new[] { "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(
                Hkcu(ExplorerAvancado, "ShowCopilotButton", 0, 1),
                Hkcu(@"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, 0),
                Hklm(@"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, 0));
            a.NaoSeAplica = () => CopilotInstalado() ? null : "o Copilot não está instalado";
            a.DepoisDeMudar = Sistema.AvisaMudancas;
            l.Add(a);

            a = Novo("inicializacao-rapida", "Desativar Inicialização Rápida", Recomendados, Icones.Ligar);
            a.Descricao = "Faz o PC desligar de verdade: drivers e memória começam limpos a cada vez que liga.";
            a.Nota = "O PC demora alguns segundos a mais para ligar. Evita problemas depois de atualizar drivers.";
            a.Efeitos = new[] { "Estabilidade" }; a.Prova = "Comprovado";
            a.CriaOps = () => Lista(Hklm(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1));
            l.Add(a);

            a = Novo("entrega-p2p", "Windows Update sem enviar para outros PCs", Recomendados, Icones.Rede);
            a.Descricao = "O Windows Update deixa de enviar pedaços de atualizações para outros PCs pela internet.";
            a.Nota = "As atualizações continuam chegando direto da Microsoft.";
            a.Efeitos = new[] { "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(Hklm(@"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, null));
            l.Add(a);

            a = Novo("telemetria", "Telemetria no mínimo", Recomendados, Icones.Grafico);
            a.Descricao = "Desliga o serviço de telemetria e deixa o envio de dados de diagnóstico no mínimo obrigatório.";
            a.Nota = "O Windows Update e a Microsoft Store continuam funcionando.";
            a.Efeitos = new[] { "Privacidade", "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(
                new OpServico("DiagTrack", "Disabled"),
                Hklm(@"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 1, null));
            a.NaoSeAplica = () => Servicos.Existe("DiagTrack") ? null : "o serviço de telemetria não existe neste Windows";
            l.Add(a);

            a = Novo("mouse-aceleracao", "Aceleração do mouse desligada", Recomendados, Icones.Mouse);
            a.Descricao = "Desliga a opção \"Aumentar a precisão do ponteiro\": o cursor anda sempre a mesma distância para o mesmo movimento.";
            a.Nota = "No CS2 não muda nada, porque o jogo lê o mouse direto. Ajuda em jogos e menus que usam o cursor do Windows.";
            a.Prova = "Efeito pequeno";
            a.CriaOps = () => Lista(
                OpRegistro.Texto(Raiz.HKCU, Mouse, "MouseSpeed", "0", "1"),
                OpRegistro.Texto(Raiz.HKCU, Mouse, "MouseThreshold1", "0", "6"),
                OpRegistro.Texto(Raiz.HKCU, Mouse, "MouseThreshold2", "0", "10"));
            a.DepoisDeMudar = MouseAoVivo;
            l.Add(a);

            a = Novo("teclas-aderencia", "Janela das teclas de aderência", Recomendados, Icones.Teclado);
            a.Descricao = "Tira o atalho que abre uma janela do Windows no meio do jogo quando você aperta Shift 5 vezes ou segura o Shift direito ou o Num Lock.";
            a.Nota = "Só o atalho sai. As teclas de aderência, de filtro e de alternância continuam em Configurações > Acessibilidade > Teclado.";
            a.Efeitos = new[] { "Sem interrupção" }; a.Prova = "Comprovado";
            a.CriaOps = () => AtalhosTeclado().Cast<Op>().ToList();
            a.NaoSeAplica = () =>
            {
                string usa = TeclasEmUso();
                return usa == null ? null : "você usa as " + usa + ", e o atalho serve para ligar e desligar";
            };
            a.DepoisDeMudar = () => { foreach (OpAtalho o in AtalhosTeclado()) Spi.DefineAtalho(o.Recurso, !o.NoAlvo()); };
            l.Add(a);

            a = Novo("navegadores-fundo", "Edge e Chrome em segundo plano", Recomendados, Icones.Internet);
            a.Descricao = "Impede que o Edge e o Chrome continuem rodando escondidos depois de fechar, e que o Edge já suba junto com o Windows.";
            a.Nota = "O navegador passa a mostrar \"gerenciado pela organização\": é só esta regra. Sites e extensões não avisam mais com ele fechado. Vale quando ele abrir de novo.";
            a.Aviso = "o navegador passa a mostrar \"gerenciado pela organização\"";
            a.Efeitos = new[] { "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.CriaOps = OpsNavegadores;
            a.NaoSeAplica = () => TemPrograma("msedge.exe") || TemPrograma("chrome.exe") ? null : "o Edge e o Chrome não estão instalados";
            l.Add(a);

            a = Novo("widgets", "Widgets desligados", Recomendados, Icones.Widgets);
            a.Descricao = Sistema.Win11 ? "Tira os Widgets do Windows, que carregam clima e notícias em segundo plano."
                                        : "Tira \"Notícias e interesses\" da barra de tarefas, que carrega clima e notícias em segundo plano.";
            a.Nota = "O clima some da barra de tarefas.";
            a.Efeitos = new[] { "Menos coisa rodando" }; a.Prova = "Efeito pequeno";
            a.PedeReinicio = true;
            a.CriaOps = () => Lista(Sistema.Win11 ? Hklm(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, 1)
                                                  : Hklm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0, 1));
            a.NaoSeAplica = () =>
            {
                if (!Sistema.Win11) return Sistema.Build >= 19041 ? null : "este Windows não tem Notícias e interesses";
                return Registro.Subchaves(Raiz.HKCU, Pacotes).Any(p => p.StartsWith("MicrosoftWindows.Client.WebExperience_", StringComparison.OrdinalIgnoreCase))
                    ? null : "os Widgets não estão instalados";
            };
            a.DepoisDeMudar = Sistema.AvisaMudancas;
            l.Add(a);

            a = Novo("pesquisa-internet", "Sugestões da internet na pesquisa", Recomendados, Icones.Busca);
            a.Descricao = "A pesquisa do Iniciar mostra só o que está no PC, sem resultados do Bing nem os destaques do dia.";
            a.Nota = "Há relatos de resultados da internet que continuam aparecendo no Windows 11. O Explorador de Arquivos também deixa de lembrar o que você já buscou.";
            a.Efeitos = new[] { "Menos coisa rodando", "Privacidade" }; a.Prova = "Efeito pequeno";
            a.PedeReinicio = true;
            a.CriaOps = () => Lista(
                Hkcu(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, 0),
                Hklm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "EnableDynamicContentInWSB", 0, 1));
            a.NaoSeAplica = () => Sistema.Build >= 19041 ? null : "precisa do Windows 10 2004 ou mais novo";
            a.DepoisDeMudar = Sistema.AvisaMudancas;
            l.Add(a);

            a = Novo("placa-por-jogo", "Placa de vídeo certa em cada jogo", Recomendados, Icones.Chip);
            a.Descricao = "Em notebook com duas placas de vídeo, faz cada jogo instalado abrir na placa mais forte.";
            a.Nota = "Só muda algo se o jogo abria na placa econômica. Jogo do Xbox fica de fora: escolha em Configurações > Sistema > Tela > Elementos gráficos.";
            a.Efeitos = new[] { "Mais FPS" }; a.Prova = "Efeito pequeno";
            a.CriaOps = OpsPlacaPorJogo;
            a.NaoSeAplica = () =>
            {
                if (Hardware.Gpus().Count < 2) return "este PC tem uma placa de vídeo só";
                if (!Hardware.TemBateria()) return "só serve para notebook com duas placas de vídeo";
                return OpsPlacaPorJogo().Count > 0 ? null : "nenhum jogo encontrado";
            };
            l.Add(a);

            return l;
        }
    }
}

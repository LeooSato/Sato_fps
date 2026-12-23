using System;
using System.Collections.Generic;
using System.Linq;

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

        static bool CopilotInstalado()
        {
            const string pacotes = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            if (Registro.Subchaves(Raiz.HKCU, pacotes).Any(p => p.StartsWith("Microsoft.Copilot_", StringComparison.OrdinalIgnoreCase))) return true;
            if (Sistema.Build == 22621 || Sistema.Build == 22631) return true;        // Copilot antigo, na lateral
            return Registro.LeInt(Raiz.HKCU, ExplorerAvancado, "ShowCopilotButton") == 1;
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

            return l;
        }
    }
}

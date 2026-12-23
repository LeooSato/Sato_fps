using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    public class PaginaValorant : Pagina
    {
        public override string Id { get { return "valorant"; } }
        public override string Nome { get { return "Valorant"; } }
        public override string Icone { get { return Icones.Mira; } }
        public override string Grupo { get { return "Jogar"; } }
        public override string Dentro { get { return "jogos"; } }

        public bool MostrarResultado;       // aberta pelo vigia quando o jogo fechou

        ValorantInfo va;
        ContentControl lugarResultado, lugarVideo, lugarMedicoes;
        ModoJogoUi modo;

        class DadosVideo
        {
            public Dictionary<string, string> Maquina, Conta;
            public bool Rodando;
            public List<Ajuste> Ajustes = new List<Ajuste>();
            public List<Situacao> Estados = new List<Situacao>();
        }

        public override FrameworkElement Monta()
        {
            va = Valorant.Acha();
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("Valorant", "Vídeo do jogo, modo jogo e medições de FPS do Valorant.", null));
            if (!va.Instalado)
            {
                raiz.Children.Add(U.Cartao(U.Vazio(Icones.Mira, "Valorant não encontrado",
                    "Não achei o Valorant neste PC. Se ele estiver instalado, abra o jogo uma vez pelo Riot Client e volte aqui.")));
                return raiz;
            }
            lugarResultado = new ContentControl(); lugarResultado.Focusable = false;
            raiz.Children.Add(lugarResultado);

            var secVideo = U.Secao("Vídeo do Valorant",
                "Modo de tela e VSync ficam no PC e dá para corrigir aqui. Qualidade e nitidez ficam na sua conta da Riot: o Sato_fps só mostra e diz onde mudar.");
            secVideo.Margin = new Thickness(0, 0, 0, 12);
            raiz.Children.Add(secVideo);
            lugarVideo = new ContentControl(); lugarVideo.Focusable = false;
            lugarVideo.Content = U.Cartao(U.Carregando("Lendo o vídeo do Valorant..."));
            raiz.Children.Add(lugarVideo);

            raiz.Children.Add(U.Secao("Modo jogo",
                "Fecha o que pesa, para serviços que não fazem falta e abre o Valorant pelo Riot Client. Quando o jogo fecha, desfaz o overclock e guarda o FPS."));
            modo = new ModoJogoUi(P, Jogo.Valorant);
            raiz.Children.Add(modo.Monta());

            raiz.Children.Add(U.Secao("Medições de FPS", "Média e 1% low de cada partida medida, com o uso da placa de vídeo."));
            lugarMedicoes = new ContentControl(); lugarMedicoes.Focusable = false;
            lugarMedicoes.Content = U.Cartao(U.Carregando("Lendo as medições..."));
            raiz.Children.Add(lugarMedicoes);

            Pronta = Task.WhenAll(CarregaVideo(), modo.Carrega(),
                MedicoesUi.Carrega(lugarMedicoes, lugarResultado, "Valorant", MostrarResultado,
                    "Ligue \"Medir o FPS da partida\" no modo jogo e jogue. O resultado aparece aqui quando o Valorant fechar."));
            return raiz;
        }

        async Task CarregaVideo()
        {
            DadosVideo d;
            try
            {
                d = await Task.Run(() =>
                {
                    var x = new DadosVideo();
                    x.Rodando = Valorant.Rodando();
                    x.Maquina = Ini.Le(va.ArquivoMaquina);
                    x.Conta = Ini.Le(va.ArquivoConta);
                    x.Ajustes = Valorant.Ajustes(va);
                    x.Estados = x.Ajustes.Select(a => a.Le()).ToList();
                    return x;
                });
            }
            catch (Exception e)
            {
                lugarVideo.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler o vídeo do Valorant", Sistema.Explica(e)));
                return;
            }
            if (d.Maquina.Count == 0)
            {
                lugarVideo.Content = U.Cartao(U.Vazio(Icones.Video, "Configurações não encontradas",
                    "Abra o Valorant, entre numa partida ou no campo de treino e feche: ele cria os arquivos de configuração."));
                return;
            }
            var m = d.Maquina; var c = d.Conta;
            var pilha = new StackPanel();
            if (d.Rodando)
            {
                var f = U.Faixa("ambar", Icones.Aviso, "O Valorant está aberto", "Feche o jogo para corrigir: ele regrava as configurações ao sair.", null);
                f.Margin = new Thickness(0, 0, 0, 16);
                pilha.Children.Add(f);
            }

            var dados = new GradeResponsiva();
            dados.LarguraMinima = 116; dados.MaxColunas = 6; dados.Espaco = 12;
            string w = Valorant.Valor(m, "ResolutionSizeX"), h = Valorant.Valor(m, "ResolutionSizeY");
            bool? barras = Valorant.Sim(m, "bShouldLetterbox");
            dados.Children.Add(U.Dado("Modo", Valorant.ModoTela(Valorant.Valor(m, "PreferredFullscreenMode")), null));
            dados.Children.Add(U.Dado("Resolução", w != null && h != null ? w + "x" + h : "padrão",
                barras == null ? null : barras.Value ? "com barras pretas" : "esticada"));
            dados.Children.Add(U.Dado("Limite de FPS", LimiteFps(Valorant.Valor(m, "FrameRateLimit")), null));
            bool? vsync = Valorant.Sim(m, "bUseVSync");
            dados.Children.Add(U.Dado("VSync", vsync == true ? "Ligado" : "Desligado", null));
            dados.Children.Add(U.Dado("Materiais", Valorant.Qualidade(Valorant.Conta(c, "Int", "MaterialQuality")), null));
            dados.Children.Add(U.Dado("Texturas", Valorant.Qualidade(Valorant.Conta(c, "Int", "TextureQuality")), null));
            dados.Children.Add(U.Dado("Detalhes", Valorant.Qualidade(Valorant.Conta(c, "Int", "DetailQuality")), null));
            dados.Children.Add(U.Dado("Interface", Valorant.Qualidade(Valorant.Conta(c, "Int", "UIQuality")), null));
            dados.Children.Add(U.Dado("Melhorar nitidez", LigaDesliga(c, "Bool", "ImproveClarity", false), null));
            dados.Children.Add(U.Dado("Nitidez experimental", LigaDesliga(c, "Bool", "AdaptiveSharpenEnabled", false), null));
            dados.Children.Add(U.Dado("Sombras", LigaDesliga(c, "Bool", "ShadowsEnabled", false), null));
            dados.Children.Add(U.Dado("Distorção", LigaDesliga(c, "Bool", "DisableDistortion", true), null));
            var cartaoDados = U.Cartao(dados);
            cartaoDados.Margin = new Thickness(0, 0, 0, 16);
            pilha.Children.Add(cartaoDados);

            // o que custa FPS e esta ligado (fica na conta: so da para mudar no jogo)
            var pesados = new List<string>();
            if (Valorant.Sim(c, "EAresBoolSettingName::ImproveClarity") == true) pesados.Add("Melhorar nitidez");
            if (Valorant.Sim(c, "EAresBoolSettingName::AdaptiveSharpenEnabled") == true) pesados.Add("Nitidez experimental");
            if (Valorant.Sim(c, "EAresBoolSettingName::ShadowsEnabled") == true) pesados.Add("Sombras");
            if (Valorant.Sim(c, "EAresBoolSettingName::DisableDistortion") == false) pesados.Add("Distorção");
            foreach (string q in new[] { "MaterialQuality", "TextureQuality", "DetailQuality" })
            {
                string v = Valorant.Conta(c, "Int", q);
                if (v != null && v != "0") pesados.Add(q == "MaterialQuality" ? "Materiais acima de Baixa" : q == "TextureQuality" ? "Texturas acima de Baixa" : "Detalhes acima de Baixa");
            }
            FrameworkElement aviso;
            if (pesados.Count > 0)
                aviso = U.Faixa("ambar", Icones.Info, "Ainda dá para ganhar FPS no jogo",
                    "Ligado agora: " + string.Join(", ", pesados) + ". Cada um custa um pouco de FPS. Mude em Configurações > Vídeo > Qualidade gráfica (fica salvo na sua conta).", null);
            else
                aviso = U.Faixa("verde", Icones.Ok, "Qualidade gráfica no mais leve", "Materiais, texturas e detalhes no mínimo e os efeitos pesados desligados.", null);
            aviso.Margin = new Thickness(0, 0, 0, 16);
            pilha.Children.Add(aviso);

            var grade = new GradeResponsiva();
            grade.LarguraMinima = 300; grade.MaxColunas = 3;
            for (int i = 0; i < d.Ajustes.Count; i++)
                grade.Children.Add(CartaoAjuste.Novo(P, d.Ajustes[i], d.Estados[i], "Corrigir", null));
            grade.Children.Add(CartaoConfira());
            pilha.Children.Add(grade);
            lugarVideo.Content = pilha;
        }

        // Itens que o app nao consegue ler no arquivo
        FrameworkElement CartaoConfira()
        {
            var p = new StackPanel();
            var topo = U.Linha(U.BlocoIcone(Icones.Info, "neutro", 40), U.M(U.Texto("Confira no jogo", "TxtCartaoTitulo"), 14, 0, 0, 0));
            ((FrameworkElement)topo.Children[1]).VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(topo);
            p.Children.Add(U.M(U.Texto("O Sato_fps não consegue ler estes. Os nomes podem mudar um pouco conforme a versão do jogo.", "TxtDescricao"), 0, 12, 0, 8));
            bool nvidia = Hardware.FabricanteGpu() == "NVIDIA";
            p.Children.Add(ModoJogoUi.Item(Icones.Chip, "Renderização multithread: ligada", "Vídeo > Qualidade gráfica. Usa mais núcleos do processador."));
            if (nvidia) p.Children.Add(ModoJogoUi.Item(Icones.Velocidade, "NVIDIA Reflex: Ligado + Boost", "Vídeo > Qualidade gráfica. Menos atraso, sem perder FPS."));
            p.Children.Add(ModoJogoUi.Item(Icones.Mouse, "Buffer de entrada bruta: ligado", "Controles > Geral. Ajuda com mouse de 1000 Hz ou mais."));
            return U.Cartao(p);
        }

        static string LimiteFps(string v)
        {
            double n;
            if (v == null || !double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out n) || n <= 0) return "Sem limite";
            return Math.Round(n) + " FPS";
        }

        // invertido: a chave diz "desligar" (DisableDistortion=True quer dizer distorcao desligada)
        static string LigaDesliga(Dictionary<string, string> c, string tipo, string nome, bool invertido)
        {
            bool? v = Valorant.Sim(c, "EAres" + tipo + "SettingName::" + nome);
            if (v == null) return "padrão";
            return (v.Value != invertido) ? "Ligado" : "Desligado";
        }
    }
}

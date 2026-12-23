using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    public class PaginaCs2 : Pagina
    {
        public override string Id { get { return "cs2"; } }
        public override string Nome { get { return "CS2"; } }
        public override string Icone { get { return Icones.Jogo; } }
        public override string Grupo { get { return "Jogar"; } }
        public override string Dentro { get { return "jogos"; } }

        public bool MostrarResultado;       // aberta pelo vigia quando o jogo fechou

        Cs2Info cs;
        ContentControl lugarResultado, lugarVideo, lugarMedicoes;
        ModoJogoUi modo;
        ConfigProUi pro;
        public Pro ExemploPro;              // nas capturas

        class DadosVideo
        {
            public Dictionary<string, string> Valores;
            public InfoMonitor Monitor;
            public int HzMax;
            public List<Ajuste> Ajustes = new List<Ajuste>();
            public List<Situacao> Estados = new List<Situacao>();
            public bool Rodando;
        }

        public override FrameworkElement Monta()
        {
            cs = Cs2Config.Acha();
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("CS2", "Vídeo do jogo, modo jogo e medições de FPS do Counter-Strike 2.", null));
            if (!cs.Instalado)
            {
                raiz.Children.Add(U.Cartao(U.Vazio(Icones.Jogo, "CS2 não encontrado",
                    "Não achei o Counter-Strike 2 na Steam deste PC. Se ele estiver instalado, abra o jogo uma vez pela Steam e volte aqui.")));
                return raiz;
            }
            lugarResultado = new ContentControl(); lugarResultado.Focusable = false;
            raiz.Children.Add(lugarResultado);

            var secVideo = U.Secao("Vídeo do CS2", cs.Conta == null ? null : "Conta Steam " + cs.Conta + ". O Sato_fps faz uma cópia do arquivo antes de mudar.");
            secVideo.Margin = new Thickness(0, 0, 0, 12);
            raiz.Children.Add(secVideo);
            lugarVideo = new ContentControl(); lugarVideo.Focusable = false;
            lugarVideo.Content = U.Cartao(U.Carregando("Lendo o vídeo do CS2..."));
            raiz.Children.Add(lugarVideo);

            if (pro == null) pro = new ConfigProUi(P, CarregaVideo);
            if (ExemploPro != null) pro.Atual = ExemploPro;
            raiz.Children.Add(pro.Monta());

            raiz.Children.Add(U.Secao("Modo jogo",
                "Fecha o que pesa, para serviços que não fazem falta e abre o CS2. Quando o jogo fecha, desfaz o overclock e guarda o FPS."));
            modo = new ModoJogoUi(P, Jogo.Cs2);
            raiz.Children.Add(modo.Monta());

            var secMed = U.Secao("Medições de FPS", "Média e 1% low de cada partida medida, com o uso da placa de vídeo.");
            raiz.Children.Add(secMed);
            lugarMedicoes = new ContentControl(); lugarMedicoes.Focusable = false;
            lugarMedicoes.Content = U.Cartao(U.Carregando("Lendo as medições..."));
            raiz.Children.Add(lugarMedicoes);

            Pronta = Task.WhenAll(CarregaVideo(), pro.Carrega(), modo.Carrega(),
                MedicoesUi.Carrega(lugarMedicoes, lugarResultado, "CS2", MostrarResultado,
                    "Ligue \"Medir o FPS da partida\" e jogue. O resultado aparece aqui quando o CS2 fechar."));
            return raiz;
        }

        // ---- video ----
        async Task CarregaVideo()
        {
            DadosVideo d;
            try
            {
                d = await Task.Run(() =>
                {
                    var x = new DadosVideo();
                    x.Rodando = Cs2Config.Rodando();
                    x.Monitor = Hardware.Monitor();
                    if (cs.ArquivoVideo == null) return x;
                    x.Valores = Cs2Config.Le(cs.ArquivoVideo);
                    int w = Cs2Config.Inteiro(x.Valores, "setting.defaultres"), h = Cs2Config.Inteiro(x.Valores, "setting.defaultresheight");
                    var hzs = Hardware.Frequencias(x.Monitor.Dispositivo, w, h);
                    x.HzMax = hzs.Count > 0 ? hzs.Max() : 0;
                    x.Ajustes = Cs2Config.Ajustes(cs, x.Monitor);
                    x.Estados = x.Ajustes.Select(a => a.Le()).ToList();
                    return x;
                });
            }
            catch (Exception e)
            {
                lugarVideo.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler o vídeo do CS2", Sistema.Explica(e)));
                return;
            }
            if (d.Valores == null)
            {
                lugarVideo.Content = U.Cartao(U.Vazio(Icones.Video, "Arquivo de vídeo não encontrado",
                    "Abra o CS2, mude qualquer opção de vídeo e feche o jogo: ele cria o arquivo cs2_video.txt."));
                return;
            }
            var v = d.Valores;
            var pilha = new StackPanel();
            if (d.Rodando)
            {
                var f = U.Faixa("ambar", Icones.Aviso, "O CS2 está aberto", "Feche o jogo para corrigir: ele regrava o arquivo de vídeo ao sair.", null);
                f.Margin = new Thickness(0, 0, 0, 16);
                pilha.Children.Add(f);
            }
            var dados = new GradeResponsiva();
            dados.LarguraMinima = 116; dados.MaxColunas = 6; dados.Espaco = 12;
            int num = Cs2Config.Inteiro(v, "setting.refreshrate_numerator"), den = Math.Max(1, Cs2Config.Inteiro(v, "setting.refreshrate_denominator"));
            int lat = Cs2Config.Inteiro(v, "setting.r_low_latency"), msaa = Cs2Config.Inteiro(v, "setting.msaa_samples");
            dados.Children.Add(U.Dado("Modo", Cs2Config.ModoTela(v), null));
            dados.Children.Add(U.Dado("Resolução", Cs2Config.Inteiro(v, "setting.defaultres") + "x" + Cs2Config.Inteiro(v, "setting.defaultresheight"), null));
            dados.Children.Add(U.Dado("Frequência", (num / den) + " Hz", d.HzMax > 0 ? "máximo: " + d.HzMax + " Hz" : null));
            string nomeLat = Hardware.FabricanteGpu() == "NVIDIA" ? "NVIDIA Reflex" : "Anti-Lag 2";
            dados.Children.Add(U.Dado(nomeLat, lat == 0 ? "Desligado" : lat == 2 ? "Ligado + Boost" : "Ligado", null));
            dados.Children.Add(U.Dado("MSAA", msaa <= 1 ? "Desligado" : msaa + "x", null));
            dados.Children.Add(U.Dado("VSync", Cs2Config.Inteiro(v, "setting.mat_vsync") == 0 ? "Desligado" : "Ligado", null));
            var cartaoDados = U.Cartao(dados);
            cartaoDados.Margin = new Thickness(0, 0, 0, 16);
            pilha.Children.Add(cartaoDados);

            var grade = new GradeResponsiva();
            grade.LarguraMinima = 300; grade.MaxColunas = 3;
            for (int i = 0; i < d.Ajustes.Count; i++)
                grade.Children.Add(CartaoAjuste.Novo(P, d.Ajustes[i], d.Estados[i], "Corrigir", null));
            pilha.Children.Add(grade);
            lugarVideo.Content = pilha;
        }
    }
}

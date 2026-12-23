using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sato_fps.Ui
{
    // Medir o FPS de qualquer jogo, sem modo jogo
    public class PaginaFps : Pagina
    {
        public override string Id { get { return "fps"; } }
        public override string Nome { get { return "Medir FPS"; } }
        public override string Icone { get { return Icones.Velocidade; } }
        public override string Grupo { get { return "Jogar"; } }

        public bool MostrarResultado;
        public System.Collections.Generic.List<ItemPartida> Exemplos;      // so no modo --capturas

        ContentControl lugarResultado, lugarMedir, lugarPartidas, lugarMedicoes;
        DispatcherTimer relogio;
        string ultimoEstado;

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("Medir FPS",
                "FPS médio e 1% low de qualquer jogo, pelo mesmo método do PresentMon: o Windows conta os quadros. Junto vão os sensores e o que os outros programas faziam em cada engasgo.", null));
            lugarResultado = new ContentControl(); lugarResultado.Focusable = false;
            raiz.Children.Add(lugarResultado);
            lugarMedir = new ContentControl(); lugarMedir.Focusable = false;
            raiz.Children.Add(lugarMedir);

            var como = U.Faixa("neutro", Icones.Info, "Em quais jogos funciona",
                "Jogos em DirectX 9, 10, 11 e 12, que são quase todos. Jogos em Vulkan ou OpenGL não aparecem. Menus entram na conta; alt-tab, tela minimizada e carregamentos não.", null);
            como.Margin = new Thickness(0, 16, 0, 0);
            raiz.Children.Add(como);
            var anticheat = U.Faixa("neutro", Icones.Escudo, "E o anti-cheat?",
                "O medidor não injeta nada no jogo, não lê a memória dele e não instala driver: só recebe os avisos que o próprio Windows emite a cada quadro. Não encontramos posição oficial do Vanguard nem do FACEIT sobre medidores desse tipo. Na dúvida, não meça nesses jogos.", null);
            anticheat.Margin = new Thickness(0, 12, 0, 0);
            raiz.Children.Add(anticheat);

            raiz.Children.Add(U.Secao("Partidas", "Com gráfico do tempo de quadro, sensores, quem limita o FPS e o detetive de engasgos. Ficam guardadas as últimas " + Partida.Maximo + "."));
            lugarPartidas = new ContentControl(); lugarPartidas.Focusable = false;
            lugarPartidas.Content = U.Cartao(U.Carregando("Lendo as partidas..."));
            raiz.Children.Add(lugarPartidas);

            raiz.Children.Add(U.Secao("Medições de todos os jogos", "As do modo jogo do CS2 e do Valorant também aparecem aqui."));
            lugarMedicoes = new ContentControl(); lugarMedicoes.Focusable = false;
            lugarMedicoes.Content = U.Cartao(U.Carregando("Lendo as medições..."));
            raiz.Children.Add(lugarMedicoes);

            MostraEstado(MedirQualquer.Atual());
            relogio = new DispatcherTimer();
            relogio.Interval = TimeSpan.FromSeconds(3);
            relogio.Tick += async (s, e) =>
            {
                if (P.Atual != this) { relogio.Stop(); return; }
                EstadoMedicao est = await Task.Run(() => MedirQualquer.Atual());
                string agora = est == null ? null : est.Estado + est.Jogo;
                if (agora == ultimoEstado) return;
                bool terminou = ultimoEstado != null && est == null;
                MostraEstado(est);
                if (terminou) await Task.WhenAll(PartidasUi.Carrega(lugarPartidas, null), MedicoesUi.Carrega(lugarMedicoes, lugarResultado, null, true, TextoVazio));
            };
            relogio.Start();
            Pronta = Task.WhenAll(PartidasUi.Carrega(lugarPartidas, Exemplos), MedicoesUi.Carrega(lugarMedicoes, lugarResultado, null, MostrarResultado, TextoVazio));
            return raiz;
        }

        const string TextoVazio = "Clique em \"Começar\" e abra um jogo. O resultado aparece aqui quando ele fechar.";

        void MostraEstado(EstadoMedicao est)
        {
            ultimoEstado = est == null ? null : est.Estado + est.Jogo;
            var pilha = new StackPanel();
            if (est == null)
            {
                pilha.Children.Add(U.Texto("Medir o próximo jogo", "TxtCartaoTitulo"));
                pilha.Children.Add(U.M(U.Texto("Clique em Começar e abra o jogo. O Sato_fps espera até 20 minutos por um jogo na tela e mede até ele fechar. Jogue pelo menos 30 segundos.", "TxtDescricao"), 0, 4, 0, 12));
                var cfg = Config.Atual;
                var nota = new TextBox();
                nota.Style = U.Estilo("Campo");
                nota.Text = cfg.Nota ?? "";
                nota.MaxLength = 60; nota.Width = 280;
                nota.HorizontalAlignment = HorizontalAlignment.Left;
                nota.IsEnabled = !P.SoLeitura;
                AutomationProperties.SetName(nota, "Nota da medição");
                nota.LostFocus += (s, e) => { cfg.Nota = nota.Text.Trim(); Config.Salva(); };
                pilha.Children.Add(U.Pilha(U.Texto("Nota da medição (ex.: sem overclock, Discord fechado)", "TxtLegenda"), U.M(nota, 0, 6, 0, 16)));
                var comecar = U.Botao("Começar", "BtnPrimario", Icones.Velocidade, Comecar);
                comecar.HorizontalAlignment = HorizontalAlignment.Left;
                if (P.SoLeitura) { comecar.IsEnabled = false; comecar.ToolTip = "Abra o Sato_fps como administrador para medir."; }
                pilha.Children.Add(comecar);
            }
            else
            {
                bool medindo = est.Estado == "medindo";
                var linha = U.Linha(new Girando(24), U.M(U.Texto(medindo ? "Medindo: " + est.Jogo : "Esperando um jogo abrir...", "TxtCartaoTitulo"), 12, 0, 0, 0));
                ((FrameworkElement)linha.Children[1]).VerticalAlignment = VerticalAlignment.Center;
                pilha.Children.Add(linha);
                pilha.Children.Add(U.M(U.Texto(medindo
                    ? "O resultado aparece aqui quando o jogo fechar. Pode fechar esta janela: ela abre sozinha no fim."
                    : "Abra o jogo e deixe ele na frente. Navegador, launcher e vídeo não contam.", "TxtDescricao"), 0, 8, 0, 16));
                var parar = U.Botao(medindo ? "Parar e guardar" : "Cancelar", "BtnSecundario", Icones.Parar, () =>
                {
                    MedirQualquer.Para();
                    P.Avisa(medindo ? "Parando a medição..." : "Cancelando...", "violeta");
                });
                parar.HorizontalAlignment = HorizontalAlignment.Left;
                parar.IsEnabled = !P.SoLeitura;
                pilha.Children.Add(parar);
            }
            lugarMedir.Content = U.Cartao(pilha);
        }

        async void Comecar()
        {
            Resultado r = await P.Executa("Ligando o medidor...", () => MedirQualquer.Comeca());
            if (!r.Ok) { P.Mostra(r); return; }
            P.Avisa("Medidor ligado. Pode abrir o jogo.", "verde");
            MostraEstado(MedirQualquer.Atual());
        }
    }
}

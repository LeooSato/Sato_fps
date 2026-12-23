using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    public class PaginaDiscord : Pagina
    {
        public override string Id { get { return "discord"; } }
        public override string Nome { get { return "Discord"; } }
        public override string Icone { get { return Icones.Fone; } }
        public override string Grupo { get { return "Otimizar"; } }

        ContentControl lugarEstado, lugarAjustes;

        class Leitura
        {
            public DiscordInfo Info;
            public bool Rodando;
            public long Memoria;
            public bool? AbreComWindows;
            public Ajuste Ajuste;
            public Situacao Estado;
        }

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("Discord", "Aceleração por hardware, sobreposição no jogo e prioridade durante o modo jogo.", null));
            lugarEstado = new ContentControl(); lugarEstado.Focusable = false;
            lugarEstado.Content = U.Cartao(U.Carregando("Lendo o Discord..."));
            raiz.Children.Add(lugarEstado);
            raiz.Children.Add(U.Secao("Ajustes", "Cada um diz o que esperar. A aceleração dá para desfazer aqui ou em Restaurar."));
            lugarAjustes = new ContentControl(); lugarAjustes.Focusable = false;
            raiz.Children.Add(lugarAjustes);
            Pronta = Carrega();
            return raiz;
        }

        async Task Carrega()
        {
            Leitura l;
            try
            {
                l = await Task.Run(() =>
                {
                    var x = new Leitura();
                    x.Info = Discord.Acha();
                    x.Rodando = Discord.Rodando();
                    x.Memoria = x.Rodando ? Discord.MemoriaMB() : 0;
                    try
                    {
                        ItemInicio i = Inicializacao.Lista().FirstOrDefault(z => z.Nome.Equals("Discord", StringComparison.OrdinalIgnoreCase));
                        x.AbreComWindows = i == null ? false : i.Ligado;
                    }
                    catch { }
                    x.Ajuste = Discord.AjusteAceleracao();
                    x.Estado = x.Ajuste.Le();
                    return x;
                });
            }
            catch (Exception e)
            {
                lugarEstado.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler o Discord", Sistema.Explica(e)));
                return;
            }
            if (!l.Info.Instalado)
            {
                lugarEstado.Content = U.Cartao(U.Vazio(Icones.Fone, "Discord não encontrado", "Não achei o Discord instalado nesta conta do Windows."));
                lugarAjustes.Content = null;
                return;
            }

            var dados = new GradeResponsiva();
            dados.LarguraMinima = 150; dados.MaxColunas = 4; dados.Espaco = 12;
            dados.Children.Add(U.Dado("Versão", l.Info.Versao ?? "?", null));
            dados.Children.Add(U.Dado("Agora", l.Rodando ? "Aberto" : "Fechado", l.Rodando ? l.Memoria + " MB de memória" : null));
            dados.Children.Add(U.Dado("Abre com o Windows", l.AbreComWindows == null ? "?" : l.AbreComWindows.Value ? "Sim" : "Não", null));
            dados.Children.Add(U.Dado("Aceleração por hardware", l.Estado.Estado == Estado.Ativo || l.Estado.Estado == Estado.JaEstava ? "Desligada" : "Ligada", null));
            var pilha = U.Pilha(dados);
            if (l.AbreComWindows == true)
            {
                var ver = U.Botao("Ver apps que abrem com o Windows", "BtnFantasma", Icones.Ligar, () => P.Vai("inicializacao"));
                ver.HorizontalAlignment = HorizontalAlignment.Left;
                ver.Margin = new Thickness(-10, 12, 0, 0);
                pilha.Children.Add(ver);
            }
            lugarEstado.Content = U.Cartao(pilha);

            var grade = new GradeResponsiva();
            grade.LarguraMinima = 300; grade.MaxColunas = 3;
            grade.Children.Add(CartaoAjuste.Novo(P, l.Ajuste, l.Estado, "Aplicar ajuste", null));
            grade.Children.Add(CartaoSobreposicao());
            grade.Children.Add(CartaoPrioridade());
            lugarAjustes.Content = grade;
        }

        // Mesmo arranjo dos selos dos cartoes de ajuste (cada selo com a sua margem)
        static WrapPanel Selos(double acima, params Border[] selos)
        {
            var w = new WrapPanel();
            w.Margin = new Thickness(0, acima, 0, 0);
            foreach (Border b in selos) w.Children.Add(b);
            return w;
        }

        // A sobreposicao fica num formato do proprio Discord: so explica onde desligar
        static FrameworkElement CartaoSobreposicao()
        {
            var p = new StackPanel();
            var topo = U.Linha(U.BlocoIcone(Icones.Janela, "violeta", 40), U.M(U.Texto("Sobreposição do Discord no jogo", "TxtCartaoTitulo"), 14, 0, 0, 0));
            ((FrameworkElement)topo.Children[1]).VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(topo);
            p.Children.Add(U.M(U.Texto("Desenha o Discord por cima do jogo. Às vezes causa engasgo ou atrapalha a captura de tela.", "TxtDescricao"), 0, 12, 0, 0));
            p.Children.Add(Selos(12, U.SeloEfeito("Mais FPS"), U.SeloProva("Efeito pequeno")));
            var como = U.Faixa("neutro", Icones.Info, "Como desligar",
                "No Discord: Configurações do usuário > Sobreposição do jogo > desligue a sobreposição. Fica salvo no próprio Discord, por isso o Sato_fps não muda sozinho.", null);
            como.Margin = new Thickness(0, 14, 0, 0);
            p.Children.Add(como);
            return U.Cartao(p);
        }

        FrameworkElement CartaoPrioridade()
        {
            var cfg = Config.Atual;
            var p = new StackPanel();
            var topo = U.Linha(U.BlocoIcone(Icones.Velocidade, "violeta", 40), U.M(U.Texto("Prioridade no modo jogo", "TxtCartaoTitulo"), 14, 0, 0, 0));
            ((FrameworkElement)topo.Children[1]).VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(topo);
            p.Children.Add(U.M(U.Texto("No modo jogo do CS2 e do Valorant, o Discord continua aberto para a voz, mas o jogo passa na frente na fila do processador. Volta ao normal quando o jogo fecha.", "TxtDescricao"), 0, 12, 0, 8));
            CheckBox cb;
            p.Children.Add(ModoJogoUi.Opcao(P, "Discord e TeamSpeak abaixo do jogo", "Vale para o modo jogo de todos os jogos.", cfg.VozBaixa, v => cfg.VozBaixa = v, out cb));
            p.Children.Add(Selos(8, U.SeloEfeito("Menos atraso"), U.SeloProva("Efeito pequeno")));
            return U.Cartao(p);
        }
    }
}

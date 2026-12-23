using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    // Os jogos deste PC: jogar no hard, atalho na area de trabalho e o painel do CS2, do Valorant e do LoL
    public class PaginaJogos : Pagina
    {
        public override string Id { get { return "jogos"; } }
        public override string Nome { get { return "Jogos"; } }
        public override string Icone { get { return Icones.Jogo; } }
        public override string Grupo { get { return "Jogar"; } }

        ContentControl lugar;

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            var de_novo = U.Botao("Procurar de novo", "BtnSecundario", Icones.Restaurar, () => { var ignora = Carrega(true); });
            raiz.Children.Add(U.Cabecalho("Jogos", "\"Jogar no hard\" fecha todos os programas e abre só o jogo. O atalho faz o mesmo direto da área de trabalho.", de_novo));
            lugar = new ContentControl(); lugar.Focusable = false;
            raiz.Children.Add(lugar);
            var nota = U.Faixa("neutro", Icones.Info, "Falta algum jogo?",
                "Aparecem os da Steam, Riot, Epic, EA, GOG e Xbox. Para os outros, abra o jogo e use o botão Modo hard da página Início.", null);
            nota.Margin = new Thickness(0, 16, 0, 0);
            raiz.Children.Add(nota);
            Pronta = Carrega(false);
            return raiz;
        }

        class DadosJogo { public JogoInstalado J; public string Fps; public bool Atalho; }

        async Task Carrega(bool deNovo)
        {
            lugar.Content = U.Cartao(U.Carregando("Procurando os jogos deste PC..."));
            List<DadosJogo> l;
            try
            {
                l = await Task.Run(() =>
                {
                    var medidos = Medicao.Historico(500);
                    return Biblioteca.Lista(deNovo).Select(j =>
                    {
                        ImagemJogo.Le(j.Icone);
                        var d = new DadosJogo();
                        d.J = j; d.Fps = UltimoFps(j, medidos);
                        d.Atalho = File.Exists(Path.Combine(AreaDeTrabalho, Biblioteca.NomeAtalho(j)));
                        return d;
                    }).ToList();
                });
            }
            catch (Exception e) { lugar.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para procurar os jogos", Sistema.Explica(e))); return; }
            if (l.Count == 0)
            {
                lugar.Content = U.Cartao(U.Vazio(Icones.Jogo, "Nenhum jogo encontrado", "Não achei jogos da Steam, Riot, Epic, EA, GOG ou Xbox neste PC."));
                return;
            }
            var grade = new GradeResponsiva();
            grade.LarguraMinima = 370; grade.MaxColunas = 3;
            foreach (DadosJogo d in l) grade.Children.Add(Cartao(d));
            lugar.Content = grade;
        }

        static string AreaDeTrabalho { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }

        static string UltimoFps(JogoInstalado j, List<LinhaMedicao> medidos)
        {
            if (j.Painel == "lol")
            {
                PartidaLol p = Lol.Partidas(Lol.Acha()).LastOrDefault();
                return p == null ? null : Math.Round(p.Fps) + " FPS em " + p.Quando.ToString("dd/MM");
            }
            Jogo proprio = Jogo.Busca(j.Painel);
            LinhaMedicao m = medidos.FirstOrDefault(x => string.Equals(x.Jogo, j.Nome, StringComparison.OrdinalIgnoreCase) || (proprio != null && x.Jogo == proprio.Nome));
            return m == null ? null : m.FpsMedio + " FPS em " + m.Data.Substring(0, Math.Min(5, m.Data.Length));
        }

        FrameworkElement Cartao(DadosJogo d)
        {
            JogoInstalado j = d.J;
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topo.Children.Add(ImagemJogo.Quadro(j.Icone, 44));
            var textos = U.Pilha(U.Texto(j.Nome, "TxtCartaoTitulo"), U.M(U.Texto(j.Launcher + (d.Fps == null ? "" : " · último: " + d.Fps), "TxtDescricao"), 0, 2, 0, 0));
            textos.Margin = new Thickness(14, 0, 0, 0); textos.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(textos, 1);
            topo.Children.Add(textos);
            topo.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(topo);

            var jogar = U.Botao("Jogar no hard", "BtnSecundario", Icones.Raio, () => ModoHardUi.Joga(P, j));
            AutomationProperties.SetName(jogar, "Jogar " + j.Nome + " no hard");
            ToolTipService.SetShowOnDisabled(jogar, true);
            if (P.SoLeitura) { jogar.IsEnabled = false; jogar.ToolTip = "Abra o Sato_fps como administrador para usar o modo hard."; }
            else if (!j.DaParaAbrir) { jogar.IsEnabled = false; jogar.ToolTip = "Não achei como abrir este jogo."; }
            Button atalho = null;
            atalho = U.Botao(d.Atalho ? "Atalho" : "Criar atalho", "BtnFantasma", d.Atalho ? Icones.Ok : Icones.Atalho, () => Atalho(j, atalho));
            atalho.ToolTip = "Põe \"" + Path.GetFileNameWithoutExtension(Biblioteca.NomeAtalho(j)) + "\" na área de trabalho. O Windows pede a confirmação de administrador ao abrir.";
            AutomationProperties.SetName(atalho, "Criar atalho de " + j.Nome + " no hard na área de trabalho");
            var botoes = new WrapPanel();
            botoes.Margin = new Thickness(0, 16, 0, 0);
            jogar.Margin = new Thickness(0, 0, 4, 8); atalho.Margin = new Thickness(0, 0, 0, 8);
            atalho.Padding = new Thickness(12, 0, 12, 0);
            botoes.Children.Add(jogar); botoes.Children.Add(atalho);
            if (j.Painel != null && P.Paginas.Any(x => x.Id == j.Painel))
            {
                var painel = U.Botao("Painel", "BtnFantasma", Icones.Grafico, () => P.Vai(j.Painel));
                AutomationProperties.SetName(painel, "Abrir o painel de " + j.Nome);
                painel.Margin = new Thickness(0, 0, 0, 8); painel.Padding = new Thickness(12, 0, 12, 0);
                botoes.Children.Add(painel);
            }
            Grid.SetRow(botoes, 1);
            g.Children.Add(botoes);
            var c = U.Cartao(g);
            c.Padding = new Thickness(20, 20, 20, 12);
            return c;
        }

        void Atalho(JogoInstalado j, Button b)
        {
            try
            {
                Biblioteca.CriaAtalho(j, Process.GetCurrentProcess().MainModule.FileName, AreaDeTrabalho);
                U.DefineConteudo(b, "Atalho", Icones.Ok);
                P.Avisa("\"" + Path.GetFileNameWithoutExtension(Biblioteca.NomeAtalho(j)) + "\" está na área de trabalho.", "verde");
            }
            catch (Exception e) { P.Mostra(Resultado.Falha("O atalho não foi criado: " + Sistema.Explica(e))); }
        }
    }
}

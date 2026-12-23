using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    // Cartao de um ajuste: estado, selos, o que esperar e o botao Aplicar/Desfazer
    public static class CartaoAjuste
    {
        public static Border Novo(Principal p, Ajuste a, Situacao s, string textoAplicar, Action depois)
        {
            var cartao = new Border();
            cartao.Style = U.Estilo("EstiloCartao");
            AutomationProperties.SetName(cartao, a.Titulo);
            Preenche(cartao, p, a, s, textoAplicar, depois);
            return cartao;
        }

        static async Task Rele(Border cartao, Principal p, Ajuste a, string textoAplicar, Action depois)
        {
            bool tinhaFoco = cartao.IsKeyboardFocusWithin;
            Situacao s = await Task.Run(() => a.Le());
            Button principal = Preenche(cartao, p, a, s, textoAplicar, depois);
            if (tinhaFoco)
            {
                if (principal != null) principal.Focus();
                else cartao.Focus();
            }
            if (depois != null) depois();
        }

        static Button Preenche(Border cartao, Principal p, Ajuste a, Situacao s, string textoAplicar, Action depois)
        {
            bool naoSe = s.Estado == Estado.NaoSeAplica;
            cartao.BorderBrush = s.Estado == Estado.Ativo ? U.Cor("BordaForte") : U.Cor("Borda");
            var dock = new DockPanel();

            // topo
            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.Children.Add(U.BlocoIcone(a.Icone, naoSe ? "neutro" : "violeta", 40));
            var titulo = U.Texto(a.Titulo, "TxtCartaoTitulo");
            titulo.VerticalAlignment = VerticalAlignment.Center;
            titulo.Margin = new Thickness(14, 0, 12, 0);
            Grid.SetColumn(titulo, 1);
            topo.Children.Add(titulo);
            Border estado = U.SeloEstado(s);
            estado.Margin = new Thickness(0);
            estado.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(estado, 2);
            topo.Children.Add(estado);
            DockPanel.SetDock(topo, Dock.Top);
            dock.Children.Add(topo);

            // acoes
            var acoes = new Grid();
            acoes.Margin = new Thickness(0, 16, 0, 0);
            acoes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            acoes.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var botoes = new WrapPanel();
            botoes.VerticalAlignment = VerticalAlignment.Center;
            Button principal = null;
            string semAdmin = p.SoLeitura ? "Abra o Sato_fps como administrador para mudar." : null;
            if (s.Estado == Estado.Disponivel)
            {
                var aplicar = U.Botao(s.TemBackup ? "Aplicar de novo" : textoAplicar, "BtnPrimario", null, null);
                principal = aplicar;
                aplicar.Click += async (o, e) =>
                {
                    aplicar.IsEnabled = false;
                    await p.Aplica(a);
                    await Rele(cartao, p, a, textoAplicar, depois);
                };
                botoes.Children.Add(aplicar);
            }
            if (s.TemBackup)
            {
                var desfazer = U.Botao("Desfazer", "BtnSecundario", Icones.Desfazer, null);
                desfazer.Click += async (o, e) =>
                {
                    desfazer.IsEnabled = false;
                    await p.Desfaz(a);
                    await Rele(cartao, p, a, textoAplicar, depois);
                };
                if (principal != null) desfazer.Margin = new Thickness(8, 0, 0, 0);
                else principal = desfazer;
                botoes.Children.Add(desfazer);
            }
            foreach (Button b in botoes.Children)
            {
                b.IsEnabled = semAdmin == null;
                if (semAdmin != null) b.ToolTip = semAdmin;
            }
            if (botoes.Children.Count == 0)
            {
                string txt = s.Estado == Estado.JaEstava ? "Nada a fazer: já está assim." : "Não se aplica: " + s.Motivo + ".";
                var lbl = new DockPanel();      // o texto quebra na largura que sobra, sem cortar
                lbl.Children.Add(U.Icone(s.Estado == Estado.JaEstava ? Icones.Ok : Icones.Info, 13, U.Cor(s.Estado == Estado.JaEstava ? "SeloVerde" : "TextoSec")));
                lbl.Children.Add(U.M(U.Texto(txt, "TxtDescricao"), 8, 0, 8, 0));
                botoes.Children.Add(lbl);
            }
            acoes.Children.Add(botoes);

            var detalhes = new StackPanel();
            detalhes.Visibility = Visibility.Collapsed;
            detalhes.Margin = new Thickness(0, 12, 0, 0);
            var ver = U.Botao("Detalhes", "BtnFantasma", "\uE70D", null);
            ver.MinHeight = 36; ver.Padding = new Thickness(10, 6, 10, 6);
            ver.VerticalAlignment = VerticalAlignment.Bottom;
            AutomationProperties.SetName(ver, "O que este ajuste muda");
            ver.ToolTip = "O que este ajuste muda no Windows";
            ver.Click += (o, e) =>
            {
                bool abrir = detalhes.Visibility != Visibility.Visible;
                if (abrir && detalhes.Children.Count == 0) MontaDetalhes(detalhes, a);
                detalhes.Visibility = abrir ? Visibility.Visible : Visibility.Collapsed;
                U.DefineConteudo(ver, abrir ? "Fechar" : "Detalhes", abrir ? "\uE70E" : "\uE70D");
            };
            Grid.SetColumn(ver, 1);
            acoes.Children.Add(ver);
            DockPanel.SetDock(acoes, Dock.Bottom);
            dock.Children.Add(acoes);

            // corpo
            var corpo = new StackPanel();
            corpo.Margin = new Thickness(0, 12, 0, 0);
            if (!string.IsNullOrEmpty(a.Descricao)) corpo.Children.Add(U.Texto(a.Descricao, "TxtDescricao"));
            var selos = new WrapPanel();
            selos.Margin = new Thickness(0, 12, 0, 0);
            foreach (string ef in a.Efeitos ?? new string[0]) selos.Children.Add(U.SeloEfeito(ef));
            if (a.Prova != null) selos.Children.Add(U.SeloProva(a.Prova));
            Experimento testado = Laboratorio.UltimoDe(a.Id);
            if (testado != null) selos.Children.Add(PaginaLaboratorio.SeloTestado(testado));
            if (s.Reiniciar) selos.Children.Add(U.Selo("Reinicie o PC", "ambar", Icones.Restaurar));
            else if (a.PedeReinicio && s.Estado == Estado.Disponivel) selos.Children.Add(U.Selo("Pede reiniciar", "neutro", Icones.Restaurar));
            if (selos.Children.Count > 0) corpo.Children.Add(selos);
            if (!string.IsNullOrEmpty(a.Nota))
            {
                var nota = new Grid();
                nota.Margin = new Thickness(0, 4, 0, 0);
                nota.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                nota.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var ico = U.Icone(Icones.Info, 12, U.Cor("TextoSec"));
                ico.VerticalAlignment = VerticalAlignment.Top; ico.Margin = new Thickness(0, 3, 8, 0);
                nota.Children.Add(ico);
                var t = U.Texto(a.Nota, "TxtDescricao"); t.FontSize = 12; t.LineHeight = 17;
                Grid.SetColumn(t, 1);
                nota.Children.Add(t);
                corpo.Children.Add(nota);
            }
            corpo.Children.Add(detalhes);
            dock.Children.Add(corpo);
            cartao.Child = dock;
            return principal;
        }

        static void MontaDetalhes(StackPanel detalhes, Ajuste a)
        {
            var caixa = new Border();
            caixa.Background = U.Cor("Fundo"); caixa.CornerRadius = new CornerRadius(8); caixa.Padding = new Thickness(12, 10, 12, 10);
            var lista = new StackPanel();
            try
            {
                List<Op> ops = a.Ops();
                foreach (Op op in ops)
                {
                    var t = U.Texto("• " + op.Descricao, "TxtDescricao");
                    t.FontSize = 12; t.LineHeight = 18;
                    t.FontFamily = new FontFamily("Cascadia Mono, Consolas");
                    lista.Children.Add(t);
                }
                if (ops.Count == 0) lista.Children.Add(U.Texto("Nada a mudar neste PC.", "TxtDescricao"));
            }
            catch (Exception e) { lista.Children.Add(U.Texto("Não deu para listar: " + Sistema.Explica(e), "TxtDescricao")); }
            caixa.Child = lista;
            detalhes.Children.Add(caixa);
        }
    }

    public class PaginaAjustes : Pagina
    {
        public override string Id { get { return "ajustes"; } }
        public override string Nome { get { return "Ajustes do Windows"; } }
        public override string Icone { get { return Icones.Ajustes; } }
        public override string Grupo { get { return "Otimizar"; } }

        // Os cartoes de uma aba. As duas ficam montadas, porque a busca olha as duas
        class Parte
        {
            public string Aba, Nome;
            public List<Ajuste> Lista;
            public List<Situacao> Estados;      // null = ainda lendo
            public GradeResponsiva Grade = new GradeResponsiva();
            public TextBlock Titulo;
        }

        public string Aba = Catalogo.Recomendados;
        public string Procura = "";             // o que esta no campo de busca
        public bool SoFaltam;                   // so os que servem e ainda nao estao ativos
        List<Parte> partes;
        Dictionary<string, RadioButton> abas;
        ContentControl vazio;
        FrameworkElement carregando, faixaPopulares;
        TextBlock resumo;
        TextBox campo;
        Button todos;

        bool Buscando { get { return Procura.Trim().Length > 0; } }
        static bool Ligado(Situacao s) { return s.Estado == Estado.Ativo || s.Estado == Estado.JaEstava; }

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            raiz.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && campo.Text.Length > 0) { e.Handled = true; LimpaBusca(); } };
            todos = U.Botao("Aplicar recomendados", "BtnPrimario", Icones.Raio, AplicarTodos);
            todos.Visibility = Aba == Catalogo.Recomendados ? Visibility.Visible : Visibility.Collapsed;
            todos.IsEnabled = false;
            if (P.SoLeitura) todos.ToolTip = "Abra o Sato_fps como administrador para mudar.";
            raiz.Children.Add(U.Cabecalho("Ajustes do Windows",
                "Cada ajuste diz o que esperar e pode ser desfeito a qualquer momento, aqui ou em Restaurar.", todos));

            // abas e busca
            abas = new Dictionary<string, RadioButton>();
            var caixaAbas = new Border();
            caixaAbas.Background = U.Cor("Cartao"); caixaAbas.BorderBrush = U.Cor("Borda"); caixaAbas.BorderThickness = new Thickness(1);
            caixaAbas.CornerRadius = new CornerRadius(12); caixaAbas.Padding = new Thickness(4);
            caixaAbas.HorizontalAlignment = HorizontalAlignment.Left;
            caixaAbas.Child = U.Linha(NovaAba("Recomendados", Catalogo.Recomendados), NovaAba("Populares", Catalogo.Populares));
            var busca = CampoBusca();
            Grid.SetColumn(busca, 2);
            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = 356 });
            topo.Children.Add(caixaAbas);
            topo.Children.Add(busca);
            raiz.Children.Add(topo);

            // resumo, filtro e perfil
            resumo = U.Texto("", "TxtDescricao");
            resumo.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetLiveSetting(resumo, AutomationLiveSetting.Polite);
            var faltam = new CheckBox();
            faltam.Style = U.Estilo("Marcar");
            faltam.Content = U.Texto("Só os que faltam", "TxtDescricao");
            faltam.ToolTip = "Mostra só os que servem para este PC e ainda não estão ativos.";
            faltam.Margin = new Thickness(0, 0, 12, 0);
            AutomationProperties.SetName(faltam, "Só os que faltam");
            faltam.IsChecked = SoFaltam;
            faltam.Click += (s, e) => { SoFaltam = faltam.IsChecked == true; Filtra(); };
            var importar = U.Botao("Importar perfil", "BtnFantasma", Icones.Importar, Importar);
            importar.ToolTip = "Abre a lista de ajustes de um amigo e mostra o que mudaria neste PC antes de aplicar.";
            var exportar = U.Botao("Exportar perfil", "BtnFantasma", Icones.Exportar, Exportar);
            exportar.ToolTip = "Salva num arquivo a lista dos ajustes ativos neste PC, para um amigo aplicar igual.";
            foreach (Button b in new[] { importar, exportar }) { b.MinHeight = 36; b.Padding = new Thickness(10, 6, 10, 6); }
            var acoes = U.Linha(faltam, importar, exportar);
            Grid.SetColumn(acoes, 1);
            var linha = new Grid();
            linha.Margin = new Thickness(0, 12, 0, 16);
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            linha.Children.Add(resumo);
            linha.Children.Add(acoes);
            raiz.Children.Add(linha);

            faixaPopulares = U.Faixa("ambar", Icones.Aviso, "Ajustes populares da internet",
                "Aparecem em vídeos e otimizadores, mas a maioria não tem ganho medido. Cada cartão diz o que esperar. Na dúvida, teste um por vez no Laboratório.", U.Botao("Abrir o Laboratório", "BtnSecundario", Icones.Lab, () => P.Vai("laboratorio")));
            faixaPopulares.Margin = new Thickness(0, 0, 0, 20);
            raiz.Children.Add(faixaPopulares);

            partes = new List<Parte>();
            foreach (string[] a in new[] { new[] { Catalogo.Recomendados, "Recomendados" }, new[] { Catalogo.Populares, "Populares" } })
            {
                var parte = new Parte();
                parte.Aba = a[0]; parte.Nome = a[1]; parte.Lista = Catalogo.Secao(a[0]);
                parte.Titulo = U.Texto(a[1], "TxtSecao");
                parte.Titulo.SetValue(AutomationProperties.HeadingLevelProperty, AutomationHeadingLevel.Level2);
                parte.Titulo.Margin = new Thickness(0, 0, 0, 12);
                parte.Grade.LarguraMinima = 340; parte.Grade.MaxColunas = 3;
                parte.Grade.Margin = new Thickness(0, 0, 0, 24);
                raiz.Children.Add(parte.Titulo);
                raiz.Children.Add(parte.Grade);
                partes.Add(parte);
            }
            vazio = new ContentControl();
            vazio.Focusable = false;
            raiz.Children.Add(vazio);
            carregando = U.Carregando("Lendo o estado do Windows...");
            raiz.Children.Add(carregando);
            Filtra();
            Pronta = Carrega();
            return raiz;
        }

        RadioButton NovaAba(string texto, string aba)
        {
            var rb = new RadioButton();
            rb.Style = U.Estilo("Aba");
            rb.GroupName = "aba-ajustes";
            rb.Content = texto + " (" + Catalogo.Secao(aba).Count + ")";
            // na busca nenhuma aba fica acesa (o resultado vem das duas); clicar numa sai da busca
            rb.Checked += (s, e) => { if (Aba == aba && !Buscando) return; Aba = aba; Procura = ""; P.Vai(Id); };
            abas[aba] = rb;
            return rb;
        }

        FrameworkElement CampoBusca()
        {
            campo = new TextBox();
            campo.Style = U.Estilo("Campo");
            campo.Padding = new Thickness(19, 4, 20, 4);       // o modelo do Campo conta o recheio duas vezes
            campo.MaxLength = 60;
            campo.Text = Procura;
            AutomationProperties.SetName(campo, "Procurar ajuste");
            var lupa = U.M(U.Icone(Icones.Busca, 14, U.Cor("TextoSec")), 14, 0, 0, 0);
            lupa.HorizontalAlignment = HorizontalAlignment.Left; lupa.VerticalAlignment = VerticalAlignment.Center; lupa.IsHitTestVisible = false;
            var dica = U.M(U.Texto("Procurar ajuste", "TxtCorpo"), 40, 0, 0, 0);
            dica.Foreground = U.Cor("TextoSec"); dica.VerticalAlignment = VerticalAlignment.Center; dica.IsHitTestVisible = false;
            var limpar = U.Botao("", "BtnFantasma", null, LimpaBusca);
            limpar.Content = U.Icone(Icones.Fechar, 11, null);
            limpar.MinHeight = 30; limpar.Width = 30; limpar.Padding = new Thickness(0); limpar.Margin = new Thickness(0, 0, 5, 0);
            limpar.HorizontalAlignment = HorizontalAlignment.Right; limpar.VerticalAlignment = VerticalAlignment.Center;
            limpar.ToolTip = "Limpar (Esc)";
            AutomationProperties.SetName(limpar, "Limpar a busca");
            Action mostra = () =>
            {
                dica.Visibility = campo.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                limpar.Visibility = campo.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            };
            mostra();
            campo.TextChanged += (s, e) => { mostra(); Procura = campo.Text; Filtra(); };
            var g = new Grid();
            g.Margin = new Thickness(16, 0, 0, 0);
            g.Children.Add(campo); g.Children.Add(lupa); g.Children.Add(dica); g.Children.Add(limpar);
            return g;
        }

        void LimpaBusca() { campo.Text = ""; campo.Focus(); }

        async Task Carrega()
        {
            // a aba aberta primeiro; a outra logo depois, para a busca, sem segurar a tela
            foreach (Parte parte in partes.OrderBy(x => x.Aba != Aba).ToList())
            {
                Parte pt = parte;
                List<Situacao> estados = await Task.Run(() => pt.Lista.Select(a => a.Le()).ToList());
                for (int i = 0; i < pt.Lista.Count; i++)
                    pt.Grade.Children.Add(CartaoAjuste.Novo(P, pt.Lista[i], estados[i], "Aplicar ajuste", () => { var ignora = Atualiza(pt); }));
                pt.Estados = estados;
                Filtra();
            }
        }

        // Depois de aplicar ou desfazer: so os numeros. O cartao fica na tela mesmo com o filtro ligado.
        async Task Atualiza(Parte parte)
        {
            parte.Estados = await Task.Run(() => parte.Lista.Select(a => a.Le()).ToList());
            MostraResumo();
        }

        void Filtra()
        {
            foreach (var kv in abas) kv.Value.IsChecked = !Buscando && kv.Key == Aba;
            faixaPopulares.Visibility = !Buscando && Aba == Catalogo.Populares ? Visibility.Visible : Visibility.Collapsed;
            int achados = 0;
            bool lendo = false;
            foreach (Parte parte in partes)
            {
                int daqui = 0;
                bool entra = Buscando || parte.Aba == Aba;
                if (entra && parte.Estados == null) lendo = true;
                if (entra && parte.Estados != null)
                    for (int i = 0; i < parte.Lista.Count; i++)
                    {
                        bool ve = Catalogo.Combina(parte.Lista[i], Procura) && (!SoFaltam || parte.Estados[i].Estado == Estado.Disponivel);
                        parte.Grade.Children[i].Visibility = ve ? Visibility.Visible : Visibility.Collapsed;
                        if (ve) daqui++;
                    }
                parte.Grade.Visibility = daqui > 0 ? Visibility.Visible : Visibility.Collapsed;
                parte.Titulo.Visibility = Buscando && daqui > 0 ? Visibility.Visible : Visibility.Collapsed;
                achados += daqui;
            }
            carregando.Visibility = lendo ? Visibility.Visible : Visibility.Collapsed;
            vazio.Content = lendo || achados > 0 ? null : Nada();
            MostraResumo();
        }

        FrameworkElement Nada()
        {
            string procura = Procura.Trim();
            if (procura.Length == 0)
                return U.Cartao(U.Vazio(Icones.Ok, "Nada faltando aqui", "Tudo o que serve para este PC nesta aba já está ativo."));
            var p = (StackPanel)U.Vazio(Icones.Busca, "Nenhum ajuste com \"" + (procura.Length > 30 ? procura.Substring(0, 30) + "..." : procura) + "\"",
                (SoFaltam ? "Você está vendo só os que faltam: desmarque o filtro ou tente" : "Tente") + " uma palavra mais simples, como mouse, energia, rede ou tela.");
            var limpar = U.Botao("Limpar a busca", "BtnSecundario", null, LimpaBusca);
            limpar.HorizontalAlignment = HorizontalAlignment.Center; limpar.Margin = new Thickness(0, 16, 0, 0);
            p.Children.Add(limpar);
            return U.Cartao(p);
        }

        void MostraResumo()
        {
            Parte recomendados = partes[0], atual = partes.First(x => x.Aba == Aba);
            if (recomendados.Estados != null)
            {
                bool falta = recomendados.Estados.Any(s => s.Estado == Estado.Disponivel);
                todos.IsEnabled = !P.SoLeitura && falta;
                if (!P.SoLeitura) todos.ToolTip = falta ? null : "Todos os recomendados já estão ativos.";
            }
            if (Buscando)
            {
                if (partes.Any(x => x.Estados == null)) { resumo.Text = "Procurando..."; return; }
                int n = partes.Sum(x => x.Grade.Children.Cast<UIElement>().Count(c => c.Visibility == Visibility.Visible));
                resumo.Text = U.Plural(n, "ajuste encontrado", "ajustes encontrados") + " nas duas abas";
                return;
            }
            if (atual.Estados == null) { resumo.Text = ""; return; }
            int servem = atual.Estados.Count(s => s.Estado != Estado.NaoSeAplica);
            resumo.Text = atual.Estados.Count(Ligado) + " de " + servem + " ativos neste PC" + (servem < atual.Lista.Count ? " · " + U.Plural(atual.Lista.Count - servem, "não se aplica", "não se aplicam") : "");
        }

        // Caixa de marcar de um ajuste nas listas de "aplicar varios"
        static CheckBox Caixa(Ajuste a, bool marcada)
        {
            var cb = new CheckBox();
            cb.Style = U.Estilo("Marcar");
            cb.IsChecked = marcada;
            cb.Margin = new Thickness(0, 10, 0, 0);
            var texto = U.Pilha(U.Texto(a.Titulo, "TxtCorpo"));
            string obs = string.Join(" · ", new[] { a.PedeReinicio ? "vale depois de reiniciar" : null, a.Aviso }.Where(x => x != null));
            if (obs.Length > 0) texto.Children.Add(U.Texto(obs, "TxtLegenda"));
            cb.Content = texto;
            AutomationProperties.SetName(cb, a.Titulo);
            return cb;
        }

        async void AplicarTodos()
        {
            List<Ajuste> lista = Catalogo.Secao(Catalogo.Recomendados);
            List<Situacao> estados = await P.Executa("Lendo o estado do Windows...", () => lista.Select(a => a.Le()).ToList());
            var disponiveis = lista.Where((a, i) => estados[i].Estado == Estado.Disponivel).ToList();
            if (disponiveis.Count == 0) { P.Avisa("Todos os recomendados já estão ativos.", "verde"); return; }

            var corpo = new StackPanel();
            corpo.Children.Add(U.Texto("Estes ainda não estão ativos. Desmarque o que não quiser:", "TxtCorpo"));
            var caixas = disponiveis.ToDictionary(a => a, a => Caixa(a, true));
            foreach (Ajuste a in disponiveis) corpo.Children.Add(caixas[a]);
            corpo.Children.Add(U.M(U.Texto("Antes da primeira mudança do dia o Sato_fps cria um ponto de restauração do Windows.", "TxtDescricao"), 0, 16, 0, 0));
            if (!await P.Pergunta("Aplicar os recomendados", corpo, "Aplicar", "Cancelar", "normal", Icones.Raio)) return;
            await AplicaVarios(disponiveis.Where(a => caixas[a].IsChecked == true).ToList());
        }

        async Task AplicaVarios(List<Ajuste> escolhidos)
        {
            if (escolhidos.Count == 0) return;
            await P.GarantePonto();
            var ok = new List<string>();
            var falhas = new List<string>();
            bool reiniciar = false;
            for (int i = 0; i < escolhidos.Count; i++)
            {
                Ajuste a = escolhidos[i];
                string passo = "Aplicando " + (i + 1) + " de " + escolhidos.Count + ": " + a.Titulo + "...";
                P.Ocupado(passo);
                Resultado r;
                try { r = await P.Executa<Resultado>(null, () => a.Aplicar()); }
                catch (Exception e) { r = Resultado.Falha(a.Titulo + ": " + Sistema.Explica(e)); }
                if (r.Ok) ok.Add(a.Titulo); else falhas.Add(r.Mensagem);
                reiniciar |= r.Reiniciar;
            }
            P.FimOcupado();
            P.Vai(Id);

            var res = new StackPanel();
            res.Children.Add(U.Texto(U.Plural(ok.Count, "ajuste aplicado", "ajustes aplicados") + ".", "TxtCorpo"));
            if (reiniciar) res.Children.Add(U.M(U.Texto("Alguns só valem depois de reiniciar o PC.", "TxtDescricao"), 0, 8, 0, 0));
            foreach (string f in falhas) res.Children.Add(U.M(U.Texto("Não aplicou: " + f, "TxtDescricao"), 0, 8, 0, 0));
            await P.Pergunta(falhas.Count == 0 ? "Pronto" : "Terminou com avisos", res, "Ok", null, "info", falhas.Count == 0 ? Icones.Ok : Icones.Aviso);
        }

        // ---- perfil: a lista de ajustes ativos num arquivo ----
        async void Exportar()
        {
            List<string> ids = await P.Executa("Lendo o estado do Windows...", () => Perfil.Ativos());
            if (ids.Count == 0) { P.Avisa("Ainda não há nenhum ajuste ativo para exportar.", "ambar"); return; }
            var d = new Microsoft.Win32.SaveFileDialog();
            d.Title = "Exportar perfil de ajustes";
            d.FileName = "Sato_fps-perfil.json";
            d.Filter = "Perfil do Sato_fps (*.json)|*.json";
            d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (d.ShowDialog(P.Janela) != true) return;
            try
            {
                System.IO.File.WriteAllText(d.FileName, Perfil.Texto(ids), new System.Text.UTF8Encoding(false));
                P.Avisa(U.Plural(ids.Count, "ajuste salvo", "ajustes salvos") + " em " + System.IO.Path.GetFileName(d.FileName) + ". É só mandar para o seu amigo.", "verde");
            }
            catch (Exception e) { P.Mostra(Resultado.Falha("Não deu para salvar o perfil: " + Sistema.Explica(e))); }
        }

        async void Importar()
        {
            var d = new Microsoft.Win32.OpenFileDialog();
            d.Title = "Importar perfil de ajustes";
            d.Filter = "Perfil do Sato_fps (*.json)|*.json";
            if (d.ShowDialog(P.Janela) != true) return;
            string arquivo = d.FileName;
            PlanoPerfil plano = null;
            string erro = await P.Executa("Comparando o perfil com este PC...", () =>
            {
                Perfil perfil = Perfil.Abre(arquivo);
                if (perfil.Erro == null) plano = perfil.Compara();
                return perfil.Erro;
            });
            if (erro != null) { P.Mostra(Resultado.Falha("Não importei: " + erro + ".")); return; }
            await Confere(plano);
        }

        // Mostra o que o perfil muda neste PC. Nada e aplicado sem o clique no fim.
        public async Task Confere(PlanoPerfil plano)
        {
            bool soVer = P.SoLeitura && !P.Capturando;
            var corpo = new StackPanel();
            var caixas = new List<KeyValuePair<Ajuste, CheckBox>>();
            if (plano.Mudam.Count == 0)
                corpo.Children.Add(U.Texto(plano.JaAssim.Count > 0 ? "Este PC já tem tudo o que serve para ele neste perfil." : "Nenhum ajuste deste perfil serve para este PC.", "TxtCorpo"));
            else
            {
                corpo.Children.Add(TituloLista("Vai mudar neste PC", plano.Mudam.Count));
                foreach (ItemPerfil i in plano.Mudam)
                {
                    CheckBox cb = Caixa(i.Ajuste, i.Marcado);
                    cb.IsEnabled = !soVer;
                    if (!i.Marcado)
                    {
                        // sem a pergunta de cada um: o aviso dele fica aqui, e ele vem desmarcado
                        string aviso = (i.Ajuste.Prova == "Pode piorar" ? "Pode piorar. " : "") + i.Ajuste.Confirmar;
                        var t = U.Texto(aviso, "TxtLegenda");
                        t.Foreground = U.Cor("SeloAmbar"); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 2, 0, 0);
                        ((StackPanel)cb.Content).Children.Add(t);
                    }
                    caixas.Add(new KeyValuePair<Ajuste, CheckBox>(i.Ajuste, cb));
                    corpo.Children.Add(cb);
                }
            }
            if (plano.JaAssim.Count > 0)
            {
                corpo.Children.Add(U.M(TituloLista("Já está assim", plano.JaAssim.Count), 0, 20, 0, 4));
                corpo.Children.Add(U.Texto(string.Join(", ", plano.JaAssim.Select(i => i.Ajuste.Titulo)) + ".", "TxtDescricao"));
            }
            if (plano.NaoServem.Count > 0)
            {
                corpo.Children.Add(U.M(TituloLista("Não serve para este PC", plano.NaoServem.Count), 0, 20, 0, 4));
                foreach (ItemPerfil i in plano.NaoServem) corpo.Children.Add(U.Texto(i.Ajuste.Titulo + ": " + i.Situacao.Motivo + ".", "TxtDescricao"));
            }
            if (plano.Desconhecidos > 0)
                corpo.Children.Add(U.M(U.Texto(U.Plural(plano.Desconhecidos, "item do arquivo não existe nesta versão do Sato_fps e ficou", "itens do arquivo não existem nesta versão do Sato_fps e ficaram") + " de fora.", "TxtDescricao"), 0, 16, 0, 0));
            if (soVer && plano.Mudam.Count > 0)
                corpo.Children.Add(U.M(U.Texto("Para aplicar, abra o Sato_fps como administrador.", "TxtDescricao"), 0, 16, 0, 0));

            if (soVer || plano.Mudam.Count == 0) { await P.Pergunta("Perfil de ajustes", corpo, "Fechar", null, "info", Icones.Importar); return; }
            if (!await P.Pergunta("Aplicar este perfil?", corpo, "Aplicar marcados", "Cancelar", "normal", Icones.Importar)) return;
            await AplicaVarios(caixas.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList());
        }

        static TextBlock TituloLista(string texto, int n)
        {
            var t = U.Texto(texto + " (" + n + ")", "TxtCorpo");
            t.FontWeight = FontWeights.SemiBold;
            return t;
        }
    }
}

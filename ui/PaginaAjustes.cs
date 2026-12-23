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
                var lbl = U.Linha(U.Icone(s.Estado == Estado.JaEstava ? Icones.Ok : Icones.Info, 13, U.Cor(s.Estado == Estado.JaEstava ? "SeloVerde" : "TextoSec")),
                                  U.M(U.Texto(txt, "TxtDescricao"), 8, 0, 0, 0));
                ((TextBlock)lbl.Children[1]).MaxWidth = 300;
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

        public string Aba = Catalogo.Recomendados;
        ContentControl lugar;
        TextBlock resumo;
        Button todos;

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            todos = U.Botao("Aplicar recomendados", "BtnPrimario", Icones.Raio, AplicarTodos);
            todos.Visibility = Aba == Catalogo.Recomendados ? Visibility.Visible : Visibility.Collapsed;
            todos.IsEnabled = false;
            if (P.SoLeitura) todos.ToolTip = "Abra o Sato_fps como administrador para mudar.";
            raiz.Children.Add(U.Cabecalho("Ajustes do Windows",
                "Cada ajuste diz o que esperar e pode ser desfeito a qualquer momento, aqui ou em Restaurar.", todos));

            // abas
            var abas = new Border();
            abas.Background = U.Cor("Cartao"); abas.BorderBrush = U.Cor("Borda"); abas.BorderThickness = new Thickness(1);
            abas.CornerRadius = new CornerRadius(12); abas.Padding = new Thickness(4);
            abas.HorizontalAlignment = HorizontalAlignment.Left;
            var linhaAbas = U.Linha(NovaAba("Recomendados", Catalogo.Recomendados), NovaAba("Populares", Catalogo.Populares));
            abas.Child = linhaAbas;
            resumo = U.Texto("", "TxtDescricao");
            resumo.VerticalAlignment = VerticalAlignment.Center;
            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topo.Children.Add(abas);
            resumo.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(resumo, 1);
            topo.Children.Add(resumo);
            topo.Margin = new Thickness(0, 0, 0, 20);
            raiz.Children.Add(topo);

            if (Aba == Catalogo.Populares)
            {
                var f = U.Faixa("ambar", Icones.Aviso, "Ajustes populares da internet",
                    "Aparecem em vídeos e otimizadores, mas a maioria não tem ganho medido. Cada cartão diz o que esperar: aplique um por vez e meça o FPS antes e depois.", null);
                f.Margin = new Thickness(0, 0, 0, 20);
                raiz.Children.Add(f);
            }

            lugar = new ContentControl();
            lugar.Focusable = false;
            lugar.Content = U.Carregando("Lendo o estado do Windows...");
            raiz.Children.Add(lugar);
            Pronta = Carrega();
            return raiz;
        }

        RadioButton NovaAba(string texto, string aba)
        {
            var rb = new RadioButton();
            rb.Style = U.Estilo("Aba");
            rb.GroupName = "aba-ajustes";
            rb.Content = texto + " (" + Catalogo.Secao(aba).Count + ")";
            rb.IsChecked = Aba == aba;
            rb.Checked += (s, e) => { if (Aba != aba) { Aba = aba; P.Vai(Id); } };
            return rb;
        }

        async Task Carrega()
        {
            List<Ajuste> lista = Catalogo.Secao(Aba);
            List<Situacao> estados = await Task.Run(() => lista.Select(a => a.Le()).ToList());
            var grade = new GradeResponsiva();
            grade.LarguraMinima = 340;
            grade.MaxColunas = 3;
            for (int i = 0; i < lista.Count; i++)
                grade.Children.Add(CartaoAjuste.Novo(P, lista[i], estados[i], "Aplicar ajuste", () => { var ignora = AtualizaResumo(); }));
            lugar.Content = grade;
            MostraResumo(lista, estados);
        }

        async Task AtualizaResumo()
        {
            List<Ajuste> lista = Catalogo.Secao(Aba);
            List<Situacao> estados = await Task.Run(() => lista.Select(a => a.Le()).ToList());
            MostraResumo(lista, estados);
        }

        void MostraResumo(List<Ajuste> lista, List<Situacao> estados)
        {
            int servem = estados.Count(s => s.Estado != Estado.NaoSeAplica);
            int ativos = estados.Count(s => s.Estado == Estado.Ativo || s.Estado == Estado.JaEstava);
            int faltam = estados.Count(s => s.Estado == Estado.Disponivel);
            resumo.Text = ativos + " de " + servem + " ativos neste PC" + (servem < lista.Count ? " · " + (lista.Count - servem) + " não se aplicam" : "");
            todos.IsEnabled = !P.SoLeitura && faltam > 0;
            if (faltam == 0 && !P.SoLeitura) todos.ToolTip = "Todos os recomendados já estão ativos.";
        }

        async void AplicarTodos()
        {
            List<Ajuste> lista = Catalogo.Secao(Catalogo.Recomendados);
            List<Situacao> estados = await P.Executa("Lendo o estado do Windows...", () => lista.Select(a => a.Le()).ToList());
            var disponiveis = lista.Where((a, i) => estados[i].Estado == Estado.Disponivel).ToList();
            if (disponiveis.Count == 0) { P.Avisa("Todos os recomendados já estão ativos.", "verde"); return; }

            var corpo = new StackPanel();
            corpo.Children.Add(U.Texto("Estes ainda não estão ativos. Desmarque o que não quiser:", "TxtCorpo"));
            var caixas = new List<KeyValuePair<Ajuste, CheckBox>>();
            foreach (Ajuste a in disponiveis)
            {
                var cb = new CheckBox();
                cb.Style = U.Estilo("Marcar");
                cb.IsChecked = true;
                cb.Margin = new Thickness(0, 10, 0, 0);
                var texto = U.Pilha(U.Texto(a.Titulo, "TxtCorpo"));
                if (a.PedeReinicio) texto.Children.Add(U.Texto("vale depois de reiniciar", "TxtLegenda"));
                cb.Content = texto;
                AutomationProperties.SetName(cb, a.Titulo);
                caixas.Add(new KeyValuePair<Ajuste, CheckBox>(a, cb));
                corpo.Children.Add(cb);
            }
            corpo.Children.Add(U.M(U.Texto("Antes da primeira mudança do dia o Sato_fps cria um ponto de restauração do Windows.", "TxtDescricao"), 0, 16, 0, 0));
            if (!await P.Pergunta("Aplicar os recomendados", corpo, "Aplicar", "Cancelar", "normal", Icones.Raio)) return;
            var escolhidos = caixas.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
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
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sato_fps.Ui
{
    // O que pode atrapalhar os jogos e nao se resolve com ajuste: so le e explica
    public class PaginaSaude : Pagina
    {
        public override string Id { get { return "saude"; } }
        public override string Nome { get { return "Saúde do PC"; } }
        public override string Icone { get { return Icones.Saude; } }

        const int QuedasNaTela = 5;

        ContentControl lugar, lugarTeste;
        bool todasQuedas;
        CancellationTokenSource teste;      // o teste continua se a pessoa trocar de pagina
        double andamento;

        public static string NomeNivel(Nivel n) { return n == Nivel.Bom ? "bom" : n == Nivel.Atencao ? "atenção" : n == Nivel.Problema ? "problema" : "não deu para ler"; }
        static string Tipo(Nivel n) { return n == Nivel.Bom ? "verde" : n == Nivel.Atencao ? "ambar" : n == Nivel.Problema ? "rosa" : "neutro"; }

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            var deNovo = U.Botao("Ler de novo", "BtnSecundario", Icones.Restaurar, () => { Pronta = Carrega(true); });
            raiz.Children.Add(U.Cabecalho("Saúde do PC", "O que pode derrubar o PC ou o FPS e não se resolve com um ajuste. Aqui o Sato_fps só lê: nada é mudado.", deNovo));
            lugar = new ContentControl(); lugar.Focusable = false;
            raiz.Children.Add(lugar);
            Pronta = Carrega(false);
            return raiz;
        }

        async Task Carrega(bool deNovo)
        {
            ContentControl aqui = lugar;
            aqui.Content = U.Cartao(U.Carregando("Lendo o PC..."));
            try
            {
                LeituraSaude l = await Task.Run(() => Saude.Le(deNovo));
                if (aqui == lugar) aqui.Content = Mostra(l);
            }
            catch (Exception e) { aqui.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler o PC", Sistema.Explica(e))); }
        }

        FrameworkElement Mostra(LeituraSaude l)
        {
            var pilha = new StackPanel();
            pilha.Children.Add(Resumo(l.Itens));
            if (l.Quedas != null && l.Quedas.Any(q => q.Tipo == TipoQueda.SemRegistro && q.Voltou > DateTime.Now.AddDays(-Saude.DiasRecente)))
                pilha.Children.Add(U.M(U.Faixa("ambar", Icones.Aviso, "Overclock e perfil de memória ficam para depois",
                    "O PC parou de repente há menos de um mês e o Windows não sabe por quê. Descubra a causa antes de acelerar qualquer coisa: cada mudança nova atrapalha a busca.", null), 0, 16, 0, 0));

            var olhar = l.Itens.Where(i => i.Estado == Nivel.Problema || i.Estado == Nivel.Atencao).OrderBy(i => i.Estado).ToList();
            if (olhar.Count > 0)
            {
                pilha.Children.Add(U.Secao("Vale olhar", null));
                pilha.Children.Add(Lista(olhar));
            }
            if (l.Quedas != null && l.Quedas.Count > 0)
            {
                pilha.Children.Add(U.Secao("Quando o PC caiu", "Cada desligamento inesperado dos últimos " + Saude.DiasHistorico + " dias, do mais novo para o mais antigo."));
                var linha = new ContentControl(); linha.Focusable = false;
                MostraQuedas(linha, l.Quedas);
                pilha.Children.Add(linha);
            }

            pilha.Children.Add(U.Secao("Teste de travadinhas", "Acha o driver que faz o som estalar e o jogo dar uma engasgada, mesmo com o FPS alto."));
            lugarTeste = new ContentControl(); lugarTeste.Focusable = false;
            MostraTeste();
            pilha.Children.Add(lugarTeste);

            var bons = l.Itens.Where(i => i.Estado == Nivel.Bom).ToList();
            if (bons.Count > 0)
            {
                pilha.Children.Add(U.Secao("Tudo certo", null));
                var g = new GradeResponsiva(); g.LarguraMinima = 340; g.MaxColunas = 2; g.Espaco = 12;
                foreach (ItemSaude i in bons) g.Children.Add(U.Cartao(Curto(i)));
                pilha.Children.Add(g);
            }
            var sem = l.Itens.Where(i => i.Estado == Nivel.SemLeitura).ToList();
            if (sem.Count > 0)
            {
                pilha.Children.Add(U.Secao("Não deu para ler", null));
                pilha.Children.Add(Lista(sem));
            }
            return pilha;
        }

        static FrameworkElement Resumo(List<ItemSaude> itens)
        {
            int problemas = itens.Count(i => i.Estado == Nivel.Problema), atencao = itens.Count(i => i.Estado == Nivel.Atencao),
                bons = itens.Count(i => i.Estado == Nivel.Bom), sem = itens.Count(i => i.Estado == Nivel.SemLeitura);
            string titulo = problemas > 0 ? U.Plural(problemas, "problema para resolver", "problemas para resolver") : atencao > 0 ? U.Plural(atencao, "ponto merece atenção", "pontos merecem atenção") : "Tudo certo com o PC";
            var selos = U.Fluxo();
            Action<int, string, string, string> selo = (n, um, varios, tipo) => { if (n > 0) selos.Children.Add(U.M(U.Selo(U.Plural(n, um, varios), tipo, null), 0, 8, 8, 0)); };
            selo(problemas, "problema", "problemas", "rosa"); selo(atencao, "ponto de atenção", "pontos de atenção", "ambar"); selo(bons, "bom", "bons", "verde"); selo(sem, "sem leitura", "sem leitura", "neutro");
            var g = Colunas(U.BlocoIcone(problemas + atencao > 0 ? Icones.Aviso : Icones.Ok, problemas > 0 ? "rosa" : atencao > 0 ? "ambar" : "verde", 44), U.Pilha(U.Texto(titulo, "TxtSecao"), selos), 16);
            return U.Cartao(g);
        }

        static Grid Colunas(FrameworkElement icone, FrameworkElement textos, double espaco)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            icone.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(icone);
            textos.Margin = new Thickness(espaco, 0, 0, 0);
            Grid.SetColumn(textos, 1);
            g.Children.Add(textos);
            return g;
        }

        static TextBlock Forte(string texto)
        {
            TextBlock t = U.Texto(texto, "TxtCorpo"); t.FontWeight = FontWeights.SemiBold;
            return t;
        }

        static FrameworkElement Lista(List<ItemSaude> itens)
        {
            var p = new StackPanel();
            foreach (ItemSaude i in itens)
            {
                if (p.Children.Count > 0) p.Children.Add(U.Divisor(16, 16));
                var topo = U.Fluxo(U.M(Forte(i.Titulo), 0, 0, 10, 0));
                if (i.Estado != Nivel.SemLeitura) topo.Children.Add(U.Selo(i.Estado == Nivel.Problema ? "Problema" : "Atenção", Tipo(i.Estado), null));
                var t = U.Pilha(topo, U.M(U.Texto(i.Valor, "TxtCorpo"), 0, 2, 0, 0), U.M(U.Texto(i.Texto, "TxtDescricao"), 0, 4, 0, 0));
                if (i.Fazer != null) t.Children.Add(OQueFazer(i.Fazer));
                p.Children.Add(Colunas(U.BlocoIcone(i.Icone, Tipo(i.Estado), 36), t, 14));
            }
            return U.Cartao(p);
        }

        static TextBlock OQueFazer(string texto)
        {
            TextBlock t = U.Texto("", "TxtDescricao");
            t.Text = null;
            t.Margin = new Thickness(0, 6, 0, 0);
            var negrito = new System.Windows.Documents.Run("O que fazer: "); negrito.FontWeight = FontWeights.SemiBold; negrito.Foreground = U.Cor("Texto");
            t.Inlines.Add(negrito); t.Inlines.Add(texto);
            return t;
        }

        static FrameworkElement Curto(ItemSaude i)
        {
            return Colunas(U.BlocoIcone(i.Icone, "verde", 32), U.Pilha(U.Texto(i.Titulo, "TxtLegenda"), Forte(i.Valor), U.M(U.Texto(i.Texto, "TxtDescricao"), 0, 2, 0, 0)), 14);
        }

        // ---- linha do tempo das quedas ----
        void MostraQuedas(ContentControl onde, List<Queda> quedas)
        {
            var p = new StackPanel();
            var mostra = todasQuedas ? quedas : quedas.Take(QuedasNaTela).ToList();
            for (int i = 0; i < mostra.Count; i++) p.Children.Add(LinhaQueda(mostra[i], i == mostra.Count - 1));
            if (quedas.Count > QuedasNaTela)
            {
                var b = U.Botao(todasQuedas ? "Mostrar só as últimas" : "Ver todas (" + quedas.Count + ")", "BtnFantasma", null, () => { todasQuedas = !todasQuedas; MostraQuedas(onde, quedas); });
                b.HorizontalAlignment = HorizontalAlignment.Left;
                p.Children.Add(U.M(b, 76, 4, 0, 0));
            }
            onde.Content = U.Cartao(p);
        }

        static FrameworkElement LinhaQueda(Queda q, bool ultima)
        {
            string tipo = q.Tipo == TipoQueda.TelaAzul ? "rosa" : q.Tipo == TipoQueda.Botao ? "violeta" : "ambar";
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var data = U.Pilha(Forte(q.Quando.ToString("dd/MM")), U.Texto(q.Quando.ToString("ddd", CultureInfo.GetCultureInfo("pt-BR")).TrimEnd('.') + " " + q.Quando.ToString("HH:mm"), "TxtLegenda"));
            g.Children.Add(data);

            var trilho = new Border(); trilho.Width = 2; trilho.Background = U.Cor("Borda"); trilho.HorizontalAlignment = HorizontalAlignment.Center;
            trilho.Margin = new Thickness(0, 16, 0, -4);
            if (ultima) trilho.Visibility = Visibility.Collapsed;
            var ponto = new Border(); ponto.Width = ponto.Height = 10; ponto.CornerRadius = new CornerRadius(5); ponto.Background = U.Frente(tipo);
            ponto.HorizontalAlignment = HorizontalAlignment.Center; ponto.VerticalAlignment = VerticalAlignment.Top; ponto.Margin = new Thickness(0, 6, 0, 0);
            Grid.SetColumn(trilho, 1); Grid.SetColumn(ponto, 1);
            g.Children.Add(trilho); g.Children.Add(ponto);

            var t = U.Pilha(Forte(Saude.TituloQueda(q)), U.M(U.Texto(Saude.ContaQueda(q), "TxtDescricao"), 0, 2, 0, 0));
            t.Margin = new Thickness(8, 0, 0, 18);
            Grid.SetColumn(t, 2);
            g.Children.Add(t);
            return g;
        }

        // ---- teste de travadinhas ----
        void MostraTeste()
        {
            var p = new StackPanel();
            if (teste != null)
            {
                p.Children.Add(U.Linha(new Girando(20), U.M(Forte("Ouvindo os drivers..."), 12, 0, 0, 0)));
                p.Children.Add(U.M(U.Texto("Use o PC como de costume: mexa o mouse, abra uma página, deixe um vídeo com som. Não abra jogos.", "TxtDescricao"), 0, 6, 0, 14));
                var barra = new Grid(); barra.Height = 6;
                var cheia = new ColumnDefinition(); var vazia = new ColumnDefinition();
                barra.ColumnDefinitions.Add(cheia); barra.ColumnDefinitions.Add(vazia);
                var fundo = new Border(); fundo.Background = U.Cor("Chip"); fundo.CornerRadius = new CornerRadius(3); Grid.SetColumnSpan(fundo, 2);
                var frente = new Border(); frente.Background = U.Cor("Ligado"); frente.CornerRadius = new CornerRadius(3);
                barra.Children.Add(fundo); barra.Children.Add(frente);
                AutomationProperties.SetName(barra, "Andamento do teste");
                p.Children.Add(barra);
                var falta = U.Texto("", "TxtLegenda");
                p.Children.Add(U.M(falta, 0, 6, 0, 12));
                Action pinta = () =>
                {
                    cheia.Width = new GridLength(andamento, GridUnitType.Star); vazia.Width = new GridLength(1 - andamento, GridUnitType.Star);
                    falta.Text = andamento >= 1 ? "Fazendo as contas..." : "Faltam " + U.Plural((int)Math.Ceiling(Dpc.Segundos * (1 - andamento)), "segundo", "segundos");
                };
                pinta();
                CancellationTokenSource este = teste;
                var relogio = new DispatcherTimer(); relogio.Interval = TimeSpan.FromMilliseconds(250);
                relogio.Tick += (s, e) => { if (P.Atual != this || teste != este) relogio.Stop(); else pinta(); };
                relogio.Start();
                var parar = U.Botao("Cancelar", "BtnSecundario", null, () => este.Cancel());
                parar.HorizontalAlignment = HorizontalAlignment.Left;
                p.Children.Add(parar);
                lugarTeste.Content = U.Cartao(p);
                return;
            }

            ResultadoDpc r = Dpc.Ultimo;
            if (r != null) { p.Children.Add(Resultado(r)); p.Children.Add(U.Divisor(16, 16)); }
            else p.Children.Add(U.M(U.Texto("Por " + Dpc.Segundos + " segundos, o Windows conta quanto tempo cada driver segura o processador. Se algum segura 1 ms ou mais, o som pode estalar e o jogo pode travar por um instante. É o mesmo dado do LatencyMon. Nada é instalado.", "TxtDescricao"), 0, 0, 0, 14));
            var comecar = U.Botao(r == null ? "Testar por " + Dpc.Segundos + " segundos" : "Testar de novo", r == null ? "BtnPrimario" : "BtnSecundario", Icones.Raio, Testa);
            comecar.HorizontalAlignment = HorizontalAlignment.Left;
            comecar.IsEnabled = !P.SoLeitura;
            p.Children.Add(comecar);
            p.Children.Add(U.M(U.Texto(P.SoLeitura ? "Para testar, abra o Sato_fps como administrador: o Windows só entrega estes dados para ele." : "Feche os jogos antes.", "TxtLegenda"), 0, 8, 0, 0));
            lugarTeste.Content = U.Cartao(p);
        }

        async void Testa()
        {
            if (teste != null) return;
            var este = teste = new CancellationTokenSource();
            andamento = 0;
            MostraTeste();
            string aviso = null;
            try { await Task.Run(() => Dpc.Mede(Dpc.Segundos, v => andamento = v, este.Token)); }
            catch (OperationCanceledException) { }
            catch (Exception e) { aviso = e is InvalidOperationException ? e.Message : Sistema.Explica(e); }
            teste = null;
            if (P.Atual == this) MostraTeste();
            if (aviso != null) P.Avisa(aviso, "ambar");
        }

        static FrameworkElement Resultado(ResultadoDpc r)
        {
            var textos = U.Pilha(U.Texto(r.Titulo, "TxtCartaoTitulo"), U.M(U.Texto(r.Texto, "TxtDescricao"), 0, 4, 0, 0));
            if (r.Fazer != null) textos.Children.Add(OQueFazer(r.Fazer));
            var p = U.Pilha(Colunas(U.BlocoIcone(r.Estado == Nivel.Bom ? Icones.Ok : r.Estado == Nivel.Atencao ? Icones.Aviso : Icones.Info, Tipo(r.Estado), 40), textos, 14));
            if (r.Drivers.Count == 0) return p;

            var g = new Grid(); g.Margin = new Thickness(0, 16, 0, 0);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            Action<int, int, FrameworkElement> poe = (linha, coluna, e) =>
            {
                while (g.RowDefinitions.Count <= linha) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                e.Margin = new Thickness(0, 6, 0, 6);
                if (coluna > 0) { e.HorizontalAlignment = HorizontalAlignment.Right; e.VerticalAlignment = VerticalAlignment.Center; }
                Grid.SetRow(e, linha); Grid.SetColumn(e, coluna);
                g.Children.Add(e);
            };
            string[] cabeca = { "Mais demorados", "Pior pausa", "1 ms ou mais", "Tempo total" };
            for (int i = 0; i < cabeca.Length; i++) poe(0, i, U.Texto(cabeca[i], "TxtLegenda"));
            int n = 1;
            foreach (DriverDpc d in r.Drivers.Take(6))
            {
                poe(n, 0, U.Pilha(U.Texto(d.Nome, "TxtCorpo"), d.Arquivo == "" || d.Arquivo == d.Nome ? null : U.Texto(d.Arquivo, "TxtLegenda")));
                TextBlock pior = U.Texto(Dpc.Ms(d.PiorUs), "TxtCorpo");
                if (d.PiorUs >= Dpc.Limite) { pior.Foreground = U.Frente("ambar"); pior.FontWeight = FontWeights.SemiBold; }
                poe(n, 1, pior);
                poe(n, 2, U.Texto(d.MuitoLongas == 0 ? "nenhuma" : U.Plural((int)Math.Min(int.MaxValue, d.MuitoLongas), "vez", "vezes"), "TxtCorpo"));
                poe(n, 3, U.Texto(Dpc.Ms(d.TotalUs), "TxtCorpo"));
                n++;
            }
            p.Children.Add(g);
            p.Children.Add(U.M(U.Texto("Teste das " + r.Quando.ToString("HH:mm") + ". Os drivers usaram " + r.ParteCpu.ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + "% do processador e passaram " + r.Longas.ToString("#,0", CultureInfo.GetCultureInfo("pt-BR")) + " vezes do tempo que a Microsoft recomenda.", "TxtLegenda"), 0, 8, 0, 0));
            return p;
        }
    }
}

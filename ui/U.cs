using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    // Atalhos para montar a tela em C# com os estilos do Estilos.xaml
    public static class U
    {
        public static object R(string chave) { return Application.Current.FindResource(chave); }
        public static Brush Cor(string chave) { return (Brush)R(chave); }
        public static Style Estilo(string chave) { return (Style)R(chave); }

        public static SolidColorBrush Hex(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static TextBlock Texto(string texto, string estilo)
        {
            var t = new TextBlock();
            t.Text = texto ?? "";
            if (estilo != null) t.Style = Estilo(estilo);
            return t;
        }

        public static TextBlock Icone(string glifo, double tamanho, Brush cor)
        {
            var t = new TextBlock();
            t.Style = Estilo("TxtIcone");
            t.Text = glifo;
            t.FontSize = tamanho;
            if (cor != null) t.Foreground = cor;
            return t;
        }

        public static T M<T>(T e, double esquerda, double cima, double direita, double baixo) where T : FrameworkElement
        {
            e.Margin = new Thickness(esquerda, cima, direita, baixo);
            return e;
        }

        public static StackPanel Pilha(params UIElement[] itens)
        {
            var p = new StackPanel();
            foreach (UIElement i in itens) if (i != null) p.Children.Add(i);
            return p;
        }

        public static StackPanel Linha(params UIElement[] itens)
        {
            var p = new StackPanel();
            p.Orientation = Orientation.Horizontal;
            foreach (UIElement i in itens) if (i != null) p.Children.Add(i);
            return p;
        }

        public static WrapPanel Fluxo(params UIElement[] itens)
        {
            var p = new WrapPanel();
            foreach (UIElement i in itens) if (i != null) p.Children.Add(i);
            return p;
        }

        public static Border Cartao(UIElement filho)
        {
            var b = new Border();
            b.Style = Estilo("EstiloCartao");
            b.Child = filho;
            return b;
        }

        public static Border Divisor(double cima, double baixo)
        {
            var b = new Border();
            b.Style = Estilo("Divisor");
            b.Margin = new Thickness(0, cima, 0, baixo);
            return b;
        }

        // ---- cores dos selos: verde, ambar, rosa, violeta, neutro ----
        public static Brush Frente(string tipo)
        {
            switch (tipo)
            {
                case "verde": return Cor("SeloVerde");
                case "ambar": return Cor("SeloAmbar");
                case "rosa": return Cor("SeloRosa");
                case "violeta": return Cor("SeloVioleta");
                default: return Cor("SeloNeutro");
            }
        }

        public static Brush Fundo(string tipo)
        {
            switch (tipo)
            {
                case "verde": return Cor("SeloVerdeFundo");
                case "ambar": return Cor("SeloAmbarFundo");
                case "rosa": return Cor("SeloRosaFundo");
                case "violeta": return Cor("SeloVioletaFundo");
                default: return Cor("SeloNeutroFundo");
            }
        }

        static Brush Contorno(string tipo, byte alfa)
        {
            var c = ((SolidColorBrush)Frente(tipo)).Color;
            var b = new SolidColorBrush(Color.FromArgb(alfa, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        public static Border Selo(string texto, string tipo, string icone)
        {
            var b = new Border();
            b.Style = Estilo("Selo");
            b.Background = Fundo(tipo);
            b.BorderBrush = Contorno(tipo, 0x38);
            var linha = new StackPanel();
            linha.Orientation = Orientation.Horizontal;
            if (icone != null) linha.Children.Add(M(Icone(icone, 11, Frente(tipo)), 0, 0, 5, 0));
            var t = new TextBlock();
            t.Text = texto; t.FontSize = 12; t.FontWeight = FontWeights.Medium; t.Foreground = Frente(tipo);
            t.VerticalAlignment = VerticalAlignment.Center;
            linha.Children.Add(t);
            b.Child = linha;
            return b;
        }

        public static Border BlocoIcone(string glifo, string tipo, double tamanho)
        {
            var b = new Border();
            b.Style = Estilo("BlocoIcone");
            b.Width = tamanho; b.Height = tamanho;
            b.CornerRadius = new CornerRadius(tamanho / 4);
            b.Background = Fundo(tipo);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Child = Icone(glifo, tamanho * 0.45, Frente(tipo));
            return b;
        }

        public static Button Botao(string texto, string estilo, string icone, Action clique)
        {
            var b = new Button();
            b.Style = Estilo(estilo);
            DefineConteudo(b, texto, icone);
            AutomationProperties.SetName(b, texto);
            if (clique != null) b.Click += (s, e) => clique();
            ToolTipService.SetShowOnDisabled(b, true);
            return b;
        }

        public static void DefineConteudo(ContentControl b, string texto, string icone)
        {
            if (icone == null) { b.Content = texto; return; }
            var linha = new StackPanel();
            linha.Orientation = Orientation.Horizontal;
            linha.Children.Add(M(Icone(icone, 14, null), 0, 0, 8, 0));
            var t = new TextBlock(); t.Text = texto; t.VerticalAlignment = VerticalAlignment.Center;
            linha.Children.Add(t);
            b.Content = linha;
        }

        // Faixa de aviso: tipo verde/ambar/rosa/violeta/neutro
        public static Border Faixa(string tipo, string icone, string titulo, string texto, UIElement acao)
        {
            var b = new Border();
            b.Style = Estilo("Faixa");
            b.Background = Fundo(tipo);
            b.BorderBrush = Contorno(tipo, 0x55);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ico = M(Icone(icone, 16, Frente(tipo)), 0, 2, 12, 0);
            ico.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(ico);
            var textos = new StackPanel();
            textos.VerticalAlignment = VerticalAlignment.Center;
            if (titulo != null)
            {
                var t = Texto(titulo, "TxtCorpo"); t.FontWeight = FontWeights.SemiBold;
                textos.Children.Add(t);
            }
            if (texto != null)
            {
                var d = Texto(texto, "TxtDescricao"); d.Foreground = Cor("Texto"); d.Opacity = 0.85;
                textos.Children.Add(d);
            }
            Grid.SetColumn(textos, 1);
            g.Children.Add(textos);
            if (acao != null)
            {
                var fe = acao as FrameworkElement;
                if (fe != null) { fe.Margin = new Thickness(16, 0, 0, 0); fe.VerticalAlignment = VerticalAlignment.Center; }
                Grid.SetColumn(acao, 2);
                g.Children.Add(acao);
            }
            b.Child = g;
            return b;
        }

        // Titulo da pagina com subtitulo e, opcional, algo a direita (botao, selo)
        public static Grid Cabecalho(string titulo, string subtitulo, UIElement direita)
        {
            var g = new Grid();
            g.Margin = new Thickness(0, 0, 0, 24);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var textos = Pilha(Texto(titulo, "TxtTituloPagina"), subtitulo == null ? null : M(Texto(subtitulo, "TxtDescricao"), 0, 4, 0, 0));
            ((TextBlock)textos.Children[0]).SetValue(AutomationProperties.HeadingLevelProperty, AutomationHeadingLevel.Level1);
            g.Children.Add(textos);
            if (direita != null)
            {
                var fe = direita as FrameworkElement;
                if (fe != null) { fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(24, 0, 0, 0); }
                Grid.SetColumn(direita, 1);
                g.Children.Add(direita);
            }
            return g;
        }

        public static StackPanel Secao(string titulo, string descricao)
        {
            var t = Texto(titulo, "TxtSecao");
            t.SetValue(AutomationProperties.HeadingLevelProperty, AutomationHeadingLevel.Level2);
            var p = Pilha(t, descricao == null ? null : M(Texto(descricao, "TxtDescricao"), 0, 2, 0, 0));
            p.Margin = new Thickness(0, 32, 0, 12);
            return p;
        }

        public static FrameworkElement Carregando(string texto)
        {
            var l = Linha(new Girando(20), M(Texto(texto, "TxtDescricao"), 12, 0, 0, 0));
            ((TextBlock)l.Children[1]).VerticalAlignment = VerticalAlignment.Center;
            l.Margin = new Thickness(4, 8, 0, 8);
            return l;
        }

        // Estado vazio: icone, titulo e texto
        public static FrameworkElement Vazio(string icone, string titulo, string texto)
        {
            var p = Pilha(BlocoIcone(icone, "neutro", 48), M(Texto(titulo, "TxtCartaoTitulo"), 0, 16, 0, 0), M(Texto(texto, "TxtDescricao"), 0, 4, 0, 0));
            foreach (FrameworkElement f in p.Children) f.HorizontalAlignment = HorizontalAlignment.Center;
            ((TextBlock)p.Children[2]).TextAlignment = TextAlignment.Center;
            ((TextBlock)p.Children[2]).MaxWidth = 460;
            p.Margin = new Thickness(0, 24, 0, 24);
            return p;
        }

        // Par rotulo/valor
        public static StackPanel Dado(string rotulo, string valor, string detalhe)
        {
            var v = Texto(valor, "TxtCartaoTitulo");
            v.TextTrimming = TextTrimming.CharacterEllipsis; v.TextWrapping = TextWrapping.NoWrap;
            v.ToolTip = valor;
            var p = Pilha(Texto(rotulo, "TxtLegenda"), M(v, 0, 4, 0, 0));
            if (detalhe != null) p.Children.Add(M(Texto(detalhe, "TxtDescricao"), 0, 2, 0, 0));
            return p;
        }

        public static string Plural(int n, string um, string varios) { return n + " " + (n == 1 ? um : varios); }

        // ---- selos do catalogo ----
        public static Border SeloEfeito(string efeito)
        {
            string ico;
            switch (efeito)
            {
                case "Mais FPS": ico = Icones.Raio; break;
                case "Menos atraso": ico = Icones.Velocidade; break;
                case "Menos coisa rodando": ico = Icones.Vassoura; break;
                case "Estabilidade": ico = Icones.Escudo; break;
                case "Privacidade": ico = Icones.Bloqueio; break;
                case "Só visual": ico = Icones.Efeitos; break;
                case "Sem interrupção": ico = Icones.Jogo; break;
                default: ico = null; break;
            }
            return Selo(efeito, "violeta", ico);
        }

        public static string TipoProva(string prova)
        {
            switch (prova)
            {
                case "Comprovado": return "verde";
                case "Sem efeito comprovado": return "ambar";
                case "Pode piorar": return "rosa";
                default: return "neutro";
            }
        }

        public static Border SeloProva(string prova)
        {
            string tipo = TipoProva(prova);
            string ico = tipo == "verde" ? Icones.Ok : tipo == "neutro" ? Icones.Info : Icones.Aviso;
            return Selo(prova, tipo, ico);
        }

        public static Border SeloEstado(Situacao s)
        {
            switch (s.Estado)
            {
                case Estado.Ativo: return Selo("Ativo", "verde", Icones.Ok);
                case Estado.JaEstava: return Selo("Já estava assim", "verde", Icones.Ok);
                case Estado.NaoSeAplica: return Selo("Não se aplica", "neutro", null);
                default: return Selo("Disponível", "neutro", null);
            }
        }
    }
}

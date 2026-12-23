using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Sato_fps.Ui
{
    // Propriedades usadas pelos modelos do Estilos.xaml
    public static class Tema
    {
        public static readonly DependencyProperty RaioProperty = DependencyProperty.RegisterAttached(
            "Raio", typeof(CornerRadius), typeof(Tema), new FrameworkPropertyMetadata(new CornerRadius(10)));
        public static CornerRadius GetRaio(DependencyObject o) { return (CornerRadius)o.GetValue(RaioProperty); }
        public static void SetRaio(DependencyObject o, CornerRadius v) { o.SetValue(RaioProperty, v); }

        public static readonly DependencyProperty CorHoverProperty = DependencyProperty.RegisterAttached(
            "CorHover", typeof(Brush), typeof(Tema), new FrameworkPropertyMetadata(null));
        public static Brush GetCorHover(DependencyObject o) { return (Brush)o.GetValue(CorHoverProperty); }
        public static void SetCorHover(DependencyObject o, Brush v) { o.SetValue(CorHoverProperty, v); }

        public static readonly DependencyProperty CorPressProperty = DependencyProperty.RegisterAttached(
            "CorPress", typeof(Brush), typeof(Tema), new FrameworkPropertyMetadata(null));
        public static Brush GetCorPress(DependencyObject o) { return (Brush)o.GetValue(CorPressProperty); }
        public static void SetCorPress(DependencyObject o, Brush v) { o.SetValue(CorPressProperty, v); }

        public static readonly DependencyProperty IconeProperty = DependencyProperty.RegisterAttached(
            "Icone", typeof(string), typeof(Tema), new FrameworkPropertyMetadata(""));
        public static string GetIcone(DependencyObject o) { return (string)o.GetValue(IconeProperty); }
        public static void SetIcone(DependencyObject o, string v) { o.SetValue(IconeProperty, v); }
    }

    // Grade de cartoes: quantas colunas couberem, todas da mesma largura, e cada linha
    // com a altura do cartao mais alto (os botoes ficam alinhados embaixo)
    public class GradeResponsiva : Panel
    {
        public double LarguraMinima = 320;
        public double Espaco = 16;
        public int MaxColunas = 4;

        int Colunas(double largura)
        {
            if (double.IsInfinity(largura) || largura <= 0) return 1;
            int n = (int)((largura + Espaco) / (LarguraMinima + Espaco));
            return Math.Max(1, Math.Min(MaxColunas, n));
        }

        List<UIElement> Visiveis() { return InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList(); }

        protected override Size MeasureOverride(Size disponivel)
        {
            int cols = Colunas(disponivel.Width);
            double largura = double.IsInfinity(disponivel.Width) ? LarguraMinima : disponivel.Width;
            double w = Math.Max(0, (largura - Espaco * (cols - 1)) / cols);
            var itens = Visiveis();
            double total = 0;
            for (int r = 0; r < itens.Count; r += cols)
            {
                double h = 0;
                for (int k = r; k < Math.Min(itens.Count, r + cols); k++)
                {
                    itens[k].Measure(new Size(w, double.PositiveInfinity));
                    h = Math.Max(h, itens[k].DesiredSize.Height);
                }
                total += h + (r + cols < itens.Count ? Espaco : 0);
            }
            foreach (UIElement c in InternalChildren)
                if (c.Visibility == Visibility.Collapsed) c.Measure(new Size(0, 0));
            return new Size(largura, total);
        }

        protected override Size ArrangeOverride(Size final)
        {
            int cols = Colunas(final.Width);
            double w = Math.Max(0, (final.Width - Espaco * (cols - 1)) / cols);
            var itens = Visiveis();
            double y = 0;
            for (int r = 0; r < itens.Count; r += cols)
            {
                double h = 0;
                for (int k = r; k < Math.Min(itens.Count, r + cols); k++) h = Math.Max(h, itens[k].DesiredSize.Height);
                for (int k = r; k < Math.Min(itens.Count, r + cols); k++)
                    itens[k].Arrange(new Rect((k - r) * (w + Espaco), y, w, h));
                y += h + Espaco;
            }
            return final;
        }
    }

    // Circulo girando para "carregando"
    public class Girando : Grid
    {
        public Girando(double tamanho)
        {
            Width = tamanho; Height = tamanho;
            var trilho = new Ellipse();
            trilho.Stroke = U.Cor("Chip"); trilho.StrokeThickness = Math.Max(2, tamanho / 10);
            Children.Add(trilho);
            double r = tamanho / 2 - trilho.StrokeThickness / 2;
            var arco = new Path();
            arco.Stroke = U.Cor("Secundaria"); arco.StrokeThickness = trilho.StrokeThickness;
            arco.StrokeStartLineCap = PenLineCap.Round; arco.StrokeEndLineCap = PenLineCap.Round;
            var fig = new PathFigure();
            fig.StartPoint = new Point(tamanho / 2, tamanho / 2 - r);
            fig.Segments.Add(new ArcSegment(new Point(tamanho / 2 + r, tamanho / 2), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
            var geo = new PathGeometry(); geo.Figures.Add(fig);
            arco.Data = geo;
            var giro = new RotateTransform(0, tamanho / 2, tamanho / 2);
            arco.RenderTransform = giro;
            Children.Add(arco);
            if (SystemParameters.ClientAreaAnimation)
            {
                var anim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9));
                anim.RepeatBehavior = RepeatBehavior.Forever;
                giro.BeginAnimation(RotateTransform.AngleProperty, anim);
            }
            AutomationProperties.SetName(this, "Carregando");
        }
    }

    // Anel de progresso (x de y)
    public class Anel : Grid
    {
        public Anel(double tamanho, double fracao, string texto, string legenda)
        {
            Width = tamanho; Height = tamanho;
            double espessura = tamanho / 11;
            var trilho = new Ellipse();
            trilho.Stroke = U.Cor("Chip"); trilho.StrokeThickness = espessura;
            Children.Add(trilho);
            double r = tamanho / 2 - espessura / 2, c = tamanho / 2;
            fracao = Math.Max(0, Math.Min(1, fracao));
            if (fracao >= 0.999)
            {
                var cheio = new Ellipse();
                cheio.Stroke = U.Cor("Ligado"); cheio.StrokeThickness = espessura;
                Children.Add(cheio);
            }
            else if (fracao > 0)
            {
                double ang = fracao * 2 * Math.PI;
                var fim = new Point(c + r * Math.Sin(ang), c - r * Math.Cos(ang));
                var fig = new PathFigure();
                fig.StartPoint = new Point(c, c - r);
                fig.Segments.Add(new ArcSegment(fim, new Size(r, r), 0, fracao > 0.5, SweepDirection.Clockwise, true));
                var geo = new PathGeometry(); geo.Figures.Add(fig);
                var arco = new Path();
                arco.Data = geo; arco.Stroke = U.Cor("Ligado"); arco.StrokeThickness = espessura;
                arco.StrokeStartLineCap = PenLineCap.Round; arco.StrokeEndLineCap = PenLineCap.Round;
                Children.Add(arco);
            }
            var meio = new StackPanel();
            meio.VerticalAlignment = VerticalAlignment.Center; meio.HorizontalAlignment = HorizontalAlignment.Center;
            var t = U.Texto(texto, "TxtNumero"); t.FontSize = tamanho / 4.2; t.HorizontalAlignment = HorizontalAlignment.Center;
            meio.Children.Add(t);
            if (legenda != null)
            {
                var l = U.Texto(legenda, "TxtLegenda"); l.HorizontalAlignment = HorizontalAlignment.Center;
                meio.Children.Add(l);
            }
            Children.Add(meio);
        }
    }
}

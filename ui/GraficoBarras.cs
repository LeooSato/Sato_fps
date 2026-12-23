using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    public class Barra
    {
        public double Valor;
        public string Cor = "#8B5CF6";
        public string Rotulo;       // embaixo (so aparece se couber e se for diferente do anterior)
        public string Dica;         // ao passar o mouse ou com as setas do teclado
    }

    // Uma barra por item, a partir do zero, com dica ao passar o mouse. Uma escala so.
    public class GraficoBarras : FrameworkElement
    {
        readonly List<Barra> itens;
        readonly string unidade;
        readonly ToolTip dica = new ToolTip();
        int marcada = -1;
        const double Esquerda = 40, Embaixo = 22, Cima = 8;

        public GraficoBarras(List<Barra> itens, string unidade, string nome)
        {
            this.itens = itens; this.unidade = unidade;
            Height = 190; Focusable = true; SnapsToDevicePixels = true;
            FocusVisualStyle = U.Estilo("FocoVisivel");
            AutomationProperties.SetName(this, nome);
            dica.Placement = PlacementMode.Relative; dica.PlacementTarget = this;
            Unloaded += (s, e) => dica.IsOpen = false;
        }

        // Passo redondo (1, 2 ou 5 vezes uma potencia de 10) que da de 3 a 5 linhas
        public static double Passo(double maximo)
        {
            if (maximo <= 0) return 1;
            double bruto = maximo / 4, p = Math.Pow(10, Math.Floor(Math.Log10(bruto)));
            foreach (double m in new[] { 1.0, 2, 2.5, 5, 10 }) if (m * p >= bruto) return m * p;
            return 10 * p;
        }

        public static FormattedText Escrito(Visual v, string texto, double tamanho, Brush cor)
        {
            var t = new FormattedText(texto, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Variable Text, Segoe UI"), tamanho, cor,
                                      VisualTreeHelper.GetDpi(v).PixelsPerDip);
            return t;
        }

        double Fatia { get { return itens.Count == 0 ? 0 : (ActualWidth - Esquerda) / itens.Count; } }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 80 || itens.Count == 0) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));       // para o mouse valer na area toda
            double maior = itens.Max(i => i.Valor), passo = Passo(maior), topo = Math.Ceiling(maior / passo) * passo, area = h - Embaixo - Cima;
            var grade = new Pen(U.Cor("Borda"), 1); grade.Freeze();
            for (double v = 0; v <= topo + passo / 2; v += passo)
            {
                double y = Math.Round(Cima + area - v / topo * area) + 0.5;
                dc.DrawLine(grade, new Point(Esquerda, y), new Point(w, y));
                var t = Escrito(this, v.ToString("0.##", CultureInfo.CurrentCulture), 11, U.Cor("TextoSec"));
                dc.DrawText(t, new Point(Esquerda - 8 - t.Width, y - t.Height / 2));
            }
            double fatia = Fatia, larg = Math.Max(2, Math.Min(24, fatia - 2));
            double livre = Esquerda; string ultimo = null;
            for (int i = 0; i < itens.Count; i++)
            {
                Barra b = itens[i];
                double x = Esquerda + i * fatia + (fatia - larg) / 2, y = Cima + area - b.Valor / topo * area, alt = Math.Max(1, Cima + area - y), r = Math.Min(4, Math.Min(larg / 2, alt));
                var g = new StreamGeometry();
                using (StreamGeometryContext c = g.Open())
                {
                    c.BeginFigure(new Point(x, y + alt), true, true);
                    c.LineTo(new Point(x, y + r), true, false);
                    c.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                    c.LineTo(new Point(x + larg - r, y), true, false);
                    c.ArcTo(new Point(x + larg, y + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                    c.LineTo(new Point(x + larg, y + alt), true, false);
                }
                g.Freeze();
                if (marcada >= 0 && marcada != i) dc.PushOpacity(0.45);
                dc.DrawGeometry(U.Hex(b.Cor), null, g);
                if (marcada >= 0 && marcada != i) dc.Pop();
                if (b.Rotulo != null && b.Rotulo != ultimo)
                {
                    var t = Escrito(this, b.Rotulo, 11, U.Cor("TextoSec"));
                    double tx = Esquerda + i * fatia;
                    if (tx >= livre && tx + t.Width <= w) { dc.DrawText(t, new Point(tx, h - Embaixo + 6)); livre = tx + t.Width + 12; }
                    ultimo = b.Rotulo;
                }
            }
        }

        void Marca(int i)
        {
            if (i == marcada) return;
            marcada = i;
            if (i < 0) dica.IsOpen = false;
            else
            {
                dica.Content = itens[i].Dica ?? itens[i].Valor.ToString("0.#") + " " + unidade;
                dica.IsOpen = false;
                dica.HorizontalOffset = Esquerda + (i + 0.5) * Fatia + 12; dica.VerticalOffset = Cima;
                dica.IsOpen = true;
            }
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            double x = e.GetPosition(this).X - Esquerda;
            Marca(x < 0 || Fatia <= 0 ? -1 : Math.Min(itens.Count - 1, (int)(x / Fatia)));
        }

        protected override void OnMouseLeave(MouseEventArgs e) { Marca(-1); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { Marca(-1); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key != Key.Left && e.Key != Key.Right) return;
            int i = marcada < 0 ? itens.Count - 1 : marcada + (e.Key == Key.Left ? -1 : 1);
            Marca(Math.Max(0, Math.Min(itens.Count - 1, i)));
            e.Handled = true;
        }
    }
}

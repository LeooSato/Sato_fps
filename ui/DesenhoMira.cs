using System;
using System.Windows;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    // Desenho aproximado da mira do CS2, no tamanho que ela teria na tela da pessoa, ampliado
    public class DesenhoMira : FrameworkElement
    {
        readonly Mira m;
        readonly double escala, zoom;

        // alturaTela: altura da resolucao em que ela vai ser usada (o jogo ajusta a mira para ela)
        public DesenhoMira(Mira mira, int alturaTela, double zoom)
        {
            m = mira; this.zoom = zoom; escala = Escala(mira, alturaTela);
            SnapsToDevicePixels = true;
        }

        static double Escala(Mira m, int alturaTela) { return alturaTela > 0 && m.Altura > 0 ? (double)alturaTela / m.Altura : 1; }

        // A maior ampliacao em que a mira cabe no quadro
        public static double Zoom(Mira m, int alturaTela, double lado)
        {
            double e = Escala(m, alturaTela), raio = Px(m.Tamanho, e, 0) + Math.Abs(Px(m.Espaco, e, 0)) + Px(m.Espessura, e, 1) + 2;
            return Math.Max(1, Math.Min(8, Math.Floor(lado / 2 * 0.85 / raio)));
        }

        static double Px(double v, double escala, double minimo) { return Math.Max(minimo, Math.Round(v * escala)); }

        static Brush Tinta(int r, int g, int b, int a)
        {
            var t = new SolidColorBrush(Color.FromArgb((byte)a, (byte)r, (byte)g, (byte)b));
            t.Freeze();
            return t;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            var fundo = new LinearGradientBrush(Color.FromRgb(0x5A, 0x60, 0x66), Color.FromRgb(0x34, 0x38, 0x3E), 90);
            var quadro = new RectangleGeometry(new Rect(0, 0, w, h), 10, 10);
            dc.DrawGeometry(fundo, null, quadro);
            dc.PushClip(quadro);
            dc.PushTransform(new TranslateTransform(Math.Round(w / 2), Math.Round(h / 2)));

            Brush cor = Tinta(m.R, m.G, m.B, m.A), contorno = Tinta(m.ContornoR, m.ContornoG, m.ContornoB, m.ContornoA);
            double t = Px(m.Espessura, escala, 1) * zoom, l = Px(m.Tamanho, escala, 0) * zoom, e = Math.Round(m.Espaco * escala) * zoom;
            double comeco = t / 2 + e;
            bool roda = m.Estilo == 1 || m.Estilo == 3, partes = m.Estilo == 7 || m.Estilo == 9;
            if (roda || partes)
            {
                double raio = Math.Max(t, l + e);
                if (m.Contorno > 0) dc.DrawEllipse(null, new Pen(contorno, t + 2 * zoom), new Point(0, 0), raio, raio);
                var p = new Pen(cor, t);
                if (roda) dc.DrawEllipse(null, p, new Point(0, 0), raio, raio);
                else for (int i = 0; i < 4; i++)
                {
                    double a0 = (i * 90 + 15) * Math.PI / 180, a1 = (i * 90 + 75) * Math.PI / 180;
                    var g = new StreamGeometry();
                    using (StreamGeometryContext c = g.Open())
                    {
                        c.BeginFigure(new Point(raio * Math.Cos(a0), raio * Math.Sin(a0)), false, false);
                        c.ArcTo(new Point(raio * Math.Cos(a1), raio * Math.Sin(a1)), new Size(raio, raio), 0, false, SweepDirection.Clockwise, true, false);
                    }
                    dc.DrawGeometry(null, p, g);
                }
            }
            else if (m.Estilo == 8)
            {
                double lado = Math.Max(t, l + e);
                var r = new Rect(-lado, -lado, 2 * lado, 2 * lado);
                if (m.Contorno > 0) dc.DrawRectangle(null, new Pen(contorno, t + 2 * zoom), r);
                dc.DrawRectangle(null, new Pen(cor, t), r);
            }
            else if (m.Estilo != 6 && l > 0)
            {
                Barra(dc, new Rect(comeco, -t / 2, l, t), cor, contorno);
                Barra(dc, new Rect(-comeco - l, -t / 2, l, t), cor, contorno);
                Barra(dc, new Rect(-t / 2, comeco, t, l), cor, contorno);
                if (!m.T) Barra(dc, new Rect(-t / 2, -comeco - l, t, l), cor, contorno);
            }
            if (m.Ponto || m.Estilo == 6) Barra(dc, new Rect(-t / 2, -t / 2, t, t), cor, contorno);
            dc.Pop();
            dc.Pop();
        }

        void Barra(DrawingContext dc, Rect r, Brush cor, Brush contorno)
        {
            if (m.Contorno == 1) dc.DrawRectangle(contorno, null, new Rect(r.X - zoom, r.Y - zoom, r.Width + 2 * zoom, r.Height + 2 * zoom));
            else if (m.Contorno == 2) dc.DrawRectangle(contorno, null, new Rect(r.X, r.Y, r.Width + zoom, r.Height + zoom));
            dc.DrawRectangle(cor, null, r);
        }
    }
}

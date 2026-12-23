using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    public class SerieLinha
    {
        public string Nome;             // como aparece na dica
        public Brush Cor;
        public double[] T;              // segundos, em ordem
        public float[] V;               // NaN = sem leitura
        public bool[] Marca;            // pontos com destaque (engasgos); pode ser null
    }

    // A linha do tempo que varios graficos dividem: o mouse em um mostra o mesmo instante em todos
    public class LinhaDoTempo
    {
        public readonly double Duracao;
        public double? Agora;
        public GraficoLinha Dono;       // onde esta o mouse: so ele escreve a hora
        public readonly List<GraficoLinha> Graficos = new List<GraficoLinha>();
        public LinhaDoTempo(double duracao) { Duracao = Math.Max(1, duracao); }
        public void Mostra(double? t, GraficoLinha dono)
        {
            Agora = t == null ? t : Math.Max(0, Math.Min(Duracao, t.Value)); Dono = dono;
            foreach (GraficoLinha g in Graficos) g.DesenhaDica();
        }
    }

    // Grafico de linha no tempo. Com mais pontos do que pixels, cada coluna da tela mostra o maior valor dela:
    // um engasgo de um quadro so aparece mesmo no meio de centenas de milhares.
    public class GraficoLinha : FrameworkElement
    {
        const double Esquerda = 46, Direita = 12, Cima = 8;
        readonly LinhaDoTempo tempo;
        readonly SerieLinha[] series;
        readonly DrawingVisual sobre = new DrawingVisual();     // cruz e dica: redesenham sem refazer o grafico
        readonly double teto;
        readonly double[] marcas;
        readonly bool eixo;
        public string Unidade = "";
        public double Buraco = 5;                               // segundos sem ponto que interrompem a linha
        public Func<double, string> Formata = v => v.ToString("0");
        public Func<int, int, List<string[]>> Dica;             // pontos [de, ate) da primeira serie -> { valor, nome }; null = a de sempre

        // maximo: topo da escala. O que passar dele encosta no topo. eixoDoTempo: escreve as horas embaixo
        public GraficoLinha(LinhaDoTempo t, double altura, double maximo, bool eixoDoTempo, params SerieLinha[] s)
        {
            tempo = t; series = s; eixo = eixoDoTempo;
            marcas = Escala(Math.Max(maximo, 0.001), altura > 150 ? 5 : 3);
            teto = marcas[marcas.Length - 1];
            Height = altura + Cima + (eixo ? 24 : 8);
            ClipToBounds = false;
            Cursor = Cursors.Cross;
            AddVisualChild(sobre);
            t.Graficos.Add(this);
        }

        // 0 ate o primeiro numero redondo que cobre o maximo, em no maximo "partes" passos
        public static double[] Escala(double maximo, int partes)
        {
            double bruto = maximo / partes, dez = Math.Pow(10, Math.Floor(Math.Log10(bruto)));
            double passo = new[] { 1, 2, 2.5, 5, 10 }.Select(m => m * dez).First(p => p >= bruto * 0.9999);
            int n = (int)Math.Ceiling(maximo / passo - 0.0001);
            return Enumerable.Range(0, n + 1).Select(i => i * passo).ToArray();
        }

        public static string ComUnidade(string valor, string unidade) { return valor + (unidade == "%" || unidade == "" ? "" : " ") + unidade; }

        public static string Hora(double segundos)
        {
            int s = (int)segundos;
            return (s >= 3600 ? s / 3600 + ":" + (s / 60 % 60).ToString("00") : (s / 60).ToString()) + ":" + (s % 60).ToString("00");
        }

        double LarguraUtil { get { return Math.Max(1, ActualWidth - Esquerda - Direita); } }
        double AlturaUtil { get { return Math.Max(1, ActualHeight - Cima - (eixo ? 24 : 8)); } }
        double X(double t) { return Esquerda + t / tempo.Duracao * LarguraUtil; }
        double Y(double v) { return Cima + AlturaUtil * (1 - Math.Max(0, Math.Min(1, v / teto))); }

        protected override int VisualChildrenCount { get { return 1; } }
        protected override Visual GetVisualChild(int i) { return sobre; }
        protected override AutomationPeer OnCreateAutomationPeer() { return new FrameworkElementAutomationPeer(this); }
        protected override Size MeasureOverride(Size d) { return new Size(double.IsInfinity(d.Width) ? 600 : d.Width, Height); }

        FormattedText Texto(string t, double tamanho, Brush cor, bool forte)
        {
            var f = new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface((FontFamily)U.R("Fonte"), FontStyles.Normal, forte ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                tamanho, cor, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            f.SetNumberSubstitution(new NumberSubstitution());
            return f;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, base0 = Cima + AlturaUtil;
            if (w < Esquerda + Direita + 10) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));      // para o mouse pegar no vazio
            var fina = new Pen(U.Cor("Borda"), 1); fina.Freeze();
            foreach (double m in marcas)
            {
                double y = Math.Round(Y(m)) + 0.5;
                dc.DrawLine(fina, new Point(Esquerda, y), new Point(w - Direita, y));
                FormattedText r = Texto(m.ToString(teto >= 10 ? "0.#" : "0.##"), 12, U.Cor("TextoSec"), false);
                dc.DrawText(r, new Point(Esquerda - 8 - r.Width, y - r.Height / 2));
            }
            double passo = new double[] { 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200, 14400 }.FirstOrDefault(p => p / tempo.Duracao * LarguraUtil >= 72);
            for (double t = 0; passo > 0 && t <= tempo.Duracao; t += passo)
            {
                double x = Math.Round(X(t)) + 0.5;
                if (t > 0) dc.DrawLine(fina, new Point(x, Cima), new Point(x, base0));
                if (!eixo) continue;
                FormattedText r = Texto(Hora(t), 12, U.Cor("TextoSec"), false);
                dc.DrawText(r, new Point(Math.Min(x - (t == 0 ? 0 : r.Width / 2), w - r.Width), base0 + 6));
            }
            foreach (SerieLinha s in series) Linha(dc, s);
            foreach (SerieLinha s in series) if (s.Marca != null) Marcas(dc, s);
            DesenhaDica();
        }

        // Posicao na serie do primeiro ponto com tempo >= t
        static int Acha(double[] t, double quando)
        {
            int i = Array.BinarySearch(t, quando);
            if (i < 0) return ~i;
            while (i > 0 && t[i - 1] >= quando) i--;
            return i;
        }

        void Linha(DrawingContext dc, SerieLinha s)
        {
            if (s.T.Length == 0) return;
            var geo = new StreamGeometry();
            bool denso = s.T.Length > 2 * LarguraUtil;
            using (StreamGeometryContext g = geo.Open())
            {
                bool aberta = false; double anterior = double.MinValue;
                if (!denso)
                {
                    for (int i = 0; i < s.T.Length; i++)
                    {
                        if (float.IsNaN(s.V[i])) { aberta = false; continue; }
                        Ponto(g, new Point(X(s.T[i]), Y(s.V[i])), aberta && s.T[i] - anterior <= Buraco);
                        aberta = true; anterior = s.T[i];
                    }
                }
                else
                {
                    int cols = (int)LarguraUtil, i = 0;
                    for (int c = 0; c < cols && i < s.T.Length; c++)
                    {
                        double ate = (c + 1) * tempo.Duracao / cols, primeiro = double.NaN; float maior = float.NaN;
                        for (; i < s.T.Length && (s.T[i] < ate || c == cols - 1); i++)
                        {
                            if (float.IsNaN(s.V[i])) continue;
                            if (double.IsNaN(primeiro)) primeiro = s.T[i];
                            if (!(s.V[i] <= maior)) maior = s.V[i];
                        }
                        if (float.IsNaN(maior)) continue;
                        Ponto(g, new Point(Esquerda + c + 0.5, Y(maior)), aberta && primeiro - anterior <= Buraco);
                        aberta = true; anterior = s.T[i - 1];
                    }
                }
            }
            geo.Freeze();
            var caneta = new Pen(s.Cor, denso ? 1.5 : 2);
            caneta.LineJoin = PenLineJoin.Round; caneta.StartLineCap = caneta.EndLineCap = PenLineCap.Round;
            caneta.Freeze();
            dc.DrawGeometry(null, caneta, geo);
        }

        static void Ponto(StreamGeometryContext g, Point p, bool continua)
        {
            if (continua) g.LineTo(p, true, true);
            else { g.BeginFigure(p, false, false); g.LineTo(p, true, true); }      // um ponto sozinho tambem aparece
        }

        // Um circulo por coluna, no pior ponto marcado dela
        void Marcas(DrawingContext dc, SerieLinha s)
        {
            var piores = new Dictionary<int, int>();
            for (int i = 0; i < s.T.Length; i++)
            {
                if (!s.Marca[i]) continue;
                int c = (int)(X(s.T[i]) / 3), j;
                if (!piores.TryGetValue(c, out j) || s.V[i] > s.V[j]) piores[c] = i;
            }
            foreach (int i in piores.Values) Circulo(dc, new Point(X(s.T[i]), Y(s.V[i])), U.Hex(CorMarca));
        }

        public const string CorLinha = "#8B5CF6", CorMarca = "#F43F5E";     // validadas juntas sobre a cor do cartao

        static void Circulo(DrawingContext dc, Point p, Brush cor)
        {
            dc.DrawEllipse(U.Cor("Cartao"), null, p, 6, 6);
            dc.DrawEllipse(cor, null, p, 4, 4);
        }

        // ---- mouse e teclado ----
        protected override void OnMouseMove(MouseEventArgs e)
        {
            tempo.Mostra((e.GetPosition(this).X - Esquerda) / LarguraUtil * tempo.Duracao, this);
        }

        protected override void OnMouseLeave(MouseEventArgs e) { tempo.Mostra(null, null); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (Focusable) Focus(); }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { if (tempo.Agora == null) tempo.Mostra(0, this); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { if (!IsMouseOver) tempo.Mostra(null, null); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            double passo = Math.Max(1, tempo.Duracao / LarguraUtil) * ((Keyboard.Modifiers & ModifierKeys.Control) != 0 ? 10 : 1), t = tempo.Agora ?? 0;
            switch (e.Key)
            {
                case Key.Left: tempo.Mostra(t - passo, this); break;
                case Key.Right: tempo.Mostra(t + passo, this); break;
                case Key.Home: tempo.Mostra(0, this); break;
                case Key.End: tempo.Mostra(tempo.Duracao, this); break;
                case Key.Escape: tempo.Mostra(null, null); break;
                default: return;
            }
            e.Handled = true;
        }

        // Pontos da serie no instante t: uma coluna de pixel quando ha muitos, ou o mais proximo. { 0, 0 } = nada ali
        int[] Pontos(SerieLinha s, double t)
        {
            double meia = tempo.Duracao / LarguraUtil / 2;
            int de = Acha(s.T, t - meia), ate = Acha(s.T, t + meia);
            if (ate > de) return new[] { de, ate };
            int perto = de >= s.T.Length ? s.T.Length - 1 : de > 0 && t - s.T[de - 1] < s.T[de] - t ? de - 1 : de;
            return perto < 0 || Math.Abs(s.T[perto] - t) > Buraco / 2 ? new[] { 0, 0 } : new[] { perto, perto + 1 };
        }

        public void DesenhaDica()
        {
            using (DrawingContext dc = sobre.RenderOpen())
            {
                if (tempo.Agora == null || ActualWidth < Esquerda + Direita + 10) return;
                double t = tempo.Agora.Value, x = Math.Round(X(t)) + 0.5;
                var risco = new Pen(U.Cor("TextoSec"), 1); risco.Freeze();
                dc.DrawLine(risco, new Point(x, Cima), new Point(x, Cima + AlturaUtil));
                var linhas = new List<FormattedText[]>(); var cores = new List<Brush>();
                foreach (SerieLinha s in series)
                {
                    int[] p = Pontos(s, t);
                    float maior = float.NaN; bool marcado = false;
                    for (int i = p[0]; i < p[1]; i++) { if (!(s.V[i] <= maior) && !float.IsNaN(s.V[i])) maior = s.V[i]; marcado |= s.Marca != null && s.Marca[i]; }
                    if (float.IsNaN(maior)) continue;
                    Circulo(dc, new Point(x, Y(maior)), marcado ? U.Hex(CorMarca) : s.Cor);
                    List<string[]> textos = Dica != null && s == series[0] ? Dica(p[0], p[1]) : new List<string[]> { new[] { ComUnidade(Formata(maior), Unidade), s.Nome } };
                    foreach (string[] l in textos)
                    {
                        linhas.Add(new[] { Texto(l[0], 13, U.Cor("Texto"), true), Texto(l[1], 12, U.Cor("TextoSec"), false) });
                        cores.Add(series.Length > 1 ? s.Cor : null);
                    }
                }
                FormattedText hora = tempo.Dono == this ? Texto(Hora(t) + (linhas.Count == 0 ? "  fora do jogo" : ""), 12, U.Cor("TextoSec"), false) : null;
                if (linhas.Count == 0 && hora == null) return;
                double chave = cores.Any(c => c != null) ? 18 : 0;
                double wt = Math.Max(hora == null ? 0 : hora.Width, linhas.Count == 0 ? 0 : linhas.Max(l => l[0].Width + (l[1].Text.Length == 0 ? 0 : 8 + l[1].Width)) + chave) + 20;
                double ht = 12 + linhas.Count * 19 + (hora == null ? 0 : 18);
                double bx = x + 12 + wt > ActualWidth ? x - 12 - wt : x + 12, by = Math.Max(0, Cima + (AlturaUtil - ht) / 2);
                if (AlturaUtil > 150) by = Cima + 8;
                var borda = new Pen(U.Cor("BordaForte"), 1); borda.Freeze();
                dc.DrawRoundedRectangle(U.Cor("Chip"), borda, new Rect(Math.Round(bx) + 0.5, Math.Round(by) + 0.5, Math.Round(wt), ht), 8, 8);
                double y = by + 6;
                if (hora != null) { dc.DrawText(hora, new Point(bx + 10, y)); y += 18; }
                for (int i = 0; i < linhas.Count; i++, y += 19)
                {
                    if (cores[i] != null) dc.DrawRoundedRectangle(cores[i], null, new Rect(bx + 10, y + 8, 12, 3), 1.5, 1.5);
                    dc.DrawText(linhas[i][0], new Point(bx + 10 + chave, y));
                    dc.DrawText(linhas[i][1], new Point(bx + 10 + chave + linhas[i][0].Width + 8, y + 1.5));
                }
            }
        }
    }
}

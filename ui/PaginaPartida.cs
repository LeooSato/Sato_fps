using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Sato_fps.Ui
{
    // Uma partida medida: numeros, grafico do tempo de quadro, sensores, quem limita e o detetive
    public class PaginaPartida : Pagina
    {
        public override string Id { get { return "partida"; } }
        public override string Nome { get { return "Partida"; } }
        public override string Icone { get { return Icones.Grafico; } }
        public override string Grupo { get { return "Jogar"; } }
        public override string Dentro { get { return "fps"; } }

        public string Arquivo;                  // qual abrir
        public Partida Exemplo;                 // so no modo --capturas: uma partida inventada, com aviso na tela
        public LinhaDoTempo Tempo;              // da ultima montagem (as capturas simulam o mouse)
        Partida aberta;

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            var voltar = U.Botao("Medir FPS", "BtnFantasma", Icones.Voltar, () => P.Vai("fps"));
            voltar.HorizontalAlignment = HorizontalAlignment.Left;
            voltar.Margin = new Thickness(-12, 0, 0, 4); voltar.Padding = new Thickness(12, 6, 12, 6); voltar.MinHeight = 32;
            AutomationProperties.SetName(voltar, "Voltar para Medir FPS");
            raiz.Children.Add(voltar);
            var lugar = new ContentControl(); lugar.Focusable = false;
            lugar.Content = U.Cartao(U.Carregando("Abrindo a partida..."));
            raiz.Children.Add(lugar);
            Pronta = Abre(lugar);
            return raiz;
        }

        async Task Abre(ContentControl lugar)
        {
            string arq = Arquivo; Partida p = Exemplo, exemplo = Exemplo;
            try { if (p == null && arq != null) p = await Task.Run(() => Partida.Le(arq)); }
            catch (Exception e)
            {
                lugar.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para abrir esta partida", e is FileNotFoundException || e is DirectoryNotFoundException ? "O arquivo não existe mais. O app guarda só as mais novas." : Sistema.Explica(e)));
                return;
            }
            if (p == null) { lugar.Content = U.Cartao(U.Vazio(Icones.Grafico, "Nenhuma partida escolhida", "Volte para Medir FPS e escolha uma da lista.")); return; }
            aberta = p;
            var salvar = U.Botao("Salvar imagem", "BtnPrimario", Icones.Salvar, SalvaImagem);
            salvar.ToolTip = "Guarda esta tela em um PNG, sem a sua nota e sem nada que identifique você.";
            string nota = p.Resumo.Nota;
            lugar.Content = U.Pilha(U.Cabecalho(p.Resumo.Jogo, Legenda(p.Resumo) + (string.IsNullOrEmpty(nota) ? "" : "\nNota: " + nota), salvar), Corpo(p, exemplo != null, out Tempo));
        }

        static string Legenda(ResumoPartida r)
        {
            var l = new List<string> { r.Data.ToString("dd/MM/yyyy 'às' HH:mm") };
            foreach (string s in new[] { r.Placa, r.Processador, r.Oc }) if (!string.IsNullOrEmpty(s)) l.Add(s);
            return string.Join("  ·  ", l);
        }

        // ---- o que aparece na tela e na imagem ----
        static StackPanel Corpo(Partida p, bool exemplo, out LinhaDoTempo tempo)
        {
            ResumoPartida r = p.Resumo;
            var tudo = new StackPanel();
            if (exemplo)
                tudo.Children.Add(U.M(U.Faixa("ambar", Icones.Info, "Exemplo", "Esta partida é inventada, só para mostrar como a tela fica. Nada aqui foi medido.", null), 0, 0, 0, 16));

            var numeros = new GradeResponsiva { LarguraMinima = 112, MaxColunas = 6, Espaco = 16 };
            numeros.Children.Add(Numero(r.Media.ToString("0"), "FPS médio", "Quadros mostrados dividido pelo tempo."));
            numeros.Children.Add(Numero(r.Low1.ToString("0"), "1% low", "99% dos quadros foram mais rápidos do que isto."));
            numeros.Children.Add(Numero(r.Pior1.ToString("0"), "média do 1% pior", "FPS médio contando só o 1% de quadros mais lentos."));
            numeros.Children.Add(Numero(r.Pior01.ToString("0"), "média do 0,1% pior", "FPS médio contando só o 0,1% de quadros mais lentos: os maiores engasgos."));
            numeros.Children.Add(Numero(r.Engasgo.ToString(r.Engasgo < 10 ? "0.0#" : "0") + "%", "tempo em engasgo", "Tempo em quadros que demoraram mais de 2,5 vezes os vizinhos e pelo menos 8 ms. Foram " + U.Plural(r.Engasgos, "quadro", "quadros") + "."));
            numeros.Children.Add(Numero(Duracao((int)r.Segundos), "de jogo", "Tempo com o jogo na tela. Alt-tab e carregamentos ficam de fora."));
            tudo.Children.Add(U.Cartao(numeros));
            if (r.Perdidos > r.Quadros / 100)
                tudo.Children.Add(U.M(U.Faixa("ambar", Icones.Aviso, "Medição incompleta", "O Windows descartou " + r.Perdidos + " eventos durante a partida. Os números podem estar um pouco errados.", null), 0, 16, 0, 0));

            var dupla = new GradeResponsiva { LarguraMinima = 340, MaxColunas = 2, Espaco = 16 };
            Limitador l = p.QuemLimita();
            dupla.Children.Add(U.Cartao(U.Pilha(U.Texto("Quem limita o FPS", "TxtLegenda"), U.M(U.Texto(l.Titulo, "TxtCartaoTitulo"), 0, 4, 0, 0), U.M(U.Texto(l.Texto, "TxtDescricao"), 0, 4, 0, 0),
                U.M(U.Texto("A regra: é a placa se ela passou metade do tempo ou mais em " + Partida.PlacaNoLimite + "% de uso. Se sobrou placa, é um limite de FPS quando ele fica parado no mesmo número, e o processador quando varia.", "TxtLegenda"), 0, 12, 0, 0))));
            dupla.Children.Add(U.Cartao(Detetive(p)));
            tudo.Children.Add(U.M(dupla, 0, 16, 0, 0));

            tempo = new LinhaDoTempo(p.Duracao);
            var g = new StackPanel();
            g.Children.Add(TempoDeQuadro(p, tempo));
            FrameworkElement sensores = Sensores(p, tempo);
            if (sensores != null) g.Children.Add(sensores);
            tudo.Children.Add(U.M(U.Cartao(g), 0, 16, 0, 0));
            return tudo;
        }

        // curto, para caber: 7 min 44 s, 32 min, 1 h 12 min
        static string Duracao(int s)
        {
            return s < 600 ? MedicoesUi.Duracao(s.ToString()) : s < 3600 ? s / 60 + " min" : s / 3600 + " h " + s / 60 % 60 + " min";
        }

        static FrameworkElement Numero(string valor, string rotulo, string dica)
        {
            var v = U.Texto(valor, "TxtNumero");
            v.FontSize = 24; v.TextWrapping = TextWrapping.NoWrap;
            var pilha = U.Pilha(v, U.Texto(rotulo, "TxtLegenda"));
            pilha.Background = Brushes.Transparent; pilha.ToolTip = dica;
            AutomationProperties.SetHelpText(pilha, dica);
            return pilha;
        }

        // ---- detetive ----
        static string Gasto(string recurso, double v)
        {
            string n = v.ToString(v < 0.095 ? "0.00" : v < 10 ? "0.0" : "0");
            if (recurso == "processador") return n + (v >= 2 ? " núcleos" : " núcleo") + " do processador";
            return n + " MB por segundo";
        }

        static StackPanel Detetive(Partida p)
        {
            var pilha = U.Pilha(U.Texto("Detetive de engasgos", "TxtLegenda"));
            int momentos = p.MomentosDeEngasgo();
            if (p.Resumo.Achados.Count > 0)
            {
                foreach (Achado a in p.Resumo.Achados)
                {
                    string verbo = a.Recurso == "processador" ? "gastou" : a.Recurso == "arquivos" ? "leu e gravou" : "pediu mais memória:";
                    pilha.Children.Add(U.M(U.Texto(a.Programa, "TxtCartaoTitulo"), 0, pilha.Children.Count == 1 ? 4 : 12, 0, 0));
                    pilha.Children.Add(U.M(U.Texto("Coincidiu com " + a.Vezes + " dos " + a.Momentos + " momentos de engasgo. Neles, " + verbo + " " + Gasto(a.Recurso, a.NoEngasgo) +
                        " em média. No resto da partida, " + Gasto(a.Recurso, a.Normal) + ".", "TxtDescricao"), 0, 4, 0, 0));
                }
                pilha.Children.Add(U.M(U.Texto("Coincidir não prova que é a causa. Para tirar a dúvida, feche o programa e meça de novo.", "TxtLegenda"), 0, 12, 0, 0));
                return pilha;
            }
            string titulo, texto;
            if (!p.Resumo.Comparou) { titulo = "Sem comparação"; texto = "Não deu para ler o que os outros programas gastavam nesta partida."; }
            else if (momentos < Sato_fps.Detetive.MinimoDeVezes)
            {
                titulo = momentos == 0 ? "Nenhum engasgo" : "Poucos engasgos";
                texto = momentos == 0 ? "Não houve o que comparar." : "Teve só " + U.Plural(momentos, "momento", "momentos") + " de engasgo. Para comparar com o que os outros programas faziam, precisa de " + Sato_fps.Detetive.MinimoDeVezes + " ou mais.";
            }
            else if (p.SegundosComEngasgo().Count(e => e == false) < Sato_fps.Detetive.MinimoNormais) { titulo = "Engasgou quase o tempo todo"; texto = "Faltaram segundos normais para comparar com os outros programas."; }
            else
            {
                titulo = "Nenhum programa se destacou";
                texto = "Nos " + momentos + " momentos de engasgo, nenhum outro programa gastou bem mais do que no resto da partida. Pode ser o próprio jogo, o driver ou algo que este método não enxerga.";
            }
            pilha.Children.Add(U.M(U.Texto(titulo, "TxtCartaoTitulo"), 0, 4, 0, 0));
            pilha.Children.Add(U.M(U.Texto(texto, "TxtDescricao"), 0, 4, 0, 0));
            return pilha;
        }

        // ---- graficos ----
        // as chaves de cor, lado a lado; a ultima encosta na borda direita
        static UIElement ChaveLinha(string cor, string texto)
        {
            var b = new Border { Width = 14, Height = 3, CornerRadius = new CornerRadius(1.5), Background = U.Hex(cor), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            return U.M(U.Linha(b, U.Texto(texto, "TxtLegenda")), 0, 0, 16, 0);
        }

        static UIElement ChavePonto(string cor, string texto)
        {
            var b = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = U.Hex(cor), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            return U.M(U.Linha(b, U.Texto(texto, "TxtLegenda")), 0, 0, 16, 0);
        }

        static Grid Titulo(string titulo, UIElement direita)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var t = U.Texto(titulo, "TxtCorpo"); t.FontWeight = FontWeights.SemiBold;
            g.Children.Add(t);
            var fe = (FrameworkElement)direita;
            var chaves = direita as WrapPanel;
            if (chaves != null) ((FrameworkElement)chaves.Children[chaves.Children.Count - 1]).Margin = new Thickness(0);
            fe.HorizontalAlignment = HorizontalAlignment.Right; fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(fe, 1);
            g.Children.Add(fe);
            return g;
        }

        // Topo do grafico: o maior quadro, ou bem acima do normal se um quadro so esmagaria o resto
        static double TopoDosQuadros(float[] ms)
        {
            if (ms.Length == 0) return 20;
            var ordem = (float[])ms.Clone(); Array.Sort(ordem);
            double maior = ordem[ordem.Length - 1], quase = ordem[(int)((ordem.Length - 1) * 0.9995)], normal = ordem[ordem.Length / 2];
            double topo = Math.Max(Math.Max(quase * 2, normal * 8), 20);
            return maior <= topo * 3 ? maior : topo;
        }

        static FrameworkElement TempoDeQuadro(Partida p, LinhaDoTempo tempo)
        {
            var s = new SerieLinha { Nome = "quadro mais lento", Cor = U.Hex(GraficoLinha.CorLinha), T = p.Fim, V = p.Ms, Marca = p.Travou };
            double topo = TopoDosQuadros(p.Ms);
            var g = new GraficoLinha(tempo, 220, topo, true, s) { Unidade = "ms", Buraco = 1.01, Focusable = true };
            g.FocusVisualStyle = U.Estilo("FocoVisivel");
            System.Windows.Input.KeyboardNavigation.SetIsTabStop(g, true);
            g.Dica = (de, ate) =>
            {
                var l = new List<string[]>();
                if (ate <= de) return l;
                double soma = 0; float maior = 0; int ruins = 0;
                for (int i = de; i < ate; i++) { soma += p.Ms[i]; maior = Math.Max(maior, p.Ms[i]); if (p.Travou[i]) ruins++; }
                l.Add(new[] { maior.ToString("0.0") + " ms", "o quadro mais lento" });
                if (ate - de > 1 && soma > 0) l.Add(new[] { (1000 * (ate - de) / soma).ToString("0") + " FPS", "média de " + (ate - de) + " quadros" });
                if (ruins > 0) l.Add(new[] { ruins.ToString(), ruins == 1 ? "engasgo" : "engasgos" });
                return l;
            };
            ResumoPartida r = p.Resumo;
            AutomationProperties.SetName(g, "Gráfico do tempo de quadro. Média " + r.Media.ToString("0") + " FPS, " + U.Plural(p.MomentosDeEngasgo(), "momento", "momentos") + " de engasgo. Use as setas para andar no tempo.");
            var chaves = U.Fluxo(ChaveLinha(GraficoLinha.CorLinha, "O quadro mais lento de cada instante"), ChavePonto(GraficoLinha.CorMarca, "Engasgo"));
            double escala = GraficoLinha.Escala(topo, 5).Last();
            int acima = p.Ms.Count(m => m > escala);
            string texto = "Quanto cada quadro demorou, em milissegundos. Linha baixa e lisa é jogo fluido." + (r.Media > 0 ? " A média foi " + (1000 / r.Media).ToString("0.0") + " ms." : "") +
                (acima > 0 ? " " + U.Plural(acima, "quadro passou", "quadros passaram") + " do topo do gráfico; o mais lento levou " + p.Ms.Max().ToString("0") + " ms." : "");
            return U.Pilha(Titulo("Tempo de quadro (ms)", chaves), U.M(U.Texto(texto, "TxtDescricao"), 0, 0, 0, 8), g);
        }

        // So os segundos com o jogo na tela: a media nao pode cair por causa de um alt-tab
        static string Resume(Partida p, float[] v, Func<double, string> f, string unidade, bool minimo)
        {
            bool?[] seg = p.SegundosComEngasgo();
            var bons = v.Where((x, i) => !float.IsNaN(x) && seg[i] != null).ToList();
            if (bons.Count == 0) return "sem leitura com o jogo na tela";
            return "média " + f(bons.Average(x => (double)x)) + ", " + (minimo ? "mínimo " + GraficoLinha.ComUnidade(f(bons.Min()), unidade) : "máximo " + GraficoLinha.ComUnidade(f(bons.Max()), unidade));
        }

        static FrameworkElement Sensores(Partida p, LinhaDoTempo tempo)
        {
            var graficos = new List<Func<bool, FrameworkElement>>();
            Func<double, string> inteiro = v => v.ToString("0"), gb = v => (v / 1024).ToString("0.0");
            float[] placa = p.Sensor(Sato_fps.Sensores.GpuUso), nucleo = p.Sensor(Sato_fps.Sensores.CpuNucleo);
            if (placa != null && nucleo != null)
                graficos.Add(eixo =>
                {
                    var a = new SerieLinha { Nome = "placa de vídeo", Cor = U.Hex(GraficoLinha.CorLinha), T = p.Tempos, V = placa };
                    var b = new SerieLinha { Nome = "núcleo mais ocupado", Cor = U.Hex(GraficoLinha.CorMarca), T = p.Tempos, V = nucleo };
                    var g = new GraficoLinha(tempo, 84, 100, eixo, a, b) { Unidade = "%" };
                    AutomationProperties.SetName(g, "Uso. Placa de vídeo: " + Resume(p, placa, inteiro, "%", false) + ". Núcleo mais ocupado: " + Resume(p, nucleo, inteiro, "%", false));
                    return U.Pilha(Titulo("Uso (%)", U.Fluxo(ChaveLinha(GraficoLinha.CorLinha, "Placa de vídeo: " + Resume(p, placa, inteiro, "%", false)),
                        ChaveLinha(GraficoLinha.CorMarca, "Núcleo mais ocupado: " + Resume(p, nucleo, inteiro, "%", false)))), g);
                });
            else { Um(graficos, p, tempo, Sato_fps.Sensores.GpuUso, "Uso da placa de vídeo (%)", "%", 100, 1, false); Um(graficos, p, tempo, Sato_fps.Sensores.CpuNucleo, "Núcleo mais ocupado do processador (%)", "%", 100, 1, false); }
            Um(graficos, p, tempo, Sato_fps.Sensores.CpuUso, "Uso do processador inteiro (%)", "%", 100, 1, false);
            Um(graficos, p, tempo, Sato_fps.Sensores.GpuTemp, "Temperatura da placa de vídeo (°C)", "°C", 0, 1, false);
            Um(graficos, p, tempo, Sato_fps.Sensores.GpuWatts, "Consumo da placa de vídeo (W)", "W", 0, 1, false);
            Um(graficos, p, tempo, Sato_fps.Sensores.GpuClock, "Velocidade da placa de vídeo (MHz)", "MHz", 0, 1, false);
            Um(graficos, p, tempo, Sato_fps.Sensores.CpuClock, "Velocidade do processador (MHz)", "MHz", 0, 1, true);
            Um(graficos, p, tempo, Sato_fps.Sensores.GpuMemoria, "Memória de vídeo usada (GB)", "GB", 0, 1024, false);
            Um(graficos, p, tempo, Sato_fps.Sensores.MemoriaLivre, "Memória livre do PC (GB)", "GB", 0, 1024, true);
            if (graficos.Count == 0) return null;
            var pilha = new StackPanel();
            for (int i = 0; i < graficos.Count; i++) { pilha.Children.Add(U.Divisor(12, 12)); pilha.Children.Add(graficos[i](i == graficos.Count - 1)); }
            return pilha;
        }

        static void Um(List<Func<bool, FrameworkElement>> graficos, Partida p, LinhaDoTempo tempo, int canal, string titulo, string unidade, double topo, float divide, bool minimo)
        {
            float[] v = p.Sensor(canal);
            if (v == null) return;
            graficos.Add(eixo =>
            {
                Func<double, string> f = x => x.ToString(divide > 1 ? "0.0" : "0");
                float[] y = divide == 1 ? v : v.Select(x => x / divide).ToArray();
                var g = new GraficoLinha(tempo, 60, topo > 0 ? topo : y.Where(x => !float.IsNaN(x)).Max(), eixo, new SerieLinha { Nome = "", Cor = U.Hex(GraficoLinha.CorLinha), T = p.Tempos, V = y });
                g.Unidade = unidade; g.Formata = f;
                string resumo = Resume(p, y, f, unidade, minimo);
                AutomationProperties.SetName(g, titulo + ": " + resumo);
                return U.Pilha(Titulo(titulo, U.Texto(resumo, "TxtLegenda")), g);
            });
        }

        // ---- imagem ----
        void SalvaImagem()
        {
            if (aberta == null) return;
            var d = new Microsoft.Win32.SaveFileDialog();
            d.Title = "Salvar imagem da partida";
            d.Filter = "Imagem PNG|*.png"; d.DefaultExt = ".png"; d.AddExtension = true; d.OverwritePrompt = true;
            string jogo = new string((aberta.Resumo.Jogo ?? "partida").Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
            d.FileName = "Sato_fps-" + jogo + "-" + aberta.Resumo.Data.ToString("yyyy-MM-dd-HHmm") + ".png";
            d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (d.ShowDialog(P.Janela) != true) return;
            try
            {
                Imagem(aberta, Exemplo != null, d.FileName);
                P.Avisa("Imagem salva: " + Path.GetFileName(d.FileName), "verde");
            }
            catch (Exception e) { P.Mostra(Resultado.Falha("A imagem não foi salva: " + Sistema.Explica(e))); }
        }

        // Monta a tela de novo, fora da janela, com largura fixa. Fica de fora a nota, que a pessoa escreveu e pode ter algo pessoal.
        public static void Imagem(Partida p, bool exemplo, string arquivo)
        {
            const double largura = 1080, escala = 1.5;
            LinhaDoTempo t;
            var pilha = U.Pilha(U.Cabecalho(p.Resumo.Jogo, Legenda(p.Resumo), null), Corpo(p, exemplo, out t),
                U.M(U.Texto("Feito com o Sato_fps " + Versao.Texto, "TxtLegenda"), 0, 16, 0, 0));
            var fundo = new Border { Background = U.Cor("Fundo"), Padding = new Thickness(32), Width = largura, Child = pilha };
            fundo.UseLayoutRounding = true; fundo.SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(fundo, TextFormattingMode.Ideal);
            System.Windows.Documents.TextElement.SetFontFamily(fundo, (FontFamily)U.R("Fonte"));
            System.Windows.Documents.TextElement.SetForeground(fundo, U.Cor("Texto"));
            fundo.Measure(new Size(largura, double.PositiveInfinity));
            fundo.Arrange(new Rect(fundo.DesiredSize));
            fundo.UpdateLayout();
            fundo.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.Loaded);
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(largura * escala), (int)Math.Ceiling(fundo.ActualHeight * escala), 96 * escala, 96 * escala, PixelFormats.Pbgra32);
            rtb.Render(fundo);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream f = File.Create(arquivo)) enc.Save(f);
        }
    }

    // Lista das partidas guardadas, na pagina Medir FPS
    public static class PartidasUi
    {
        const int DeInicio = 8;

        public static async Task Carrega(ContentControl lugar, List<ItemPartida> exemplos)
        {
            List<ItemPartida> l;
            try { l = exemplos ?? await Task.Run(() => Partida.Lista(Partida.Maximo)); }
            catch (Exception e) { lugar.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler as partidas", Sistema.Explica(e))); return; }
            Mostra(lugar, l, DeInicio);
        }

        static void Mostra(ContentControl lugar, List<ItemPartida> l, int quantas)
        {
            if (l.Count == 0)
            {
                lugar.Content = U.Cartao(U.Vazio(Icones.Grafico, "Nenhuma partida guardada", "Cada partida medida aparece aqui, com o gráfico dos engasgos, os sensores e o que os outros programas estavam fazendo."));
                return;
            }
            var tabela = new Grid();
            string[] cab = { "Data", "Jogo", "Duração", "FPS médio", "1% low", "Em engasgo", "" };
            for (int c = 0; c < cab.Length; c++) tabela.ColumnDefinitions.Add(new ColumnDefinition { Width = c == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            tabela.RowDefinitions.Add(new RowDefinition());
            for (int c = 0; c < cab.Length; c++) MedicoesUi.Celula(tabela, 0, c, cab[c], "TxtLegenda", c > 1);
            foreach (ItemPartida item in l.Take(quantas))
            {
                ResumoPartida r = item.Resumo;
                int n = tabela.RowDefinitions.Count, c = 0;
                tabela.RowDefinitions.Add(new RowDefinition());
                MedicoesUi.Celula(tabela, n, c++, r.Data.ToString("dd/MM/yyyy HH:mm"), "TxtDescricao", false);
                TextBlock jogo = MedicoesUi.Celula(tabela, n, c++, r.Jogo, "TxtCorpo", false);
                if (!string.IsNullOrEmpty(r.Nota)) { jogo.Text += "  ·  " + r.Nota; jogo.ToolTip = jogo.Text; }
                MedicoesUi.Celula(tabela, n, c++, MedicoesUi.Duracao(((int)r.Segundos).ToString()), "TxtDescricao", true);
                MedicoesUi.Celula(tabela, n, c++, r.Media.ToString("0"), "TxtCorpo", true).FontWeight = FontWeights.SemiBold;
                MedicoesUi.Celula(tabela, n, c++, r.Low1.ToString("0"), "TxtCorpo", true);
                MedicoesUi.Celula(tabela, n, c++, r.Engasgo.ToString("0.0#") + "%", "TxtDescricao", true);
                foreach (TextBlock t in tabela.Children.OfType<TextBlock>().Where(t => Grid.GetRow(t) == n)) t.VerticalAlignment = VerticalAlignment.Center;
                var abrir = U.Botao("Abrir", "BtnSecundario", null, () => Abre(item.Arquivo));
                abrir.MinHeight = 32; abrir.Padding = new Thickness(14, 4, 14, 4); abrir.Margin = new Thickness(16, 8, 0, 0);
                AutomationProperties.SetName(abrir, "Abrir a partida de " + r.Jogo + " de " + r.Data.ToString("dd/MM HH:mm"));
                Grid.SetRow(abrir, n); Grid.SetColumn(abrir, c);
                tabela.Children.Add(abrir);
            }
            var pilha = U.Pilha(tabela);
            if (l.Count > quantas)
            {
                var mais = U.Botao("Mostrar todas (" + l.Count + ")", "BtnFantasma", null, () => Mostra(lugar, l, l.Count));
                mais.HorizontalAlignment = HorizontalAlignment.Left; mais.Margin = new Thickness(-12, 12, 0, 0);
                pilha.Children.Add(mais);
            }
            lugar.Content = U.Cartao(pilha);
        }

        public static void Abre(string arquivo)
        {
            Principal p = Principal.Instancia;
            var pagina = p.Busca("partida") as PaginaPartida;
            if (pagina == null || arquivo == null) return;
            pagina.Arquivo = arquivo;
            p.Vai("partida");
        }

        // A partida que gerou esta linha da planilha: mesmo jogo, gravada na mesma hora
        public static string Da(LinhaMedicao m)
        {
            DateTime quando;
            if (!DateTime.TryParseExact(m.Data, "dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out quando)) return null;
            ItemPartida i = Partida.Lista(3).FirstOrDefault(x => x.Resumo.Jogo == m.Jogo && Math.Abs((File.GetLastWriteTime(x.Arquivo) - quando).TotalMinutes) < 2);
            return i == null ? null : i.Arquivo;
        }
    }
}

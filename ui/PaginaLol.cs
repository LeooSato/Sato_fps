using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Sato_fps.Ui
{
    // League of Legends: o historico que o proprio jogo guarda, comparacao de periodos, video e modo jogo
    public class PaginaLol : Pagina
    {
        public override string Id { get { return "lol"; } }
        public override string Nome { get { return "League of Legends"; } }
        public override string Icone { get { return Icones.Jogo; } }
        public override string Grupo { get { return "Jogar"; } }
        public override string Dentro { get { return "jogos"; } }

        public bool MostrarResultado;       // aberta pelo vigia quando o LoL fechou

        const string CorA = "#F43F5E", CorB = "#8B5CF6";

        LolInfo info;
        ContentControl lugarPartidas, lugarTabela, lugarVideo;
        ModoJogoUi modo;
        string comparar;                    // patch, hard ou ultimas
        bool todas;

        class DadosPartidas { public List<PartidaLol> L; public List<DateTime> Hard; }

        public override FrameworkElement Monta()
        {
            info = Lol.Acha();
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("League of Legends", "O LoL anota o FPS e a rede de cada partida. O Sato_fps só lê esses números, sem medir nada.", null));
            if (!info.Instalado)
            {
                raiz.Children.Add(U.Cartao(U.Vazio(Icones.Jogo, "LoL não encontrado", "Não achei o League of Legends neste PC. Se ele estiver instalado, abra o Riot Client uma vez e volte aqui.")));
                return raiz;
            }
            lugarPartidas = Lugar("Lendo as partidas...");
            raiz.Children.Add(lugarPartidas);

            raiz.Children.Add(U.Secao("Vídeo do LoL", "O Sato_fps faz uma cópia do arquivo de configuração antes de mudar."));
            lugarVideo = Lugar("Lendo o vídeo do LoL...");
            raiz.Children.Add(lugarVideo);

            raiz.Children.Add(U.Secao("Modo jogo", "Fecha o que pesa, para serviços que não fazem falta e abre o LoL pelo Riot Client. Vale até você fechar o cliente do LoL."));
            modo = new ModoJogoUi(P, Jogo.Lol);
            raiz.Children.Add(modo.Monta());

            raiz.Children.Add(U.Secao("Partidas", "Oscilação é o quanto o tempo de cada quadro varia: quanto menor, mais liso."));
            lugarTabela = Lugar("Lendo as partidas...");
            raiz.Children.Add(lugarTabela);

            Pronta = Task.WhenAll(CarregaPartidas(), CarregaVideo(), modo.Carrega());
            return raiz;
        }

        static ContentControl Lugar(string texto)
        {
            var c = new ContentControl(); c.Focusable = false;
            c.Content = U.Cartao(U.Carregando(texto));
            return c;
        }

        // ---- partidas ----
        async Task CarregaPartidas()
        {
            DadosPartidas d;
            try { d = await Task.Run(() => new DadosPartidas { L = Lol.Partidas(info), Hard = ModoHard.Usos() }); }
            catch (Exception e)
            {
                lugarPartidas.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler as partidas", Sistema.Explica(e)));
                lugarTabela.Content = null;
                return;
            }
            if (d.L.Count == 0)
            {
                lugarPartidas.Content = U.Cartao(U.Vazio(Icones.Grafico, "Nenhuma partida ainda", "Jogue uma partida até o fim. O LoL escreve os números quando ela termina."));
                lugarTabela.Content = U.Cartao(U.Texto("Nada para mostrar por enquanto.", "TxtDescricao"));
                return;
            }
            MostraPartidas(d);
            MostraTabela(d.L);
        }

        static string N(double v, string formato) { return v < 0 ? "—" : v.ToString(formato, CultureInfo.CurrentCulture); }

        void MostraPartidas(DadosPartidas d)
        {
            var pilha = new StackPanel();
            PartidaLol ultima = d.L[d.L.Count - 1];
            bool agora = (DateTime.Now - ultima.Quando.AddSeconds(ultima.Segundos)).TotalMinutes < 20;
            if (MostrarResultado || agora)
            {
                var numeros = Numeros(new[] { N(ultima.Fps, "0"), N(ultima.Oscilacao, "0.0") + " ms", N(ultima.Pior, "0") + " ms", N(ultima.Ping, "0") + " ms" },
                                      new[] { "FPS médio", "oscilação", "pior quadro", "ping" });
                var p = U.Pilha(U.Linha(U.Selo("Última partida", "verde", Icones.Ok),
                                        U.M(U.Texto(ultima.Quando.ToString("dd/MM HH:mm") + " · " + MedicoesUi.Duracao(((int)ultima.Segundos).ToString()), "TxtDescricao"), 8, 2, 0, 0)),
                                U.M(numeros, 0, 12, 0, 0));
                var destaque = U.Cartao(p);
                destaque.BorderBrush = U.Cor("BordaForte"); destaque.Margin = new Thickness(0, 0, 0, 16);
                pilha.Children.Add(destaque);
            }

            // comparacoes que tem partidas dos dois lados
            string[] modos = { "hard", "patch", "ultimas" }, nomes = { "Com e sem modo hard", "Este patch e o anterior", "Últimas 10 e as 10 de antes" };
            var grupos = modos.ToDictionary(m => m, m => Lol.Divide(m, d.L, d.Hard));
            if (comparar == null || grupos[comparar] == null) comparar = modos.FirstOrDefault(m => grupos[m] != null);
            GruposLol g = comparar == null ? null : grupos[comparar];

            var topo = new StackPanel();
            var recentes = d.L.Skip(Math.Max(0, d.L.Count - 10)).ToList();
            ResumoLol r = Lol.Resume(recentes);
            topo.Children.Add(U.Texto(recentes.Count == 1 ? "Sua partida" : "Suas últimas " + recentes.Count + " partidas", "TxtCartaoTitulo"));
            topo.Children.Add(U.M(Numeros(new[] { N(r.Fps, "0"), N(r.Oscilacao, "0.0") + " ms", N(r.Travadas, "0.0"), N(r.Ping, "0") + " ms" },
                                          new[] { "FPS médio", "oscilação", "travadas por minuto", "ping" }), 0, 12, 0, 0));
            topo.Children.Add(U.M(U.Texto(QuemLimita(recentes), "TxtDescricao"), 0, 12, 0, 0));

            topo.Children.Add(U.Divisor(16, 16));
            topo.Children.Add(U.Texto("FPS médio de cada partida", "TxtCartaoTitulo"));
            var barras = new List<Barra>();
            foreach (PartidaLol p in d.L.Skip(Math.Max(0, d.L.Count - 60)))
            {
                var b = new Barra();
                b.Valor = p.Fps; b.Rotulo = p.Quando.ToString("dd/MM");
                b.Cor = g == null || g.B.Contains(p) ? CorB : g.A.Contains(p) ? CorA : "#475569";
                b.Dica = p.Quando.ToString("dd/MM HH:mm") + " · " + Math.Round(p.Fps) + " FPS\noscilação " + N(p.Oscilacao, "0.0") + " ms, pior quadro " + N(p.Pior, "0") + " ms\n" +
                         "ping " + N(p.Ping, "0") + " ms · patch " + (p.Patch ?? "?") + " · " + (p.Tela ?? "?").ToLowerInvariant();
                barras.Add(b);
            }
            topo.Children.Add(U.M(new GraficoBarras(barras, "FPS", "FPS médio de cada partida. A tabela Partidas, no fim da página, tem os mesmos números."), 0, 12, 0, 0));

            if (g != null)
            {
                topo.Children.Add(U.Divisor(16, 16));
                topo.Children.Add(U.Texto("Comparar", "TxtCartaoTitulo"));
                var abas = new WrapPanel();
                abas.Margin = new Thickness(0, 8, 0, 16);
                for (int i = 0; i < modos.Length; i++)
                {
                    string m = modos[i];
                    if (grupos[m] == null) continue;
                    var rb = new RadioButton();
                    rb.Style = U.Estilo("Aba"); rb.GroupName = "lol-comparar"; rb.Content = nomes[i];
                    rb.IsChecked = m == comparar; rb.Margin = new Thickness(0, 0, 8, 0);
                    AutomationProperties.SetName(rb, nomes[i]);
                    rb.Checked += (s, e) => { comparar = m; MostraPartidas(d); };
                    abas.Children.Add(rb);
                }
                topo.Children.Add(abas);
                topo.Children.Add(Comparacao(g));
            }
            pilha.Children.Add(U.Cartao(topo));
            lugarPartidas.Content = pilha;
        }

        static string QuemLimita(List<PartidaLol> l)
        {
            var com = l.Where(p => p.Limite != null).ToList();
            if (com.Count == 0) return "Não deu para saber quem segura o FPS nestas partidas.";
            string quem = com.GroupBy(p => p.Limite).OrderByDescending(x => x.Count()).First().Key;
            string tempos = "A placa de vídeo trabalhou " + N(Lol.Mediana(com.Select(p => p.PlacaMs)), "0.0") + " ms dos " + N(Lol.Mediana(com.Select(p => p.QuadroMs)), "0.0") + " ms de cada quadro. ";
            if (quem == "placa de vídeo") return tempos + "Quem segura o FPS é a placa de vídeo: baixar a qualidade gráfica ajuda.";
            if (quem == "limite de FPS") return tempos + "O FPS ficou parado num limite, provavelmente o do próprio jogo.";
            return tempos + "Quem segura o FPS é o processador: fechar programas ajuda mais do que baixar a qualidade gráfica.";
        }

        FrameworkElement Comparacao(GruposLol g)
        {
            ResumoLol a = Lol.Resume(g.A), b = Lol.Resume(g.B);
            var pilha = new StackPanel();
            var t = new Grid();
            string[] linhas = { "FPS médio", "Oscilação", "Pior quadro", "Travadas por minuto", "Ping" };
            for (int c = 0; c < 4; c++) t.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            t.RowDefinitions.Add(new RowDefinition());
            Poe(t, 0, 1, Legenda(g.NomeA, g.A.Count, CorA)); Poe(t, 0, 2, Legenda(g.NomeB, g.B.Count, CorB));
            string[] va = { N(a.Fps, "0"), N(a.Oscilacao, "0.0") + " ms", N(a.Pior, "0") + " ms", N(a.Travadas, "0.0"), N(a.Ping, "0") + " ms" };
            string[] vb = { N(b.Fps, "0"), N(b.Oscilacao, "0.0") + " ms", N(b.Pior, "0") + " ms", N(b.Travadas, "0.0"), N(b.Ping, "0") + " ms" };
            for (int i = 0; i < linhas.Length; i++)
            {
                t.RowDefinitions.Add(new RowDefinition());
                Poe(t, i + 1, 0, U.Texto(linhas[i], "TxtDescricao"));
                Poe(t, i + 1, 1, Numero(va[i])); Poe(t, i + 1, 2, Numero(vb[i]));
            }
            if (a.Fps > 0) Poe(t, 1, 3, U.Texto((b.Fps >= a.Fps ? "+" : "") + Math.Round((b.Fps / a.Fps - 1) * 100) + "%", "TxtDescricao"));
            t.HorizontalAlignment = HorizontalAlignment.Left;
            pilha.Children.Add(t);

            var mudou = Lol.MudouJunto(a, b);
            FrameworkElement aviso = mudou.Count > 0
                ? U.Faixa("ambar", Icones.Aviso, "Não dá para saber o que causou a diferença", "Entre os dois grupos também mudou: " + string.Join("; ", mudou) + ".", null)
                : U.Faixa("neutro", Icones.Info, "Patch, modo de tela e resolução são os mesmos", "Ainda assim são partidas diferentes: campeões, lutas e duração mudam o FPS. Trate como pista, não como prova.", null);
            aviso.Margin = new Thickness(0, 16, 0, 0);
            pilha.Children.Add(aviso);
            string como = comparar == "hard" ? "\"Com modo hard\" são as partidas que começaram até 3 horas depois dele e as seguintes, sem pausa de mais de 1 hora. " : "";
            pilha.Children.Add(U.M(U.Texto(como + "Cada número é a mediana das partidas do grupo.", "TxtDescricao"), 0, 12, 0, 0));
            return pilha;
        }

        static void Poe(Grid g, int linha, int coluna, FrameworkElement e)
        {
            e.Margin = new Thickness(coluna == 0 ? 0 : 32, linha == 0 ? 0 : 8, 0, 0);
            e.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(e, linha); Grid.SetColumn(e, coluna);
            g.Children.Add(e);
        }

        static FrameworkElement Legenda(string nome, int quantas, string cor)
        {
            var amostra = new Border();
            amostra.Width = 12; amostra.Height = 12; amostra.CornerRadius = new CornerRadius(3); amostra.Background = U.Hex(cor);
            amostra.VerticalAlignment = VerticalAlignment.Center;
            var l = U.Linha(amostra, U.M(U.Texto(nome, "TxtCorpo"), 8, 0, 0, 0), U.M(U.Texto(U.Plural(quantas, "partida", "partidas"), "TxtDescricao"), 8, 0, 0, 0));
            foreach (FrameworkElement f in l.Children) f.VerticalAlignment = VerticalAlignment.Center;
            return l;
        }

        static TextBlock Numero(string v)
        {
            var t = U.Texto(v, "TxtCorpo");
            t.FontWeight = FontWeights.SemiBold;
            t.SetValue(Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular);
            return t;
        }

        static GradeResponsiva Numeros(string[] valores, string[] rotulos)
        {
            var g = new GradeResponsiva();
            g.LarguraMinima = 130; g.MaxColunas = 4; g.Espaco = 24;
            for (int i = 0; i < valores.Length; i++) g.Children.Add(U.Pilha(U.Texto(valores[i], "TxtNumero"), U.Texto(rotulos[i], "TxtLegenda")));
            return g;
        }

        void MostraTabela(List<PartidaLol> l)
        {
            string[] cab = { "Data", "Duração", "Patch", "Tela", "FPS", "Oscilação", "Pior quadro", "Travadas/min", "Ping", "Perda" };
            var t = new Grid();
            for (int c = 0; c < cab.Length; c++) t.ColumnDefinitions.Add(new ColumnDefinition { Width = c == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            t.RowDefinitions.Add(new RowDefinition());
            for (int c = 0; c < cab.Length; c++) MedicoesUi.Celula(t, 0, c, cab[c], "TxtLegenda", c > 3);
            var mostrar = Enumerable.Reverse(l).Take(todas ? int.MaxValue : 10).ToList();
            for (int i = 0; i < mostrar.Count; i++)
            {
                PartidaLol p = mostrar[i];
                t.RowDefinitions.Add(new RowDefinition());
                string[] v = { p.Quando.ToString("dd/MM HH:mm"), Math.Round(p.Segundos / 60) + " min", p.Patch ?? "?", p.Tela ?? "?", N(p.Fps, "0"), N(p.Oscilacao, "0.0") + " ms",
                               N(p.Pior, "0") + " ms", N(p.Travadas, "0.0"), p.Ping < 0 ? "—" : N(p.Ping, "0") + " ms", p.Perdidos < 0 ? "—" : p.Perdidos.ToString() };
                for (int c = 0; c < v.Length; c++)
                {
                    var celula = MedicoesUi.Celula(t, i + 1, c, v[c], c == 4 ? "TxtCorpo" : "TxtDescricao", c > 3);
                    if (c == 4) celula.FontWeight = FontWeights.SemiBold;
                }
            }
            var pilha = U.Pilha(t);
            if (l.Count > 10)
            {
                var b = U.Botao(todas ? "Mostrar só as últimas 10" : "Mostrar todas (" + l.Count + ")", "BtnFantasma", null, () => { todas = !todas; MostraTabela(l); });
                b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0);
                pilha.Children.Add(b);
            }
            lugarTabela.Content = U.Cartao(pilha);
        }

        // ---- video ----
        async Task CarregaVideo()
        {
            if (info.Cfg == null)
            {
                lugarVideo.Content = U.Cartao(U.Vazio(Icones.Video, "Configurações não encontradas", "Entre numa partida ou no modo treino e feche: o LoL cria o arquivo game.cfg."));
                return;
            }
            Dictionary<string, string> geral = null; List<Ajuste> ajustes = null; List<Situacao> estados = null; bool aberto = false; int hz = 0;
            try
            {
                await Task.Run(() =>
                {
                    hz = Hardware.Monitor().HzAtual;
                    geral = new[] { "General|Width", "General|Height", "General|WindowMode", "General|WaitForVerticalSync", "Performance|FrameCapType", "Performance|ShadowQuality",
                                    "Performance|CharacterQuality", "Performance|EnvironmentQuality", "Performance|EffectsQuality" }
                        .ToDictionary(k => k.Split('|')[1], k => Ini.Le(info.Cfg, k.Split('|')[0], k.Split('|')[1]));
                    aberto = OpIni.AlgumAberto(Lol.Processo + "|" + Lol.Clientes);
                    ajustes = Lol.Ajustes(info, hz);
                    estados = ajustes.Select(a => a.Le()).ToList();
                });
            }
            catch (Exception e) { lugarVideo.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler o vídeo do LoL", Sistema.Explica(e))); return; }

            var pilha = new StackPanel();
            if (aberto)
            {
                var f = U.Faixa("ambar", Icones.Aviso, "O LoL está aberto", "Feche o jogo e o cliente para corrigir: eles regravam as configurações.", null);
                f.Margin = new Thickness(0, 0, 0, 16);
                pilha.Children.Add(f);
            }
            var dados = new GradeResponsiva();
            dados.LarguraMinima = 116; dados.MaxColunas = 4; dados.Espaco = 16;
            dados.Children.Add(U.Dado("Modo", Lol.NomeModo(geral["WindowMode"]), null));
            dados.Children.Add(U.Dado("Resolução", geral["Width"] == null ? "?" : geral["Width"] + "x" + geral["Height"], null));
            dados.Children.Add(U.Dado("Limite de FPS", Lol.NomeLimite(geral["FrameCapType"]), hz > 0 ? "monitor: " + hz + " Hz" : null));
            dados.Children.Add(U.Dado("VSync", geral["WaitForVerticalSync"] == "1" ? "Ligado" : "Desligado", null));
            dados.Children.Add(U.Dado("Sombras", geral["ShadowQuality"] == "0" ? "Desligadas" : Lol.NomeQualidade(geral["ShadowQuality"]), null));
            dados.Children.Add(U.Dado("Personagens", Lol.NomeQualidade(geral["CharacterQuality"]), null));
            dados.Children.Add(U.Dado("Ambiente", Lol.NomeQualidade(geral["EnvironmentQuality"]), null));
            dados.Children.Add(U.Dado("Efeitos", Lol.NomeQualidade(geral["EffectsQuality"]), null));
            var cartao = U.Cartao(dados);
            cartao.Margin = new Thickness(0, 0, 0, 16);
            pilha.Children.Add(cartao);
            var grade = new GradeResponsiva();
            grade.LarguraMinima = 300; grade.MaxColunas = 3;
            for (int i = 0; i < ajustes.Count; i++) grade.Children.Add(CartaoAjuste.Novo(P, ajustes[i], estados[i], "Corrigir", null));
            pilha.Children.Add(grade);
            lugarVideo.Content = pilha;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    // Dados do PC que nao mudam enquanto o app esta aberto
    public class InfoPc
    {
        public string Cpu, Windows;
        public int Nucleos;
        public List<InfoGpu> Gpus = new List<InfoGpu>();
        public InfoRam Ram;
        public Protecoes Protecoes;
        public string NomeMonitor;

        static Task<InfoPc> lendo;
        public static Task<InfoPc> Le()
        {
            if (lendo == null) lendo = Task.Run(() => Coleta());
            return lendo;
        }

        static InfoPc Coleta()
        {
            var i = new InfoPc();
            try { i.Cpu = Hardware.Cpu(); } catch { i.Cpu = "Processador"; }
            i.Nucleos = Environment.ProcessorCount;
            try { i.Windows = Sistema.Versao(); } catch { i.Windows = "Windows"; }
            try { i.Gpus = Hardware.Gpus(); } catch { }
            try { i.Ram = Hardware.Ram(); } catch { }
            try { i.Protecoes = Hardware.Protecoes(); } catch { i.Protecoes = new Protecoes(); }
            return i;
        }
    }

    public class PaginaInicio : Pagina
    {
        public override string Id { get { return "inicio"; } }
        public override string Nome { get { return "Início"; } }
        public override string Icone { get { return Icones.Inicio; } }
        public override string Grupo { get { return "Jogar"; } }

        ContentControl lugarAtualizacao, lugarResumo, lugarProtecoes, lugarAlertas, lugarPc, lugarCs2;

        class Leitura
        {
            public InfoPc Pc;
            public InfoMonitor Monitor;
            public int Ativos, Servem, AtivosPopulares;
            public Cs2Info Cs2;
            public int Cs2Hz, Cs2HzMax;
            public LinhaMedicao Ultima;
            public ResultadoMemoria Memoria;
            public string Driver;
            public bool Caiu;           // o PC desligou sozinho ha pouco tempo, sem motivo anotado
        }

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("Início", "Resumo do PC e do que já está otimizado.", null));
            lugarAtualizacao = Lugar(null);
            raiz.Children.Add(lugarAtualizacao);

            var topo = new GradeResponsiva();
            topo.LarguraMinima = 380; topo.MaxColunas = 2;
            lugarResumo = Lugar(U.Cartao(U.Carregando("Conferindo os ajustes...")));
            lugarProtecoes = Lugar(U.Cartao(U.Carregando("Lendo as proteções...")));
            topo.Children.Add(lugarResumo);
            topo.Children.Add(lugarProtecoes);
            raiz.Children.Add(topo);
            raiz.Children.Add(ModoHardUi.Cartao(P));

            lugarAlertas = Lugar(null);
            raiz.Children.Add(lugarAlertas);

            raiz.Children.Add(U.Secao("Este PC", null));
            lugarPc = Lugar(U.Cartao(U.Carregando("Lendo o hardware...")));
            raiz.Children.Add(lugarPc);

            lugarCs2 = Lugar(null);
            raiz.Children.Add(lugarCs2);
            Pronta = Carrega();
            var ignora = AtualizacaoUi.Preenche(P, lugarAtualizacao);
            return raiz;
        }

        static ContentControl Lugar(object conteudo)
        {
            var c = new ContentControl();
            c.Focusable = false;
            c.Content = conteudo;
            return c;
        }

        async Task Carrega()
        {
            Leitura l;
            try
            {
                l = await Task.Run(async () =>
                {
                    var x = new Leitura();
                    var estados = Catalogo.Secao(Catalogo.Recomendados).Select(a => a.Le()).ToList();
                    x.Servem = estados.Count(s => s.Estado != Estado.NaoSeAplica);
                    x.Ativos = estados.Count(s => s.Estado == Estado.Ativo || s.Estado == Estado.JaEstava);
                    x.AtivosPopulares = Catalogo.Secao(Catalogo.Populares).Count(a => a.Le().Estado == Estado.Ativo);
                    x.Pc = await InfoPc.Le();
                    try { x.Memoria = TesteMemoria.Ultimo(); } catch { }
                    x.Driver = Limpeza.VersaoDriver();
                    x.Caiu = Saude.QuedaSemExplicacao();
                    try { x.Monitor = Hardware.Monitor(); } catch { }
                    try
                    {
                        x.Cs2 = Cs2Config.Acha();
                        if (x.Cs2.ArquivoVideo != null && x.Monitor != null)
                        {
                            var v = Cs2Config.Le(x.Cs2.ArquivoVideo);
                            int den = Math.Max(1, Cs2Config.Inteiro(v, "setting.refreshrate_denominator"));
                            x.Cs2Hz = Cs2Config.Inteiro(v, "setting.refreshrate_numerator") / den;
                            var hzs = Hardware.Frequencias(x.Monitor.Dispositivo, Cs2Config.Inteiro(v, "setting.defaultres"), Cs2Config.Inteiro(v, "setting.defaultresheight"));
                            x.Cs2HzMax = hzs.Count > 0 ? hzs.Max() : 0;
                        }
                        x.Ultima = Medicao.Historico(1).FirstOrDefault();
                    }
                    catch { }
                    return x;
                });
            }
            catch (Exception e)
            {
                lugarResumo.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler o PC", Sistema.Explica(e)));
                return;
            }
            MostraResumo(l);
            MostraProtecoes(l.Pc.Protecoes);
            MostraAlertas(l);
            MostraPc(l);
            MostraCs2(l);
        }

        void MostraResumo(Leitura l)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            double fracao = l.Servem == 0 ? 0 : l.Ativos / (double)l.Servem;
            var anel = new Anel(112, fracao, l.Ativos.ToString(), "de " + l.Servem);
            anel.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(anel);
            var textos = new StackPanel();
            textos.Margin = new Thickness(24, 0, 0, 0);
            textos.Children.Add(U.Texto("Ajustes recomendados", "TxtSecao"));
            string frase = l.Ativos == l.Servem ? "Todos os recomendados que servem para este PC estão ativos."
                         : U.Plural(l.Servem - l.Ativos, "recomendado ainda não está ativo", "recomendados ainda não estão ativos") + ".";
            textos.Children.Add(U.M(U.Texto(frase, "TxtDescricao"), 0, 4, 0, 0));
            if (l.AtivosPopulares > 0)
                textos.Children.Add(U.M(U.Texto(U.Plural(l.AtivosPopulares, "popular ativo", "populares ativos") + " também.", "TxtDescricao"), 0, 2, 0, 0));
            var botoes = new WrapPanel();
            botoes.Margin = new Thickness(0, 16, 0, -8);
            var ver = U.Botao(l.Ativos == l.Servem ? "Ver ajustes" : "Ver o que falta", "BtnPrimario", null, () => P.Vai("ajustes"));
            ver.Margin = new Thickness(0, 0, 12, 8);
            botoes.Children.Add(ver);
            if (l.Cs2 != null && l.Cs2.Instalado && P.Busca("cs2") != null)
            {
                var jogo = U.Botao("Jogar", "BtnSecundario", Icones.Jogo, () => P.Vai("jogos"));
                jogo.Margin = new Thickness(0, 0, 12, 8);
                botoes.Children.Add(jogo);
            }
            textos.Children.Add(botoes);
            Grid.SetColumn(textos, 1);
            g.Children.Add(textos);
            lugarResumo.Content = U.Cartao(g);
        }

        void MostraProtecoes(Protecoes p)
        {
            var pilha = new StackPanel();
            bool ok = p.SecureBoot == true && p.Tpm20 == true;
            var titulo = new Grid();
            titulo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titulo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titulo.Children.Add(U.Texto("Proteções do anti-cheat", "TxtSecao"));
            var selo = ok ? U.Selo("OK", "verde", Icones.Ok) : U.Selo("Confira", "ambar", Icones.Aviso);
            selo.Margin = new Thickness(0);
            Grid.SetColumn(selo, 1);
            titulo.Children.Add(selo);
            pilha.Children.Add(titulo);
            pilha.Children.Add(U.M(U.Texto("FACEIT e Vanguard checam estes itens. O Sato_fps só lê: nunca desliga nenhum.", "TxtDescricao"), 0, 4, 0, 12));
            pilha.Children.Add(LinhaProtecao("Secure Boot", p.SecureBoot));
            pilha.Children.Add(LinhaProtecao("TPM 2.0", p.Tpm20));
            pilha.Children.Add(LinhaProtecao("Integridade da memória (HVCI)", p.Hvci));
            pilha.Children.Add(LinhaProtecao("Segurança baseada em virtualização", p.Vbs));
            lugarProtecoes.Content = U.Cartao(pilha);
        }

        static FrameworkElement LinhaProtecao(string nome, bool? ligado)
        {
            var g = new Grid();
            g.Margin = new Thickness(0, 4, 0, 4);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(U.Texto(nome, "TxtCorpo"));
            string tipo = ligado == true ? "verde" : ligado == false ? "ambar" : "neutro";
            string texto = ligado == true ? "Ligado" : ligado == false ? "Desligado" : "Não deu para ler";
            var linha = U.Linha(U.Icone(ligado == true ? Icones.Ok : ligado == false ? Icones.Aviso : Icones.Info, 12, U.Frente(tipo)),
                                U.M(U.Texto(texto, "TxtDescricao"), 6, 0, 0, 0));
            ((TextBlock)linha.Children[1]).Foreground = U.Frente(tipo);
            Grid.SetColumn(linha, 1);
            g.Children.Add(linha);
            return g;
        }

        void MostraAlertas(Leitura l)
        {
            var pilha = new StackPanel();
            pilha.Margin = new Thickness(0, 16, 0, 0);
            var cfg = Config.Atual;
            if (l.Driver != null && cfg.DriverVisto == null) { cfg.DriverVisto = l.Driver; Config.Salva(); }
            else if (l.Driver != null && cfg.DriverVisto != l.Driver) pilha.Children.Add(FaixaDriver(l.Driver));
            InfoRam ram = l.Pc.Ram;
            ResultadoMemoria mem = l.Memoria;
            if (mem != null && mem.Tipo == "rosa")
                pilha.Children.Add(U.Faixa("rosa", Icones.Chip, "O teste de memória achou erros",
                    "O Diagnóstico de Memória do Windows de " + mem.Quando.ToString("dd/MM/yyyy") + " achou erros. Não ligue XMP nem overclock: volte a memória para o padrão na BIOS e teste de novo. Se continuar, um dos pentes pode estar com defeito.", BotaoTesteMemoria()));
            else if (l.Caiu)       // antes de qualquer conversa de XMP: com queda sem explicacao, deixar mais rapido so atrapalha
                pilha.Children.Add(U.Faixa("ambar", Icones.Saude, "O PC desligou sozinho há pouco tempo",
                    "O Windows não anotou o motivo. Antes de overclock ou XMP, veja quando aconteceu e o que conferir.", U.Botao("Ver a Saúde do PC", "BtnSecundario", null, () => P.Vai("saude"))));
            else if (ram != null && ram.VelocidadeKit > 0 && ram.VelocidadeAtual > 0 && ram.VelocidadeKit - ram.VelocidadeAtual >= 100)
                pilha.Children.Add(U.Faixa("ambar", Icones.Chip, "A memória está abaixo da velocidade do kit",
                    "Roda a " + ram.VelocidadeAtual + " MT/s, mas o kit é de " + ram.VelocidadeKit + " MT/s. Dá para subir ativando o XMP, D.O.C.P. ou EXPO na BIOS. Se o PC já travou ou reiniciou sozinho, teste a memória antes de mexer." +
                    " " + TextoTeste(mem), BotaoTesteMemoria()));
            InfoMonitor m = l.Monitor;
            if (m != null && m.HzAtual > 0 && m.HzMaxNaResolucao > m.HzAtual)
            {
                var corrigir = U.Botao("Corrigir", "BtnSecundario", null, null);
                corrigir.IsEnabled = !P.SoLeitura;
                corrigir.Click += async (s, e) =>
                {
                    corrigir.IsEnabled = false;
                    var r = await P.Aplica(AjusteHz(m));
                    if (r != null && r.Ok) P.Recarrega(); else corrigir.IsEnabled = true;
                };
                pilha.Children.Add(U.Faixa("ambar", Icones.Monitor, "O Windows está abaixo da frequência do monitor",
                    "A tela está em " + m.HzAtual + " Hz, mas o monitor aceita " + m.HzMaxNaResolucao + " Hz em " + m.Largura + "x" + m.Altura + ".", corrigir));
            }
            if (l.Cs2Hz > 0 && l.Cs2HzMax > l.Cs2Hz && P.Busca("cs2") != null)
                pilha.Children.Add(U.Faixa("ambar", Icones.Jogo, "O CS2 está abaixo da frequência do monitor",
                    "O jogo está em " + l.Cs2Hz + " Hz, e o monitor aceita " + l.Cs2HzMax + " Hz nessa resolução.",
                    U.Botao("Ver CS2", "BtnSecundario", null, () => P.Vai("cs2"))));
            foreach (FrameworkElement f in pilha.Children) f.Margin = new Thickness(0, 0, 0, 12);
            lugarAlertas.Content = pilha.Children.Count == 0 ? null : pilha;
        }

        // Driver novo: o cache de shaders da versao anterior so ocupa espaco
        FrameworkElement FaixaDriver(string driver)
        {
            var botoes = new StackPanel();
            botoes.Orientation = Orientation.Horizontal;
            Border faixa = null;
            Action visto = () => { Config.Atual.DriverVisto = driver; Config.Salva(); if (faixa != null) faixa.Visibility = Visibility.Collapsed; };
            var limpar = U.Botao("Limpar shaders", "BtnSecundario", Icones.Vassoura, null);
            limpar.Click += async (s, e) =>
            {
                Resultado r = await P.Executa("Limpando o cache de shaders...", () => Limpeza.Limpa(Limpeza.Busca("shaders")));
                P.Mostra(r);
                if (r.Ok) visto();
            };
            var depois = U.Botao("Agora não", "BtnFantasma", null, () => visto());
            depois.Margin = new Thickness(8, 0, 0, 0);
            botoes.Children.Add(limpar); botoes.Children.Add(depois);
            faixa = U.Faixa("violeta", Icones.Video, "O driver da placa de vídeo mudou",
                "O cache de shaders da versão anterior só ocupa espaço. Limpar agora tira esses restos; os jogos engasgam um pouco nas primeiras partidas até montar o cache novo.", botoes);
            return faixa;
        }

        static string TextoTeste(ResultadoMemoria mem)
        {
            if (mem == null) return "Nenhum teste de memória feito ainda.";
            return "Último teste: " + mem.Texto + " (" + mem.Quando.ToString("dd/MM/yyyy") + ").";
        }

        // Abre o Diagnostico de Memoria do Windows (ele pergunta se reinicia agora ou no proximo boot)
        Button BotaoTesteMemoria()
        {
            var b = U.Botao("Testar a memória", "BtnSecundario", null, null);
            b.IsEnabled = !P.SoLeitura;
            if (P.SoLeitura) b.ToolTip = "Abra o Sato_fps como administrador para testar.";
            b.Click += async (s, e) =>
            {
                var corpo = new StackPanel();
                corpo.Children.Add(ModoJogoUi.Item(Icones.Restaurar, "O PC reinicia para testar", "O Windows pergunta se reinicia agora ou na próxima vez que você ligar o PC. Salve o que estiver aberto."));
                corpo.Children.Add(ModoJogoUi.Item(Icones.Relogio, "Leva uns 15 a 30 minutos", "Não use o PC até terminar. Para cancelar, aperte Esc na tela azul do teste."));
                corpo.Children.Add(ModoJogoUi.Item(Icones.Ok, "O resultado aparece aqui", "Depois do teste, abra o Sato_fps: o aviso da memória mostra se achou erro."));
                if (!await P.Pergunta("Testar a memória", corpo, "Abrir o teste", "Cancelar", "normal", Icones.Chip)) return;
                try { TesteMemoria.Agenda(); }
                catch (Exception ex) { P.Mostra(Resultado.Falha("Não deu para abrir o teste de memória: " + Sistema.Explica(ex))); }
            };
            return b;
        }

        // Mesmo id do ajuste da pagina do CS2, para o desfazer bater
        static Ajuste AjusteHz(InfoMonitor m)
        {
            var a = new Ajuste();
            a.Id = "hz-windows"; a.Secao = "cs2"; a.Icone = Icones.Monitor;
            a.Titulo = "Windows na frequência máxima";
            a.CriaOps = () => new List<Op> { new OpHz(m.Dispositivo, m.HzMaxNaResolucao) };
            return a;
        }

        void MostraPc(Leitura l)
        {
            var grade = new GradeResponsiva();
            grade.LarguraMinima = 220; grade.MaxColunas = 4;
            grade.Children.Add(CartaoPc(Icones.Chip, "Processador", l.Pc.Cpu, l.Pc.Nucleos + " threads"));
            InfoGpu gpu = l.Pc.Gpus.FirstOrDefault();
            string detGpu = gpu == null ? null : (gpu.MemoriaMB > 0 ? (gpu.MemoriaMB / 1024.0).ToString("0") + " GB · " : "") + "driver " + gpu.Driver;
            grade.Children.Add(CartaoPc(Icones.Video, "Placa de vídeo", gpu == null ? "Não encontrada" : gpu.Nome, detGpu));
            InfoRam ram = l.Pc.Ram;
            string detRam = ram == null ? null : U.Plural(ram.Pentes, "pente", "pentes") + (ram.VelocidadeAtual > 0 ? " · " + ram.VelocidadeAtual + " MT/s" : "") +
                            (ram.VelocidadeKit > ram.VelocidadeAtual ? " (kit " + ram.VelocidadeKit + ")" : "");
            grade.Children.Add(CartaoPc(Icones.Grafico, "Memória", ram == null ? "?" : ram.TotalGB.ToString("0") + " GB", detRam));
            InfoMonitor m = l.Monitor;
            grade.Children.Add(CartaoPc(Icones.Monitor, "Monitor", m == null ? "?" : m.Nome,
                m == null ? null : m.Largura + "x" + m.Altura + " · " + m.HzAtual + " Hz" + (m.HzMaxNaResolucao > m.HzAtual ? " (aceita " + m.HzMaxNaResolucao + ")" : "")));
            string legenda = l.Pc.Windows + " · teste de memória: " + (l.Memoria == null ? "nunca feito" : l.Memoria.Texto + " em " + l.Memoria.Quando.ToString("dd/MM/yyyy"));
            var pilha = U.Pilha(grade, U.M(U.Texto(legenda, "TxtLegenda"), 0, 12, 0, 0));
            lugarPc.Content = pilha;
        }

        static FrameworkElement CartaoPc(string icone, string rotulo, string valor, string detalhe)
        {
            var p = U.Pilha(U.BlocoIcone(icone, "violeta", 36), U.M(U.Texto(rotulo, "TxtLegenda"), 0, 14, 0, 0));
            var v = U.Texto(valor, "TxtCartaoTitulo");
            v.Margin = new Thickness(0, 2, 0, 0);
            p.Children.Add(v);
            if (detalhe != null) p.Children.Add(U.M(U.Texto(detalhe, "TxtDescricao"), 0, 2, 0, 0));
            var c = U.Cartao(p);
            c.Padding = new Thickness(18);
            return c;
        }

        void MostraCs2(Leitura l)
        {
            if (l.Cs2 == null || !l.Cs2.Instalado || P.Busca("cs2") == null) return;
            var pilha = new StackPanel();
            pilha.Children.Add(U.Secao("CS2", null));
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (l.Ultima == null)
                g.Children.Add(U.Pilha(U.Texto("Nenhuma medição ainda", "TxtCartaoTitulo"),
                    U.M(U.Texto("Use o modo jogo com \"Medir o FPS\" ligado para ver o FPS médio e o 1% low de cada partida.", "TxtDescricao"), 0, 4, 0, 0)));
            else
            {
                var numeros = U.Linha(Numero(l.Ultima.FpsMedio, "FPS médio"), U.M(Numero(l.Ultima.Fps1Low, "1% low"), 32, 0, 0, 0));
                g.Children.Add(U.Pilha(U.Texto("Última medição · " + l.Ultima.Data + (string.IsNullOrEmpty(l.Ultima.Nota) ? "" : " · " + l.Ultima.Nota), "TxtLegenda"),
                                       U.M(numeros, 0, 8, 0, 0)));
            }
            var abrir = U.Botao("Abrir CS2", "BtnSecundario", Icones.Jogo, () => P.Vai("cs2"));
            abrir.VerticalAlignment = VerticalAlignment.Center;
            abrir.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(abrir, 1);
            g.Children.Add(abrir);
            pilha.Children.Add(U.Cartao(g));
            lugarCs2.Content = pilha;
        }

        static FrameworkElement Numero(string valor, string rotulo)
        {
            return U.Pilha(U.Texto(valor, "TxtNumero"), U.Texto(rotulo, "TxtLegenda"));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    // Cartao do modo jogo (opcoes, programas que fecham, overclock e o botao Jogar). Igual para CS2 e Valorant.
    public class ModoJogoUi
    {
        readonly Principal P;
        readonly Jogo jogo;
        readonly Config cfg;
        ContentControl lugarProgramas, lugarOc;
        List<Candidato> candidatos;
        TextBlock resumoProgramas;
        Button jogar;

        public ModoJogoUi(Principal p, Jogo j) { P = p; jogo = j; cfg = Config.Atual; }

        public static FrameworkElement Opcao(Principal P, string titulo, string descricao, bool ligado, Action<bool> muda, out CheckBox chave)
        {
            var cb = new CheckBox();
            cb.Style = U.Estilo("Interruptor");
            cb.IsChecked = ligado;
            var textos = U.Pilha(U.Texto(titulo, "TxtCorpo"), U.Texto(descricao, "TxtDescricao"));
            ((TextBlock)textos.Children[0]).FontWeight = FontWeights.SemiBold;
            cb.Content = textos;
            AutomationProperties.SetName(cb, titulo);
            AutomationProperties.SetHelpText(cb, descricao);
            cb.Click += (s, e) => { muda(cb.IsChecked == true); Config.Salva(); };
            cb.Margin = new Thickness(0, 6, 0, 6);
            if (P.SoLeitura) cb.IsEnabled = false;
            chave = cb;
            return cb;
        }

        public FrameworkElement Monta()
        {
            var pilha = new StackPanel();
            CheckBox cbMedir, cbReligar, cbAgressivo, cbOc, cbVoz;
            string comoMede = jogo.MedeComLog
                ? "O CS2 escreve o FPS médio e o 1% low ao sair de um mapa. O Sato_fps lê e guarda abaixo. Jogue pelo menos 30 segundos."
                : "O Sato_fps conta os quadros pelo Windows enquanto o " + jogo.Nome + " está na frente. Menus entram na conta; alt-tab e carregamentos não. Jogue pelo menos 30 segundos.";
            if (!jogo.AnotaSozinho)
            {
                pilha.Children.Add(Opcao(P, "Medir o FPS da partida", comoMede, cfg.Medir, v => cfg.Medir = v, out cbMedir));
                var nota = new TextBox();
                nota.Style = U.Estilo("Campo");
                nota.Text = cfg.Nota ?? "";
                nota.MaxLength = 60;
                nota.Width = 280;
                nota.HorizontalAlignment = HorizontalAlignment.Left;
                nota.IsEnabled = !P.SoLeitura;
                AutomationProperties.SetName(nota, "Nota da medição");
                nota.LostFocus += (s, e) => { cfg.Nota = nota.Text.Trim(); Config.Salva(); };
                var linhaNota = U.Pilha(U.Texto("Nota da medição (ex.: tela cheia, sem overclock)", "TxtLegenda"), U.M(nota, 0, 6, 0, 0));
                linhaNota.Margin = new Thickness(52, 0, 0, 8);
                pilha.Children.Add(linhaNota);
            }
            pilha.Children.Add(Opcao(P, "Discord e TeamSpeak abaixo do jogo",
                "Continuam abertos para a voz, mas o jogo passa na frente na fila do processador. Volta ao normal quando o jogo fecha.",
                cfg.VozBaixa, v => cfg.VozBaixa = v, out cbVoz));
            pilha.Children.Add(Opcao(P, "Religar os serviços quando o jogo fechar",
                "Desligado, eles ficam parados até reiniciar o PC.", cfg.Religar, v => cfg.Religar = v, out cbReligar));
            pilha.Children.Add(Opcao(P, "Modo agressivo",
                "Para também serviços de outros programas instalados. Nunca mexe em anti-cheat, som, rede, vídeo ou periféricos.",
                cfg.Agressivo, v => { cfg.Agressivo = v; }, out cbAgressivo));
            CheckBox cbHard, cbHardVoz;
            FrameworkElement opVoz = null;
            pilha.Children.Add(Opcao(P, "Modo hard",
                "Fecha todos os programas da lista sem precisar marcar: Discord, apps de periféricos e o que mais estiver aberto. Só ficam o " + jogo.Nome + ", o " + jogo.Launcher + " e o anti-cheat.",
                cfg.Hard, v => { cfg.Hard = v; opVoz.Visibility = v ? Visibility.Visible : Visibility.Collapsed; if (candidatos != null) MostraProgramas(); }, out cbHard));
            opVoz = Opcao(P, "Manter Discord e TeamSpeak no modo hard", "Para conversar enquanto joga.",
                cfg.HardManterVoz, v => { cfg.HardManterVoz = v; if (candidatos != null) MostraProgramas(); }, out cbHardVoz);
            cbHardVoz.Margin = new Thickness(52, 0, 0, 6);
            opVoz.Visibility = cfg.Hard ? Visibility.Visible : Visibility.Collapsed;
            pilha.Children.Add(opVoz);
            bool amd = Hardware.FabricanteGpu() == "AMD";
            pilha.Children.Add(Opcao(P, "Overclock da placa de vídeo",
                amd ? "Só durante o jogo e dentro dos limites do driver. Volta sozinho quando o " + jogo.Nome + " fecha." +
                          (Saude.QuedaSemExplicacao() ? " O PC desligou sozinho há pouco tempo: descubra a causa antes de usar." : "")
                    : "Por enquanto só em placas AMD. Esta placa é " + Hardware.FabricanteGpu() + ".",
                cfg.Oc && amd, v => { cfg.Oc = v; lugarOc.Visibility = v ? Visibility.Visible : Visibility.Collapsed; }, out cbOc));
            ToolTipService.SetShowOnDisabled(cbOc, true);
            if (!amd) cbOc.IsEnabled = false;
            lugarOc = new ContentControl(); lugarOc.Focusable = false;
            lugarOc.Margin = new Thickness(52, 0, 0, 8);
            lugarOc.Visibility = cfg.Oc && amd ? Visibility.Visible : Visibility.Collapsed;
            pilha.Children.Add(lugarOc);

            pilha.Children.Add(U.Divisor(12, 16));
            resumoProgramas = U.Texto("Programas abertos", "TxtCartaoTitulo");
            var atualizar = U.Botao("Atualizar lista", "BtnFantasma", Icones.Restaurar, () => { var ignora = CarregaProgramas(); });
            atualizar.MinHeight = 32; atualizar.Padding = new Thickness(10, 4, 10, 4);
            var cab = new Grid();
            cab.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cab.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cab.Children.Add(U.Pilha(resumoProgramas, U.M(U.Texto("Marcados fecham quando o modo jogo começar. " + jogo.Launcher + ", anti-cheat e o próprio " + jogo.Nome + " nunca fecham.", "TxtDescricao"), 0, 2, 0, 0)));
            Grid.SetColumn(atualizar, 1);
            cab.Children.Add(atualizar);
            pilha.Children.Add(cab);
            lugarProgramas = new ContentControl(); lugarProgramas.Focusable = false;
            lugarProgramas.Margin = new Thickness(0, 8, 0, 0);
            lugarProgramas.Content = U.Carregando("Vendo o que está aberto...");
            pilha.Children.Add(lugarProgramas);

            pilha.Children.Add(U.Divisor(16, 16));
            jogar = U.Botao("Jogar no modo jogo", "BtnPrimario", Icones.Jogo, Jogar);
            jogar.MinHeight = 44; jogar.Padding = new Thickness(20, 10, 20, 10);
            var simular = U.Botao("Ver o que vai acontecer", "BtnSecundario", null, Simular);
            simular.Margin = new Thickness(12, 0, 0, 0);
            if (P.SoLeitura) { jogar.IsEnabled = false; jogar.ToolTip = "Abra o Sato_fps como administrador para usar o modo jogo."; }
            var texto = U.Texto("Esta janela fecha e volta sozinha com o resultado quando o " + jogo.Nome + " fechar.", "TxtDescricao");
            texto.VerticalAlignment = VerticalAlignment.Center; texto.Margin = new Thickness(16, 0, 0, 0);
            var acoes = new WrapPanel();
            acoes.Children.Add(jogar); acoes.Children.Add(simular);
            var linhaAcoes = new Grid();
            linhaAcoes.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            linhaAcoes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            linhaAcoes.Children.Add(acoes);
            Grid.SetColumn(texto, 1);
            linhaAcoes.Children.Add(texto);
            pilha.Children.Add(linhaAcoes);
            return U.Cartao(pilha);
        }

        public Task Carrega() { return Task.WhenAll(CarregaProgramas(), CarregaOc()); }

        // overclock: campos e o plano com os limites do driver
        async Task CarregaOc()
        {
            if (Hardware.FabricanteGpu() != "AMD") return;
            List<ItemOc> plano; int[] energia = null, memoria = null, clock = null;
            try
            {
                plano = await Task.Run(() =>
                {
                    if (!GpuAmd.Abre()) return null;
                    energia = GpuAmd.Le(GpuAmd.Energia); memoria = GpuAmd.Le(GpuAmd.Memoria); clock = GpuAmd.Le(GpuAmd.Clock);
                    return GpuAmd.Plano(cfg.OcEnergia, cfg.OcMemoria, cfg.OcClock);
                });
            }
            catch (Exception e) { lugarOc.Content = U.Texto("Não deu para ler o driver da AMD: " + Sistema.Explica(e), "TxtDescricao"); return; }
            if (plano == null) { lugarOc.Content = U.Texto("O driver da AMD não respondeu. Overclock indisponível.", "TxtDescricao"); return; }

            var linha = new WrapPanel();
            linha.Children.Add(Campo("Limite de energia (%)", cfg.OcEnergia, energia, "-1 = máximo do driver, 0 = não mexe", v => cfg.OcEnergia = v));
            linha.Children.Add(Campo("Memória (MHz)", cfg.OcMemoria, memoria, "0 = não mexe", v => cfg.OcMemoria = v));
            linha.Children.Add(Campo("Clock máximo (MHz)", cfg.OcClock, clock, "0 = não mexe", v => cfg.OcClock = v));
            var resumo = new StackPanel();
            resumo.Margin = new Thickness(0, 4, 0, 0);
            MostraPlano(resumo, plano);
            lugarOc.Content = U.Pilha(linha, resumo);
            lugarOc.Tag = resumo;
        }

        FrameworkElement Campo(string rotulo, int valor, int[] limites, string dica, Action<int> muda)
        {
            var t = new TextBox();
            t.Style = U.Estilo("Campo");
            t.Text = valor.ToString();
            t.Width = 150;
            t.IsEnabled = !P.SoLeitura;
            AutomationProperties.SetName(t, rotulo);
            string faixa = limites == null ? dica : "Driver: " + limites[0] + " a " + limites[1] + " · agora " + limites[2] + ". " + dica;
            t.ToolTip = faixa;
            t.LostFocus += async (s, e) =>
            {
                int n;
                if (!int.TryParse(t.Text.Trim(), out n)) { P.Avisa(rotulo + ": use só números.", "ambar"); return; }
                muda(n);
                Config.Salva();
                var resumo = lugarOc.Tag as StackPanel;
                if (resumo == null) return;
                var plano = await Task.Run(() => GpuAmd.Plano(cfg.OcEnergia, cfg.OcMemoria, cfg.OcClock));
                MostraPlano(resumo, plano);
            };
            var p = U.Pilha(U.Texto(rotulo, "TxtLegenda"), U.M(t, 0, 6, 0, 0), U.M(U.Texto(limites == null ? dica : "de " + limites[0] + " a " + limites[1], "TxtLegenda"), 0, 4, 0, 0));
            p.Margin = new Thickness(0, 0, 16, 8);
            return p;
        }

        void MostraPlano(StackPanel resumo, List<ItemOc> plano)
        {
            resumo.Children.Clear();
            if (plano.Count == 0) { resumo.Children.Add(U.Texto("Nada a mudar com esses valores.", "TxtDescricao")); return; }
            foreach (ItemOc i in plano)
            {
                var t = U.Texto(i.Nome + ": " + i.Antes + " → " + i.Novo + " " + i.Unidade + (i.Cabe ? "" : "  (fora do limite do driver: " + i.Min + " a " + i.Max + ")"), "TxtDescricao");
                if (!i.Cabe) t.Foreground = U.Cor("SeloRosa");
                resumo.Children.Add(t);
            }
        }

        async Task CarregaProgramas()
        {
            lugarProgramas.Content = U.Carregando("Vendo o que está aberto...");
            try { candidatos = await Task.Run(() => ModoJogo.Candidatos(cfg, jogo)); }
            catch (Exception e) { lugarProgramas.Content = U.Texto("Não deu para listar os programas: " + Sistema.Explica(e), "TxtDescricao"); return; }
            MostraProgramas();
        }

        void MostraProgramas()
        {
            if (candidatos.Count == 0)
            {
                resumoProgramas.Text = "Programas abertos";
                lugarProgramas.Content = U.Texto("Nenhum programa para fechar agora.", "TxtDescricao");
                return;
            }
            resumoProgramas.Text = "Programas abertos · " + candidatos.Count(c => ModoJogo.VaiFechar(c, cfg)) + " de " + candidatos.Count + " vão fechar" + (cfg.Hard ? " (modo hard)" : "");
            var lista = new StackPanel();
            foreach (Candidato c in candidatos.OrderByDescending(x => ModoJogo.VaiFechar(x, cfg)).ThenByDescending(x => x.MemoriaMB))
            {
                var cb = new CheckBox();
                cb.Style = U.Estilo("Marcar");
                cb.IsChecked = ModoJogo.VaiFechar(c, cfg);
                cb.Margin = new Thickness(0, 4, 0, 4);
                string det = c.Nome + ".exe" + (c.Quantos > 1 ? " ×" + c.Quantos : "") + " · " + c.MemoriaMB + " MB";
                if (c.SempreFecha) det += " · fecha sempre";
                else if (cfg.Hard) det += ModoJogo.VaiFechar(c, cfg) ? " · fecha no modo hard" : ModoHard.SempreFica(c.Nome) ? " · fica: som ou controle" : " · fica: voz";
                else if (!c.Fechar && c.Motivo != null) det += " · fica aberto: " + c.Motivo;
                var textos = U.Pilha(U.Texto(c.Descricao, "TxtCorpo"), U.Texto(det, "TxtDescricao"));
                ((TextBlock)textos.Children[1]).FontSize = 12;
                cb.Content = textos;
                AutomationProperties.SetName(cb, "Fechar " + c.Descricao);
                if (c.SempreFecha || P.SoLeitura || cfg.Hard) cb.IsEnabled = false;
                Candidato cand = c;
                cb.Click += (s, e) =>
                {
                    bool fechar = cb.IsChecked == true;
                    cand.Fechar = fechar;
                    cfg.Manter.RemoveAll(n => string.Equals(n, cand.Nome, StringComparison.OrdinalIgnoreCase));
                    cfg.Fechar.RemoveAll(n => string.Equals(n, cand.Nome, StringComparison.OrdinalIgnoreCase));
                    (fechar ? cfg.Fechar : cfg.Manter).Add(cand.Nome);
                    Config.Salva();
                    resumoProgramas.Text = "Programas abertos · " + candidatos.Count(x => ModoJogo.VaiFechar(x, cfg)) + " de " + candidatos.Count + " vão fechar";
                };
                lista.Children.Add(cb);
            }
            var rolagem = new ScrollViewer();
            rolagem.MaxHeight = 300;
            rolagem.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            rolagem.Content = lista;
            lugarProgramas.Content = rolagem;
        }

        async void Simular()
        {
            string texto = await P.Executa("Vendo o que o modo jogo faria...", () => ModoJogo.Simula(cfg, jogo));
            var t = U.Texto(texto, "TxtDescricao");
            t.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            t.FontSize = 12; t.LineHeight = 18;
            t.Foreground = U.Cor("Texto");
            await P.Pergunta("O que o modo jogo faria agora", t, "Fechar", null, "info", Icones.Jogo);
        }

        async void Jogar()
        {
            if (candidatos == null) await CarregaProgramas();
            if (candidatos == null) candidatos = new List<Candidato>();
            var fechar = candidatos.Where(c => ModoJogo.VaiFechar(c, cfg)).ToList();
            int servicos = await P.Executa("Preparando...", () => ModoJogo.ServicosAlvo(cfg.Agressivo).Count);
            var corpo = new StackPanel();
            if (fechar.Count > 0)
            {
                string nomes = string.Join(", ", fechar.Take(8).Select(c => c.Descricao)) + (fechar.Count > 8 ? " e mais " + (fechar.Count - 8) : "");
                corpo.Children.Add(Item(Icones.Janela, "Fecha " + U.Plural(fechar.Count, "programa", "programas"), nomes + ". Salve o que estiver aberto antes."));
            }
            corpo.Children.Add(Item(Icones.Chip, "Para " + U.Plural(servicos, "serviço", "serviços"),
                cfg.Religar ? "Eles voltam quando o " + jogo.Nome + " fechar." : "Ficam parados até reiniciar o PC."));
            if (cfg.VozBaixa)
                corpo.Children.Add(Item(Icones.Mensagem, "Discord e TeamSpeak abaixo do jogo", "Continuam abertos para a voz."));
            if (cfg.Oc && Hardware.FabricanteGpu() == "AMD")
                corpo.Children.Add(Item(Icones.Velocidade, "Liga o overclock", "Volta ao normal quando o " + jogo.Nome + " fechar."));
            if (jogo.AnotaSozinho) corpo.Children.Add(Item(Icones.Grafico, "O " + jogo.Nome + " anota o FPS", "O resultado de cada partida aparece nesta página."));
            string textoMedir = !cfg.Medir ? "Ligue \"Medir o FPS da partida\" para guardar o resultado."
                              : jogo.MedeComLog ? "Se a Steam perguntar sobre a opção de inicialização, aceite."
                              : "Conta os quadros enquanto o jogo estiver na frente.";
            if (!jogo.AnotaSozinho) corpo.Children.Add(Item(Icones.Grafico, cfg.Medir ? "Mede o FPS" : "Sem medição", textoMedir));
            if (!await P.Pergunta("Começar o modo jogo?", corpo, "Jogar", "Cancelar", "normal", Icones.Jogo)) return;

            Config.Salva();
            var escolha = candidatos.ToList();
            Action<string> progresso = s => P.Janela.Dispatcher.BeginInvoke(new Action(() => P.Ocupado(s)));
            P.Ocupado("Preparando o PC...");
            Resultado r;
            try { r = await P.Executa<Resultado>(null, () => ModoJogo.Inicia(jogo, cfg, escolha, progresso, true)); }
            catch (Exception e) { r = Resultado.Falha(Sistema.Explica(e)); }
            if (!r.Ok) { P.FimOcupado(); P.Mostra(r); return; }
            P.Ocupado("Pronto, bom jogo! " + r.Mensagem.Replace("\n", ". ") + ".");
            await Task.Delay(3500);
            Application.Current.Shutdown();
        }

        public static FrameworkElement Item(string icone, string titulo, string texto)
        {
            var g = new Grid();
            g.Margin = new Thickness(0, 0, 0, 12);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var ico = U.Icone(icone, 16, U.Cor("Secundaria"));
            ico.VerticalAlignment = VerticalAlignment.Top; ico.Margin = new Thickness(0, 2, 12, 0);
            g.Children.Add(ico);
            var t = U.Pilha(U.Texto(titulo, "TxtCorpo"), U.Texto(texto, "TxtDescricao"));
            ((TextBlock)t.Children[0]).FontWeight = FontWeights.SemiBold;
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }
    }

    // Tabela de medicoes de FPS e o destaque da ultima partida
    public static class MedicoesUi
    {
        // jogo: "CS2", "Valorant" ou null (todos, com a coluna Jogo)
        public static async Task Carrega(ContentControl lugarTabela, ContentControl lugarResultado, string jogo, bool forcarResultado, string textoVazio)
        {
            List<LinhaMedicao> h; string partida = null;
            try
            {
                h = await Task.Run(() => Medicao.Historico(12, jogo));
                if (h.Count > 0 && lugarResultado != null) partida = await Task.Run(() => PartidasUi.Da(h[0]));
            }
            catch (Exception e) { lugarTabela.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler as medições", Sistema.Explica(e))); return; }
            if (h.Count == 0)
            {
                lugarTabela.Content = U.Cartao(U.Vazio(Icones.Grafico, "Nenhuma medição ainda", textoVazio));
                return;
            }
            if (lugarResultado != null) MostraResultado(lugarResultado, h[0], forcarResultado, jogo == null, partida);
            bool comJogo = jogo == null;
            var cab = new List<string> { "Data" };
            if (comJogo) cab.Add("Jogo");
            cab.AddRange(new[] { "Nota", "Overclock", "Duração", "FPS médio", "1% low", "GPU" });
            int primeiroNumero = cab.IndexOf("Duração");
            var tabela = new Grid();
            for (int c = 0; c < cab.Count; c++)
            {
                bool larga = cab[c] == "Nota" || cab[c] == "Overclock";
                tabela.ColumnDefinitions.Add(new ColumnDefinition { Width = larga ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            }
            tabela.RowDefinitions.Add(new RowDefinition());
            for (int c = 0; c < cab.Count; c++) Celula(tabela, 0, c, cab[c], "TxtLegenda", c >= primeiroNumero);
            for (int i = 0; i < h.Count; i++)
            {
                LinhaMedicao m = h[i];
                tabela.RowDefinitions.Add(new RowDefinition());
                int c = 0;
                Celula(tabela, i + 1, c++, m.Data, "TxtDescricao", false);
                if (comJogo) Celula(tabela, i + 1, c++, m.Jogo, "TxtCorpo", false);
                Celula(tabela, i + 1, c++, string.IsNullOrEmpty(m.Nota) ? "—" : m.Nota, "TxtDescricao", false);
                Celula(tabela, i + 1, c++, string.IsNullOrEmpty(m.Oc) ? "—" : m.Oc, "TxtDescricao", false);
                Celula(tabela, i + 1, c++, Duracao(m.Segundos), "TxtDescricao", true);
                Celula(tabela, i + 1, c++, m.FpsMedio, "TxtCorpo", true).FontWeight = FontWeights.SemiBold;
                Celula(tabela, i + 1, c++, m.Fps1Low, "TxtCorpo", true);
                Celula(tabela, i + 1, c++, string.IsNullOrEmpty(m.UsoGpu) ? "—" : m.UsoGpu + "%", "TxtDescricao", true);
            }
            var abrir = U.Botao("Abrir planilha", "BtnSecundario", Icones.Pasta, () => Principal.Abre(Medicao.Csv));
            var pilha = U.Pilha(tabela, U.M(abrir, 0, 16, 0, 0));
            abrir.HorizontalAlignment = HorizontalAlignment.Left;
            lugarTabela.Content = U.Cartao(pilha);
        }

        public static TextBlock Celula(Grid g, int linha, int coluna, string texto, string estilo, bool direita)
        {
            var t = U.Texto(texto, estilo);
            t.Margin = new Thickness(coluna == 0 ? 0 : 16, linha == 0 ? 0 : 10, 0, 0);
            t.TextWrapping = TextWrapping.NoWrap;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            if (direita) { t.TextAlignment = TextAlignment.Right; t.HorizontalAlignment = HorizontalAlignment.Right; }
            t.SetValue(Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular);
            Grid.SetRow(t, linha); Grid.SetColumn(t, coluna);
            g.Children.Add(t);
            return t;
        }

        public static string Duracao(string segundos)
        {
            int s;
            if (!int.TryParse(segundos, out s)) return segundos;
            if (s < 60) return s + " s";
            return (s / 60) + " min" + (s % 60 > 0 ? " " + (s % 60) + " s" : "");
        }

        // destaque da ultima partida, se acabou de acontecer
        static void MostraResultado(ContentControl lugar, LinhaMedicao m, bool forcar, bool comJogo, string partida)
        {
            DateTime quando;
            bool recente = DateTime.TryParseExact(m.Data, "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out quando)
                           && (DateTime.Now - quando).TotalMinutes < 20;
            if (!recente && !forcar) return;
            int uso;
            int? usoGpu = int.TryParse(m.UsoGpu, out uso) ? uso : (int?)null;
            var numeros = new GradeResponsiva();
            numeros.LarguraMinima = 140; numeros.MaxColunas = 3; numeros.Espaco = 24;
            numeros.Children.Add(Numero(m.FpsMedio, "FPS médio"));
            numeros.Children.Add(Numero(m.Fps1Low, "1% low"));
            numeros.Children.Add(Numero(usoGpu.HasValue ? usoGpu + "%" : "—", "uso da GPU"));
            string detalhe = (comJogo ? m.Jogo + " · " : "") + m.Data + " · " + Duracao(m.Segundos) + (string.IsNullOrEmpty(m.Nota) ? "" : " · " + m.Nota);
            var pilha = U.Pilha(U.Linha(U.Selo("Última partida", "verde", Icones.Ok), U.M(U.Texto(detalhe, "TxtDescricao"), 8, 2, 0, 0)),
                                U.M(numeros, 0, 12, 0, 0));
            string dica = Medicao.Dica(usoGpu, Saude.QuedaSemExplicacao());
            if (dica != null) pilha.Children.Add(U.M(U.Texto(dica, "TxtDescricao"), 0, 12, 0, 0));
            if (partida != null)
            {
                var ver = U.Botao("Ver gráfico e engasgos", "BtnSecundario", Icones.Grafico, () => PartidasUi.Abre(partida));
                ver.HorizontalAlignment = HorizontalAlignment.Left;
                pilha.Children.Add(U.M(ver, 0, 16, 0, 0));
            }
            var cartao = U.Cartao(pilha);
            cartao.BorderBrush = U.Cor("BordaForte");
            cartao.Margin = new Thickness(0, 0, 0, 24);
            lugar.Content = cartao;
        }

        static FrameworkElement Numero(string valor, string rotulo)
        {
            return U.Pilha(U.Texto(valor, "TxtNumero"), U.Texto(rotulo, "TxtLegenda"));
        }
    }
}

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
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Sato_fps.Ui
{
    // Laboratorio: mede o jogo antes e depois de um ajuste e diz se funcionou mesmo
    public class PaginaLaboratorio : Pagina
    {
        public override string Id { get { return "laboratorio"; } }
        public override string Nome { get { return "Laboratório"; } }
        public override string Icone { get { return Icones.Lab; } }
        public override string Grupo { get { return "Jogar"; } }

        const string Teclas = "Ctrl+Shift+F10", SoAdmin = "Abra o Sato_fps como administrador para usar o Laboratório.";

        class Opcao { public string Id, Titulo, Detalhe, Aviso; public bool Pede, Inverso; public int Ordem; }

        ContentControl lugar, lugarHistorico;
        DispatcherTimer relogio;
        string desenhado;                // o que esta na tela: so desenha de novo quando muda
        TextBlock contagem;              // "23 de 60 segundos"
        Border barra; FrameworkElement trilho;
        string ver;                      // resultado aberto pelo historico
        string dispensado;               // resultado ja visto (sem administrador nao da para gravar isso)
        string escolhido = Laboratorio.IdHard;
        int porLado = Laboratorio.Maximo;
        bool ocupada;

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("Laboratório",
                "Descubra se um ajuste funciona mesmo no seu PC. O app mede o jogo antes e depois, na mesma cena, e só dá o veredito se a diferença for maior que o acaso.", null));
            lugar = new ContentControl(); lugar.Focusable = false;
            lugar.Content = U.Cartao(U.Carregando("Lendo os testes..."));
            raiz.Children.Add(lugar);
            lugarHistorico = new ContentControl(); lugarHistorico.Focusable = false;
            raiz.Children.Add(lugarHistorico);
            raiz.Children.Add(U.Secao("O que o veredito garante", "E o que ele não garante."));
            raiz.Children.Add(Criterio());

            desenhado = null;
            if (relogio != null) relogio.Stop();
            relogio = new DispatcherTimer();
            relogio.Interval = TimeSpan.FromSeconds(1);
            relogio.Tick += async (s, e) =>
            {
                if (P.Atual != this) { relogio.Stop(); return; }
                if (!ocupada) await Atualiza();
            };
            relogio.Start();
            Pronta = Atualiza();
            return raiz;
        }

        async Task Atualiza()
        {
            try { await Mostra(); }
            catch (Exception e)
            {
                if (relogio != null) relogio.Stop();       // sem isto o mesmo erro voltaria a cada segundo
                Log.Escreve("lab", "tela", e.ToString());
                lugar.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para abrir os testes", Sistema.Explica(e)));
            }
        }

        // Le o arquivo e o processo escondido; troca a tela so se algo mudou
        async Task Mostra()
        {
            ArquivoLab arq = null; EstadoLab est = null; bool reiniciar = false;
            await Task.Run(() =>
            {
                arq = Laboratorio.Le(); est = Laboratorio.Rodando();
                reiniciar = arq.Atual != null && arq.Atual.FaltaReiniciar(Sistema.Boot);
            });
            Experimento e = arq.Atual;
            Experimento res = e != null ? null : ver != null ? arq.Historico.FirstOrDefault(x => x.Id == ver) : arq.Historico.FirstOrDefault(x => !x.Visto && x.Id != dispensado);
            string agora = e != null ? string.Join("|", e.Id, e.Passo, e.LadoAgora.Count, reiniciar, est == null ? "-" : est.Estado + est.Aviso)
                         : res != null ? "fim" + res.Id : "escolher";
            agora += "|" + arq.Historico.Count;
            if (agora != desenhado)
            {
                desenhado = agora;
                contagem = null; barra = null;
                lugarHistorico.Content = Historico(arq.Historico, res);
                if (e != null) lugar.Content = Andamento(e, est, reiniciar);
                else if (res != null) await MostraResultado(res);
                else await MostraEscolha(arq.Historico);
            }
            if (est != null) Conta(est);
        }

        void Redesenha() { desenhado = null; var ignora = Atualiza(); }

        // ---------------- escolher ----------------
        async Task MostraEscolha(List<Experimento> historico)
        {
            var fora = new List<string>();
            List<Opcao> l = await Task.Run(() => Opcoes(fora));
            Opcao atual = l.FirstOrDefault(o => o.Id == escolhido) ?? l[0];

            var pilha = new StackPanel();
            pilha.Children.Add(U.Texto("O que você quer testar?", "TxtCartaoTitulo"));
            pilha.Children.Add(U.M(U.Texto("Um por vez. Se mudar duas coisas juntas, não dá para saber qual delas fez efeito.", "TxtDescricao"), 0, 4, 0, 12));
            var aviso = U.Texto("", "TxtDescricao");
            var grade = new GradeResponsiva();
            grade.LarguraMinima = 300; grade.MaxColunas = 2; grade.Espaco = 8;
            Action mostraAviso = () =>
            {
                aviso.Text = atual.Aviso ?? "";
                aviso.Visibility = atual.Aviso == null ? Visibility.Collapsed : Visibility.Visible;
            };
            foreach (Opcao o in l)
            {
                Opcao esta = o;
                var rb = new RadioButton();
                rb.Style = U.Estilo("CartaoOpcao"); rb.GroupName = "lab-ajuste"; rb.IsChecked = o == atual;
                var t = U.Pilha(U.Texto(o.Titulo, "TxtCorpo"), U.Texto(o.Detalhe, "TxtDescricao"));
                ((TextBlock)t.Children[0]).FontWeight = FontWeights.SemiBold;
                rb.Content = t;
                AutomationProperties.SetName(rb, o.Titulo); AutomationProperties.SetHelpText(rb, o.Detalhe);
                rb.Checked += (s, e) => { atual = esta; escolhido = esta.Id; mostraAviso(); };
                grade.Children.Add(rb);
            }
            var rolagem = new ScrollViewer();
            rolagem.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; rolagem.MaxHeight = 330;
            grade.Margin = new Thickness(0, 0, 12, 0);
            rolagem.Content = grade;
            pilha.Children.Add(rolagem);
            aviso.Margin = new Thickness(0, 12, 0, 0);
            pilha.Children.Add(aviso);
            mostraAviso();
            if (fora.Count > 0)
            {
                var f = U.Texto("Ficaram de fora: " + string.Join("; ", fora) + ".", "TxtLegenda");
                f.FontWeight = FontWeights.Normal;
                pilha.Children.Add(U.M(f, 0, 12, 0, 0));
            }

            pilha.Children.Add(U.Divisor(16, 16));
            pilha.Children.Add(U.Texto("Quantas medições de cada lado?", "TxtCartaoTitulo"));
            var quanto = U.Texto("", "TxtDescricao");
            quanto.VerticalAlignment = VerticalAlignment.Center; quanto.Margin = new Thickness(16, 0, 0, 0);
            Action mostraQuanto = () => quanto.Text = porLado == 3 ? "Uns 15 minutos no total. Só pega diferença grande." : porLado == 4 ? "Uns 17 minutos no total." : "Uns 20 minutos no total. É o que mais acerta: prefira este.";
            var abas = new Border();
            abas.Background = U.Cor("Fundo"); abas.BorderBrush = U.Cor("Borda"); abas.BorderThickness = new Thickness(1);
            abas.CornerRadius = new CornerRadius(12); abas.Padding = new Thickness(4);
            var linha = U.Linha();
            for (int n = Laboratorio.Minimo; n <= Laboratorio.Maximo; n++)
            {
                int este = n;
                var rb = new RadioButton();
                rb.Style = U.Estilo("Aba"); rb.GroupName = "lab-quantas"; rb.Content = n.ToString(); rb.IsChecked = n == porLado;
                AutomationProperties.SetName(rb, n + " medições de cada lado");
                rb.Checked += (s, e) => { porLado = este; mostraQuanto(); };
                linha.Children.Add(rb);
            }
            abas.Child = linha;
            mostraQuanto();
            var qts = new Grid();
            qts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            qts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(quanto, 1);
            qts.Children.Add(abas); qts.Children.Add(quanto);
            pilha.Children.Add(U.M(qts, 0, 12, 0, 20));

            var comecar = U.Botao("Começar o teste", "BtnPrimario", Icones.Lab, () => Comeca(atual.Id, atual.Titulo, atual.Pede, atual.Inverso, porLado));
            comecar.HorizontalAlignment = HorizontalAlignment.Left;
            Trava(comecar);
            pilha.Children.Add(comecar);

            var tudo = U.Pilha(U.Cartao(pilha));
            if (historico.Count == 0)
            {
                tudo.Children.Add(U.Secao("Como funciona", null));
                tudo.Children.Add(ComoFunciona());
            }
            lugar.Content = tudo;
        }

        static List<Opcao> Opcoes(List<string> fora)
        {
            var l = new List<Opcao>();
            var hard = new Opcao();
            hard.Id = Laboratorio.IdHard; hard.Titulo = "Modo hard"; hard.Detalhe = "Mede com os programas abertos, fecha tudo e mede de novo.";
            hard.Aviso = "Para o teste valer, comece com os programas que você costuma deixar abertos enquanto joga.";
            l.Add(hard);
            var jaEstavam = new List<string>(); var naoServem = new List<string>(); var esperam = new List<string>();
            foreach (Ajuste a in Catalogo.Todos().Where(Laboratorio.MexeNoJogo))
            {
                Situacao s = a.Le();
                if (Laboratorio.NaoTesta(s) != null)
                {
                    (s.Estado == Estado.NaoSeAplica ? naoServem : s.Estado == Estado.JaEstava ? jaEstavam : esperam).Add(a.Titulo);
                    continue;
                }
                var o = new Opcao();
                o.Id = a.Id; o.Titulo = a.Titulo; o.Pede = a.PedeReinicio; o.Inverso = s.Estado == Estado.Ativo;
                bool prometeFps = a.Efeitos.Contains("Mais FPS");
                o.Detalhe = (o.Inverso ? "Já está ativo: mede com ele, desfaz e mede sem." : "Mede sem ele, aplica e mede com ele.") + (a.PedeReinicio ? " Pede reiniciar." : "");
                if (!prometeFps && !a.Efeitos.Contains("Menos coisa rodando"))
                    o.Aviso = "Este ajuste promete " + string.Join(" e ", a.Efeitos.Select(x => x.ToLower())) + ". O Laboratório só mede FPS e travadinhas, então ele pode dar Igual e mesmo assim fazer o que promete.";
                o.Ordem = (prometeFps ? 0 : 2) + (o.Inverso ? 1 : 0);
                l.Add(o);
            }
            if (jaEstavam.Count > 0) fora.Add(string.Join(", ", jaEstavam) + " (já estavam assim antes do Sato_fps, então não dá para desligar e comparar)");
            if (naoServem.Count > 0) fora.Add(string.Join(", ", naoServem) + " (não servem para este PC)");
            if (esperam.Count > 0) fora.Add(string.Join(", ", esperam) + " (esperando o PC reiniciar)");
            return l.OrderBy(o => o.Ordem).ToList();       // o modo hard e o primeiro da ordem 0
        }

        static FrameworkElement ComoFunciona()
        {
            var g = new GradeResponsiva();
            g.LarguraMinima = 190; g.MaxColunas = 4; g.Espaco = 16;
            g.Children.Add(Passo("1", "Meça antes", "No jogo, aperte " + Teclas + " e jogue 60 segundos. Repita na mesma cena."));
            g.Children.Add(Passo("2", "Mude uma coisa", "O app aplica o ajuste. Se ele pedir para reiniciar o PC, o teste espera e continua depois."));
            g.Children.Add(Passo("3", "Meça depois", "Mesma cena, mesmo caminho, mesmo número de medições."));
            g.Children.Add(Passo("4", "Veja o veredito", "Melhorou, piorou, igual ou inconclusivo, com os números dos dois lados."));
            return g;
        }

        static Border Passo(string numero, string titulo, string texto)
        {
            return U.Cartao(U.Pilha(Bola(numero, "violeta"), U.M(U.Texto(titulo, "TxtCartaoTitulo"), 0, 12, 0, 4), U.Texto(texto, "TxtDescricao")));
        }

        static Border Bola(string texto, string tipo)
        {
            var b = new Border();
            b.Width = 26; b.Height = 26; b.CornerRadius = new CornerRadius(13); b.Background = U.Fundo(tipo);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            TextBlock t;
            if (texto == null) t = U.Icone(Icones.Ok, 12, U.Frente(tipo));
            else { t = new TextBlock(); t.Text = texto; t.FontSize = 13; t.FontWeight = FontWeights.SemiBold; t.Foreground = U.Frente(tipo); }
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;
            return b;
        }

        // ---------------- teste em andamento ----------------
        FrameworkElement Andamento(Experimento e, EstadoLab est, bool reiniciar)
        {
            var pilha = new StackPanel();
            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.Children.Add(U.Pilha(U.Texto("Testando: " + e.Titulo, "TxtCartaoTitulo"),
                U.M(U.Texto(e.Jogo == null ? "O jogo da primeira medição fica valendo para o teste inteiro." : "Jogo: " + e.Jogo, "TxtDescricao"), 0, 2, 0, 0)));
            var cancelar = U.Botao("Cancelar o teste", "BtnSecundario", Icones.Parar, () => Cancela(e));
            Trava(cancelar);
            Grid.SetColumn(cancelar, 1);
            topo.Children.Add(cancelar);
            pilha.Children.Add(topo);
            pilha.Children.Add(U.M(Trilha(e), 0, 16, 0, 0));
            pilha.Children.Add(U.Divisor(16, 20));

            if (reiniciar) PedeReinicio(pilha, e);
            else if (e.Passo == "mudar") HoraDeMudar(pilha, e);
            else Medir(pilha, e, est);
            return U.Cartao(pilha);
        }

        // 1 Medir sem > 2 Aplicar > 3 Medir com > 4 Resultado
        static FrameworkElement Trilha(Experimento e)
        {
            string[] nomes = { "Medir " + (e.Inverso ? "com" : "sem"), e.EhHard ? "Fechar tudo" : e.Inverso ? "Desfazer" : "Aplicar", "Medir " + (e.Inverso ? "sem" : "com"), "Resultado" };
            int agora = e.Passo == "antes" ? 0 : e.Passo == "mudar" ? 1 : 2;
            var f = U.Fluxo();
            for (int i = 0; i < nomes.Length; i++)
            {
                var t = U.Texto(nomes[i], "TxtCorpo");
                t.VerticalAlignment = VerticalAlignment.Center;
                if (i == agora) t.FontWeight = FontWeights.SemiBold; else t.Foreground = U.Cor("TextoSec");
                var l = U.Linha(Bola(i < agora ? null : (i + 1).ToString(), i < agora ? "verde" : i == agora ? "violeta" : "neutro"), U.M(t, 8, 0, 0, 0));
                if (i < nomes.Length - 1) l.Children.Add(U.M(U.Icone("\uE76C", 10, U.Cor("TextoSec")), 14, 0, 14, 0));
                AutomationProperties.SetName(l, nomes[i] + (i < agora ? ": pronto" : i == agora ? ": agora" : ""));
                f.Children.Add(l);
            }
            return f;
        }

        void Medir(StackPanel pilha, Experimento e, EstadoLab est)
        {
            int feitas = e.LadoAgora.Count;
            string lado = e.EhHard ? (e.ComAjuste ? "com tudo fechado" : "com os programas de sempre abertos") : e.ComAjuste ? "com o ajuste" : "sem o ajuste";
            pilha.Children.Add(U.Texto("Meça " + lado + ": " + feitas + " de " + e.PorLado, "TxtSecao"));

            // o que esta acontecendo agora
            Border faixa;
            if (est == null)
                faixa = U.Faixa("ambar", Icones.Aviso, "O atalho está desligado", "Ele desliga sozinho quando você para de medir por " + Laboratorio.MinutosParado + " minutos ou reinicia o PC.",
                                Trava(U.Botao("Ligar o atalho", "BtnPrimario", null, LigaAtalho)));
            else if (est.Estado == "esperando")
                faixa = U.Faixa("verde", Icones.Ok, "Atalho ligado: " + Teclas, "Vá para o jogo, comece a cena e aperte. Pode fechar esta janela: o teste continua.", null);
            else
            {
                bool pausa = est.Estado == "pausado";
                faixa = U.Faixa(pausa ? "ambar" : "violeta", pausa ? Icones.Aviso : Icones.Velocidade, pausa ? "Pausado: o jogo saiu da frente" : "Medindo", " ", null);
                contagem = ((StackPanel)((Grid)faixa.Child).Children[1]).Children.OfType<TextBlock>().Last();
                trilho = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = U.Cor("Chip"), Margin = new Thickness(0, 10, 0, 2) };
                barra = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = U.Cor("Ligado"), HorizontalAlignment = HorizontalAlignment.Left };
                ((Border)trilho).Child = barra;
                ((StackPanel)((Grid)faixa.Child).Children[1]).Children.Add(trilho);
                trilho.SizeChanged += (s, a) => Conta(est);
            }
            faixa.Margin = new Thickness(0, 12, 0, 0);
            pilha.Children.Add(faixa);
            if (est != null && est.Aviso != null && est.Estado == "esperando")
            {
                var ruim = U.Faixa("ambar", Icones.Aviso, "A última tentativa não contou", est.Aviso, null);
                ruim.Margin = new Thickness(0, 8, 0, 0);
                pilha.Children.Add(ruim);
            }

            pilha.Children.Add(U.M(Quadradinhos(e.LadoAgora, e.PorLado), 0, 16, 0, 0));
            if (feitas > 0) pilha.Children.Add(Descartar());

            pilha.Children.Add(U.Divisor(16, 16));
            if (e.Passo == "antes")
            {
                pilha.Children.Add(ModoJogoUi.Item(Icones.Jogo, "Escolha uma cena que dê para repetir igual", "Treino, mapa do workshop, replay ou uma área sem outros jogadores. Partida online muda demais e quase sempre dá inconclusivo."));
                pilha.Children.Add(ModoJogoUi.Item(Icones.Relogio, "Jogue 2 minutos antes da primeira", "Com o jogo recém-aberto o atalho recusa: a primeira medição costuma sair diferente das outras."));
            }
            else
                pilha.Children.Add(ModoJogoUi.Item(Icones.Jogo, "Mesma cena, mesmo caminho", "Faça exatamente o que você fez no primeiro lado. Se o jogo acabou de abrir, jogue 2 minutos antes."));
            pilha.Children.Add(ModoJogoUi.Item(Icones.Tocar, "Aperte " + Teclas + " e repita o mesmo caminho por 60 segundos", "O bipe que sobe é o começo. Dois bipes iguais: terminou, volte ao ponto de partida e aperte de novo. Bipe grave: não contou, e o motivo aparece aqui. Apertar no meio para a medição."));
            pilha.Children.Add(ModoJogoUi.Item(Icones.Bloqueio, "Não mude mais nada", "Nem gráficos, nem resolução, nem os programas abertos, até o teste terminar."));
            var sons = U.Linha(U.M(U.Texto("Ouvir os bipes:", "TxtDescricao"), 28, 0, 4, 0));
            ((TextBlock)sons.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            foreach (string[] b in new[] { new[] { "começou", "comecou" }, new[] { "terminou", "terminou" }, new[] { "lado completo", "completo" }, new[] { "não contou", "recusou" } })
            {
                string som = b[1];
                var bt = U.Botao(b[0], "BtnFantasma", null, () => Task.Run(() => Laboratorio.Toca(som)));
                bt.MinHeight = 32; bt.Padding = new Thickness(10, 4, 10, 4);
                sons.Children.Add(bt);
            }
            pilha.Children.Add(sons);
        }

        void Conta(EstadoLab est)
        {
            if (contagem == null) return;
            DateTime t;
            double s = est.Contados;
            if (est.Estado == "medindo" && DateTime.TryParse(est.Desde, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) s += Math.Max(0, (DateTime.Now - t).TotalSeconds);
            s = Math.Min(Laboratorio.SegundosMedicao, s);
            contagem.Text = (int)s + " de " + Laboratorio.SegundosMedicao + " segundos" + (est.Estado == "pausado" ? ". Volte logo: depois de 10 segundos fora do jogo a medição não conta." : ".");
            if (barra != null && trilho.ActualWidth > 0) barra.Width = trilho.ActualWidth * s / Laboratorio.SegundosMedicao;
        }

        // As medicoes deste lado: as prontas com os numeros e as que faltam vazias
        static FrameworkElement Quadradinhos(List<MedidaLab> l, int total)
        {
            var g = new GradeResponsiva();
            g.LarguraMinima = 130; g.MaxColunas = 5; g.Espaco = 8;
            for (int i = 0; i < Math.Max(total, l.Count); i++)
            {
                MedidaLab m = i < l.Count ? l[i] : null;
                var b = new Border();
                b.CornerRadius = new CornerRadius(10); b.Padding = new Thickness(12, 10, 12, 10); b.BorderThickness = new Thickness(1);
                b.BorderBrush = U.Cor("Borda"); b.Background = m == null ? null : U.Cor("Fundo");
                var n = U.Texto(m == null ? "falta" : Math.Round(m.Media) + " FPS", "TxtCorpo");
                if (m != null) n.FontWeight = FontWeights.SemiBold; else n.Foreground = U.Cor("TextoSec");
                b.Child = U.Pilha(U.Texto((i + 1) + "ª medição", "TxtLegenda"), U.M(n, 0, 4, 0, 0), U.Texto(m == null ? " " : "1% low " + Math.Round(m.Low1), "TxtDescricao"));
                g.Children.Add(b);
            }
            return g;
        }

        Button Descartar()
        {
            var b = U.Botao("Descartar a última", "BtnFantasma", Icones.Desfazer, async () =>
            {
                if (!await P.Pergunta("Descartar a última medição?", "Só faça isso se algo deu errado no jogo: você morreu, saiu do caminho ou apareceu uma janela. Tirar um número só porque ele saiu ruim estraga o teste.", "Descartar", "Cancelar", "normal", Icones.Desfazer)) return;
                await P.Executa("Descartando...", () => { Laboratorio.DescartaUltima(); return 0; });
                if (Laboratorio.Rodando() == null) LigaAtalho(); else Redesenha();
            });
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.MinHeight = 36; b.Padding = new Thickness(10, 6, 10, 6);
            b.Margin = new Thickness(0, 8, 0, 0);
            Trava(b);
            return b;
        }

        void HoraDeMudar(StackPanel pilha, Experimento e)
        {
            Ajuste a = e.EhHard ? null : Catalogo.Busca(e.Ajuste);
            pilha.Children.Add(U.Texto(e.EhHard ? "Hora de fechar tudo" : e.Inverso ? "Hora de desfazer o ajuste" : "Hora de aplicar o ajuste", "TxtSecao"));
            pilha.Children.Add(U.M(U.Texto("O primeiro lado está completo.", "TxtDescricao"), 0, 4, 0, 16));
            pilha.Children.Add(Quadradinhos(e.Antes, e.PorLado));
            pilha.Children.Add(Descartar());
            pilha.Children.Add(U.Divisor(16, 16));
            if (e.EhHard)
                pilha.Children.Add(ModoJogoUi.Item(Icones.Raio, "Deixe o jogo aberto", "O modo hard fecha todos os outros programas e deixa o jogo. Salve o que estiver aberto antes. Esta janela continua aberta."));
            else
            {
                pilha.Children.Add(ModoJogoUi.Item(Icones.Jogo, "Feche o jogo primeiro", "Muito ajuste só vale quando o jogo abre de novo."));
                if (e.PedeReinicio) pilha.Children.Add(ModoJogoUi.Item(Icones.Restaurar, "Este ajuste pede reiniciar o PC", "O teste fica guardado e continua daqui quando o PC voltar."));
                if (a != null && !e.Inverso && !string.IsNullOrEmpty(a.Descricao)) pilha.Children.Add(ModoJogoUi.Item(Icones.Info, a.Titulo, a.Descricao));
            }
            var mudar = U.Botao(e.EhHard ? "Fechar tudo" : e.Inverso ? "Desfazer o ajuste" : "Aplicar o ajuste", "BtnPrimario", e.Inverso ? Icones.Desfazer : Icones.Raio, () => FazMudanca(e, a));
            mudar.HorizontalAlignment = HorizontalAlignment.Left;
            mudar.Margin = new Thickness(0, 4, 0, 0);
            Trava(mudar);
            pilha.Children.Add(mudar);
        }

        static void PedeReinicio(StackPanel pilha, Experimento e)
        {
            pilha.Children.Add(U.Texto("Reinicie o PC para continuar", "TxtSecao"));
            pilha.Children.Add(U.M(U.Texto("O ajuste foi " + (e.Inverso ? "desfeito" : "aplicado") + ", mas só vale depois de reiniciar. O teste está guardado.", "TxtDescricao"), 0, 4, 0, 16));
            pilha.Children.Add(ModoJogoUi.Item(Icones.Restaurar, "Reinicie", "Use o botão no topo da página ou o menu Iniciar. Escolha Reiniciar: desligar e ligar pode não bastar."));
            pilha.Children.Add(ModoJogoUi.Item(Icones.Lab, "Abra o Sato_fps de novo", "Ele volta direto para este teste, no passo de medir o segundo lado."));
        }

        // ---------------- acoes ----------------
        Button Trava(Button b)
        {
            if (P.SoLeitura) { b.IsEnabled = false; b.ToolTip = SoAdmin; }
            return b;
        }

        async void Comeca(string id, string titulo, bool pede, bool inverso, int quantas)
        {
            ver = null;
            await P.Executa("Preparando o teste...", () => { Laboratorio.Novo(id, titulo, pede, inverso, quantas); return 0; });
            LigaAtalho();
        }

        async void LigaAtalho()
        {
            Resultado r = await P.Executa("Ligando o atalho...", () => Laboratorio.LigaAtalho());
            Redesenha();
            if (!r.Ok) P.Mostra(r);
        }

        async void Cancela(Experimento e)
        {
            string fica = e.Passo != "depois" || e.EhHard ? "" : e.Inverso ? " O ajuste continua desfeito: para voltar com ele, use a página Ajustes do Windows." : " O ajuste continua aplicado: para tirar, use a página Ajustes do Windows.";
            if (!await P.Pergunta("Cancelar este teste?", "As medições feitas até agora são apagadas." + fica, "Cancelar o teste", "Continuar testando", "perigo", Icones.Parar)) return;
            await P.Executa("Cancelando...", () => { Laboratorio.Cancela(); return 0; });
            Redesenha();
        }

        async void FazMudanca(Experimento e, Ajuste a)
        {
            ocupada = true;
            try
            {
                if (e.EhHard)
                {
                    List<JogoAberto> jogos = await P.Executa("Procurando o jogo...", () => ModoHard.Jogos());
                    var esc = new ModoHardUi.Escolha();
                    if (!await ModoHardUi.Janela(P, jogos, esc)) return;
                    bool voz = Config.Atual.HardManterVoz;
                    Resultado r = await P.Executa("Fechando tudo...", () => ModoHard.Executa(esc.Jogo, voz, s => { }));
                    P.Mostra(r);
                    if (!r.Ok) return;
                }
                else
                {
                    if (a == null) { P.Mostra(Resultado.Falha("Este ajuste não existe mais no app. Cancele o teste.")); return; }
                    // se a pessoa ja mudou pela pagina de ajustes, segue
                    if (await P.Executa("Lendo o ajuste...", () => Laboratorio.Ligado(a)) == e.Inverso)
                    {
                        Resultado r = e.Inverso ? await P.Desfaz(a) : await P.Aplica(a);
                        if (r == null || !r.Ok) return;
                        if (await P.Executa("Conferindo...", () => Laboratorio.Ligado(a)) == e.Inverso)
                        {
                            P.Mostra(Resultado.Falha(e.Inverso ? "O Windows já estava assim antes do Sato_fps, então desfazer não desligou o ajuste. Não dá para medir sem ele: cancele o teste."
                                                               : "O Windows não ficou com o ajuste ligado. Cancele o teste."));
                            return;
                        }
                    }
                }
                await P.Executa("Guardando...", () => { Laboratorio.Mudou(); return 0; });
                if (!e.PedeReinicio)
                {
                    Resultado at = await P.Executa("Ligando o atalho...", () => Laboratorio.LigaAtalho());
                    if (!at.Ok) P.Mostra(at);
                }
            }
            catch (Exception ex) { P.Mostra(Resultado.Falha("Não deu certo: " + Sistema.Explica(ex))); }
            finally { ocupada = false; Redesenha(); }
        }

        // ---------------- resultado ----------------
        public static string Tipo(Analise a)
        {
            switch (a.Veredito)
            {
                case Veredito.Melhorou: return "verde";
                case Veredito.Piorou: return "rosa";
                case Veredito.Igual: return "neutro";
                default: return "ambar";
            }
        }

        static string Glifo(Analise a)
        {
            switch (a.Veredito)
            {
                case Veredito.Melhorou: return Icones.Ok;
                case Veredito.Piorou: return "\uE74B";          // seta para baixo
                case Veredito.Igual: return "\uE94E";           // sinal de igual
                default: return a.Motivo == "misto" ? Icones.Aviso : Icones.Ajuda;
            }
        }

        async Task MostraResultado(Experimento e)
        {
            Analise a = Laboratorio.Julga(e);
            Ajuste ajuste = e.EhHard ? null : Catalogo.Busca(e.Ajuste);
            Situacao s = ajuste == null ? new Situacao() : await Task.Run(() => ajuste.Le());

            var pilha = new StackPanel();
            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bloco = U.BlocoIcone(Glifo(a), Tipo(a), 52);
            bloco.VerticalAlignment = VerticalAlignment.Top;
            topo.Children.Add(bloco);
            var titulo = U.Texto(Laboratorio.NomeVeredito(a), "TxtTituloPagina");
            titulo.SetValue(AutomationProperties.HeadingLevelProperty, AutomationHeadingLevel.Level2);
            var textos = U.Pilha(U.Texto(e.Titulo + (e.Jogo == null ? "" : " · " + e.Jogo) + " · " + Data(e.Terminou), "TxtDescricao"), titulo, U.M(U.Texto(Laboratorio.Explica(a), "TxtCorpo"), 0, 6, 0, 0));
            textos.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(textos, 1);
            topo.Children.Add(textos);
            pilha.Children.Add(topo);

            pilha.Children.Add(U.Divisor(20, 16));
            pilha.Children.Add(Tabela(a, e.EhHard));
            var graficos = new GradeResponsiva();
            graficos.LarguraMinima = 320; graficos.MaxColunas = 2; graficos.Espaco = 32;
            graficos.Children.Add(new GraficoLados("FPS médio", e.Sem.Select(m => m.Media), e.Com.Select(m => m.Media), a.Media));
            graficos.Children.Add(new GraficoLados("1% low", e.Sem.Select(m => m.Low1), e.Com.Select(m => m.Low1), a.Low));
            pilha.Children.Add(U.M(graficos, 0, 24, 0, 0));
            pilha.Children.Add(U.M(U.Texto("Cada ponto é uma medição de 60 segundos e o traço é a mediana. A faixa mostra até onde o número pode ir sozinho, sem mudar nada: a diferença só conta quando o traço de baixo sai dela.", "TxtDescricao"), 0, 12, 0, 0));

            bool contrario = ajuste != null && (s.Estado == Estado.Ativo) != e.Inverso && Laboratorio.NaoTesta(s) == null;    // da para repetir na outra ordem
            string conselho = Conselho(e, a, contrario);
            pilha.Children.Add(U.Divisor(20, 16));
            if (conselho != null) pilha.Children.Add(U.M(U.Texto(conselho, "TxtCorpo"), 0, 0, 0, 16));
            var botoes = U.Fluxo();
            bool ajudou = a.Veredito == Veredito.Melhorou, claro = ajudou || a.Veredito == Veredito.Piorou;
            if (ajuste != null && !ajudou && s.TemBackup)
                botoes.Children.Add(Trava(U.Botao("Desfazer o ajuste", "BtnPrimario", Icones.Desfazer, async () => { await P.Desfaz(ajuste); Redesenha(); })));
            else if (ajuste != null && ajudou && s.Estado == Estado.Disponivel)
                botoes.Children.Add(Trava(U.Botao("Aplicar o ajuste", "BtnPrimario", Icones.Raio, async () => { await P.Aplica(ajuste); Redesenha(); })));
            if (ajuste != null && Laboratorio.NaoTesta(s) == null)
                botoes.Children.Add(Trava(U.Botao(claro && contrario ? "Confirmar ao contrário" : "Testar de novo", "BtnSecundario", Icones.Lab,
                    () => Comeca(e.Ajuste, e.Titulo, e.PedeReinicio, s.Estado == Estado.Ativo, claro ? e.PorLado : Laboratorio.Maximo))));
            botoes.Children.Add(U.Botao(ver != null ? "Voltar" : "Testar outro ajuste", "BtnSecundario", null, async () =>
            {
                bool gravar = ver == null && !P.SoLeitura;
                ver = null; dispensado = e.Id;
                if (gravar) await P.Executa("Guardando...", () => { Laboratorio.MarcaVisto(); return 0; });
                Redesenha();
            }));
            foreach (Button b in botoes.Children) b.Margin = new Thickness(0, 0, 8, 0);
            pilha.Children.Add(botoes);
            var cartao = U.Cartao(pilha);
            cartao.BorderBrush = U.Cor("BordaForte");
            lugar.Content = cartao;
        }

        static string Conselho(Experimento e, Analise a, bool contrario)
        {
            if (a.Veredito == Veredito.Melhorou)
                return e.EhHard ? "Vale fechar tudo antes de jogar este jogo."
                    : (e.Inverso ? "Este ajuste ajuda aqui: vale aplicar de novo. " : "Vale deixar ligado. ") + (contrario ? "Para ter mais certeza, confirme ao contrário: se o ganho sumir quando o ajuste sai, era ele mesmo." : "");
            if (a.Veredito == Veredito.Piorou)
                return e.EhHard ? "Estranho, mas acontece: algum programa que fechou pode controlar a placa ou o processador. Os programas voltam quando você abrir."
                    : e.Inverso ? "Você fica melhor sem este ajuste, e ele já está desfeito." : "Você fica melhor sem este ajuste.";
            if (e.EhHard) return "Os programas que fecharam voltam quando você abrir.";
            if (a.Veredito == Veredito.Igual)
                return "Neste jogo, nenhum efeito que importe no FPS. Se o motivo para usar era outro (menos atraso, privacidade, menos coisa rodando), pode " + (e.Inverso ? "aplicar de novo" : "deixar ligado") + ".";
            return a.Motivo == "misto" ? "Na dúvida, fique sem ele: travadinha incomoda mais do que alguns FPS a menos." : null;
        }

        static FrameworkElement Tabela(Analise a, bool hard)
        {
            var g = new Grid();
            for (int c = 0; c < 5; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c == 0 ? 1.5 : 1, GridUnitType.Star) });
            string[] cab = { "Mediana das medições", hard ? "Tudo aberto" : "Sem o ajuste", hard ? "Tudo fechado" : "Com o ajuste", "Diferença", "Variação normal" };
            Func<double, string> fps = v => Math.Round(v).ToString();
            Func<double, string> qtd = v => v.ToString("0.#", new CultureInfo("pt-BR"));
            var linhas = new List<string[]> {
                new[] { "FPS médio", fps(a.Media.Sem), fps(a.Media.Com), Laboratorio.ComSinal(a.Media.Dif), "até " + Laboratorio.Porcento(a.Media.Normal) },
                new[] { "1% low", fps(a.Low.Sem), fps(a.Low.Com), Laboratorio.ComSinal(a.Low.Dif), "até " + Laboratorio.Porcento(a.Low.Normal) },
                new[] { "Média do 1% mais lento", fps(a.Pior.Sem), fps(a.Pior.Com), Laboratorio.ComSinal(a.Pior.Dif), "até " + Laboratorio.Porcento(a.Pior.Normal) },
                new[] { "Travadinhas por minuto", qtd(a.Engasgos.Sem), qtd(a.Engasgos.Com), "", "" } };
            double dif = a.Engasgos.Com - a.Engasgos.Sem;
            linhas[3][3] = dif == 0 ? "igual" : (dif > 0 ? "+" : "-") + qtd(Math.Abs(dif));
            linhas[3][4] = a.Engasgos.Sinal == 0 ? "dentro dela" : "passou dela";
            linhas.Insert(0, cab);
            for (int l = 0; l < linhas.Count; l++)
            {
                g.RowDefinitions.Add(new RowDefinition());
                for (int c = 0; c < 5; c++)
                {
                    var t = U.Texto(linhas[l][c], l == 0 ? "TxtLegenda" : c == 0 || c == 4 ? "TxtDescricao" : "TxtCorpo");
                    t.Margin = new Thickness(c == 0 ? 0 : 12, l == 0 ? 0 : 10, 0, 0);
                    if (c > 0) t.TextAlignment = TextAlignment.Right;
                    if (l > 0 && c == 3) t.FontWeight = FontWeights.SemiBold;
                    t.SetValue(Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular);
                    Grid.SetRow(t, l); Grid.SetColumn(t, c);
                    g.Children.Add(t);
                }
            }
            return g;
        }

        // ---------------- historico, criterio e selo ----------------
        static string Data(string iso)
        {
            DateTime t;
            return DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) ? t.ToString("dd/MM/yyyy HH:mm") : "";
        }

        FrameworkElement Historico(List<Experimento> l, Experimento aberto)
        {
            var antigos = l.Where(e => e != aberto).Take(20).ToList();
            if (antigos.Count == 0) return null;
            var pilha = new StackPanel();
            for (int i = 0; i < antigos.Count; i++)
            {
                Experimento e = antigos[i];
                Analise a = Laboratorio.Julga(e);
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var selo = U.Selo(Laboratorio.NomeVeredito(a), Tipo(a), Glifo(a));
                selo.Margin = new Thickness(0); selo.HorizontalAlignment = HorizontalAlignment.Left; selo.VerticalAlignment = VerticalAlignment.Center;
                var nome = U.Pilha(U.Texto(e.Titulo, "TxtCorpo"), U.Texto((e.Jogo == null ? "" : e.Jogo + " · ") + Data(e.Terminou), "TxtDescricao"));
                var numeros = U.Texto(a.Veredito == Veredito.Faltam ? "" : "média " + Laboratorio.ComSinal(a.Media.Dif) + " · 1% low " + Laboratorio.ComSinal(a.Low.Dif), "TxtDescricao");
                numeros.VerticalAlignment = VerticalAlignment.Center; numeros.Margin = new Thickness(16, 0, 8, 0);
                string id = e.Id;
                var b = U.Botao("Ver", "BtnFantasma", null, () => { ver = id; Redesenha(); P.Rolagem.ScrollToTop(); });
                b.MinHeight = 36; b.Padding = new Thickness(12, 6, 12, 6); b.VerticalAlignment = VerticalAlignment.Center;
                AutomationProperties.SetName(b, "Ver o resultado de " + e.Titulo);
                Grid.SetColumn(nome, 1); Grid.SetColumn(numeros, 2); Grid.SetColumn(b, 3);
                g.Children.Add(selo); g.Children.Add(nome); g.Children.Add(numeros); g.Children.Add(b);
                if (i > 0) pilha.Children.Add(U.Divisor(10, 10));
                pilha.Children.Add(g);
            }
            return U.Pilha(U.Secao("Testes terminados", "Cada resultado vale para o jogo e a cena em que foi medido."), U.Cartao(pilha));
        }

        static FrameworkElement Criterio()
        {
            return U.Cartao(U.Pilha(
                ModoJogoUi.Item(Icones.Ok, "Quando diz Melhorou ou Piorou", "A diferença passou da variação normal das suas medições e de um mínimo (2% no FPS médio, 4% no 1% low), e se repetiu na maioria delas. Se o FPS sobe e o jogo trava mais, não conta como melhora."),
                ModoJogoUi.Item("\uE94E", "Quando diz Igual", "Se existe diferença, ela é pequena: menos de 5% no FPS médio e de 10% no 1% low. O resultado mostra o limite exato."),
                ModoJogoUi.Item(Icones.Ajuda, "Quando diz Inconclusivo", "As suas medições variaram mais do que o efeito que se procura. Não quer dizer que o ajuste não funciona."),
                ModoJogoUi.Item(Icones.Aviso, "O que ele não garante", "O resultado vale para este PC, este jogo e esta cena. Um ganho de 1% ou 2% quase nunca aparece. Placa esquentando ou atualização do jogo no meio do teste podem enganar. Atraso do mouse e do teclado ele não mede. E ainda sobra o acaso: em testes simulados sem diferença nenhuma, com variação parecida com a de jogos, ele errou em menos de 5 de cada 100.")));
        }

        // Selo do cartao de ajuste
        public static Border SeloTestado(Experimento e)
        {
            Analise a = Laboratorio.Julga(e);
            var s = U.Selo("Testado no seu PC: " + Laboratorio.Resumo(a), Tipo(a), Icones.Lab);
            s.ToolTip = (e.Jogo == null ? "" : e.Jogo + ", ") + Data(e.Terminou) + ". " + Laboratorio.Explica(a);
            return s;
        }
    }

    // As medicoes dos dois lados na mesma escala: um ponto por medicao, um traco na mediana e a faixa da variacao normal
    public class GraficoLados : StackPanel
    {
        const double Rotulo = 40, LinhaSem = 18, LinhaCom = 50, Base = 70;
        readonly double[][] lados;
        readonly Comparacao c;
        readonly Canvas tela = new Canvas();

        public GraficoLados(string titulo, IEnumerable<double> sem, IEnumerable<double> com, Comparacao comp)
        {
            lados = new[] { sem.ToArray(), com.ToArray() }; c = comp;
            var t = U.Texto(titulo, "TxtLegenda"); t.Margin = new Thickness(0, 0, 0, 6);
            Children.Add(t);
            tela.Height = Base + 20;
            Children.Add(tela);
            tela.SizeChanged += (s, e) => { if (e.WidthChanged) Desenha(tela.ActualWidth); };
            AutomationProperties.SetName(this, titulo + ": sem " + Math.Round(c.Sem) + ", com " + Math.Round(c.Com));
        }

        void Desenha(double largura)
        {
            tela.Children.Clear();
            if (largura < Rotulo + 60) return;
            double faixaDe = c.Sem / (1 + c.Normal), faixaAte = c.Sem * (1 + c.Normal);
            double min = Math.Min(faixaDe, lados.SelectMany(x => x).Min()), max = Math.Max(faixaAte, lados.SelectMany(x => x).Max());
            double folga = Math.Max((max - min) * 0.06, 0.5); min -= folga; max += folga;
            Func<double, double> x0 = v => Rotulo + (v - min) / (max - min) * (largura - Rotulo - 8);

            double passo = Passo((max - min) / 4);
            for (double v = Math.Ceiling(min / passo) * passo; v <= max; v += passo)
            {
                Risco(x0(v), 0, Base, U.Cor("Borda"), 1);
                Texto(v.ToString("0"), x0(v), Base + 3, true);
            }
            var faixa = new Rectangle();
            faixa.Width = x0(faixaAte) - x0(faixaDe); faixa.Height = Base; faixa.Fill = U.Cor("TextoSec"); faixa.Opacity = 0.16;
            faixa.ToolTip = "Variação normal: de " + Math.Round(faixaDe) + " a " + Math.Round(faixaAte);
            Canvas.SetLeft(faixa, x0(faixaDe));
            tela.Children.Add(faixa);

            string[] nomes = { "Sem", "Com" };
            for (int l = 0; l < 2; l++)
            {
                double y = l == 0 ? LinhaSem : LinhaCom, mediana = l == 0 ? c.Sem : c.Com;
                Texto(nomes[l], 0, y - 8, false);
                var traco = Risco(x0(mediana), y - 13, y + 13, U.Cor("Texto"), 2);
                traco.ToolTip = nomes[l] + " o ajuste, mediana: " + Math.Round(mediana);
                for (int i = 0; i < lados[l].Length; i++)
                {
                    // alvo do mouse maior que o ponto
                    var alvo = new Border(); alvo.Width = 24; alvo.Height = 24; alvo.Background = Brushes.Transparent;
                    var p = new Ellipse(); p.Width = p.Height = l == 0 ? 12 : 15; p.StrokeThickness = 2;
                    p.Fill = l == 0 ? U.Cor("Cartao") : U.Cor("Ligado"); p.Stroke = l == 0 ? U.Cor("Ligado") : U.Cor("Cartao");
                    alvo.Child = p;
                    alvo.ToolTip = nomes[l] + " o ajuste, " + (i + 1) + "ª medição: " + Math.Round(lados[l][i]);
                    Canvas.SetLeft(alvo, x0(lados[l][i]) - 12); Canvas.SetTop(alvo, y - 12);
                    tela.Children.Add(alvo);
                }
            }
        }

        static double Passo(double bruto)
        {
            double b = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(bruto, 0.3))));
            foreach (double m in new[] { 1.0, 2, 5, 10 }) if (b * m >= bruto) return Math.Max(1, b * m);
            return Math.Max(1, b * 10);
        }

        Line Risco(double x, double de, double ate, Brush cor, double grossura)
        {
            var r = new Line(); r.X1 = r.X2 = Math.Round(x); r.Y1 = de; r.Y2 = ate; r.Stroke = cor; r.StrokeThickness = grossura;
            r.SnapsToDevicePixels = true;
            tela.Children.Add(r);
            return r;
        }

        void Texto(string texto, double x, double y, bool meio)
        {
            var t = U.Texto(texto, "TxtLegenda");
            t.TextWrapping = TextWrapping.NoWrap;
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(t, meio ? x - t.DesiredSize.Width / 2 : x); Canvas.SetTop(t, y);
            tela.Children.Add(t);
        }
    }

    // Testes de mentira para as capturas de tela
    public static class ExemplosLab
    {
        public static readonly string[] Estados = { "primeira-vez", "escolher", "medindo", "recusou", "aplicar", "reiniciar", "melhorou", "igual", "inconclusivo", "piorou" };

        static MedidaLab M(double media, double low, int engasgos)
        {
            var m = new MedidaLab();
            m.Media = media; m.Low1 = low; m.Pior1 = low * 0.78; m.Engasgos = engasgos; m.Engasgo = engasgos * 0.05; m.Segundos = 60;
            return m;
        }

        static Experimento E(string ajuste, string titulo, string passo, bool visto, double ganho, double ganhoLow, double ruido)
        {
            var e = new Experimento();
            e.Id = ajuste + passo + ganho; e.Ajuste = ajuste; e.Titulo = titulo; e.PorLado = 5; e.Processo = "cs2"; e.Jogo = "Counter-Strike 2"; e.Passo = passo; e.Visto = visto;
            e.Criado = e.Mudou = e.Terminou = DateTime.Now.AddHours(visto ? -30 : -1).ToString("o", CultureInfo.InvariantCulture);
            double[] a = { -0.9, 0.7, 0.1, -0.3, 1.0 }, b = { 0.4, -0.8, 0.9, 0.0, -0.5 };
            for (int i = 0; i < 5; i++) e.Antes.Add(M(312 * (1 + a[i] * ruido), 158 * (1 + b[i] * ruido * 1.8), 4 + i % 3));
            for (int i = 0; i < 5; i++) e.Depois.Add(M(312 * (1 + ganho) * (1 + b[i] * ruido), 158 * (1 + ganhoLow) * (1 + a[i] * ruido * 1.8), 4 + (i + 1) % 3));
            return e;
        }

        public static void Poe(string estado)
        {
            var arq = new ArquivoLab(); EstadoLab est = null;
            Laboratorio.Exemplo = arq;
            if (estado == null) { Laboratorio.Exemplo = null; Laboratorio.ExemploEstado = null; return; }
            Experimento e = E("hags", "Agendamento de GPU (HAGS)", "antes", false, 0, 0, 0.008);
            e.PedeReinicio = true; e.Depois.Clear();
            switch (estado)
            {
                case "primeira-vez": break;
                case "medindo":
                    e.Antes.RemoveRange(2, 3); arq.Atual = e;
                    est = new EstadoLab(); est.Estado = "medindo"; est.Desde = DateTime.Now.AddSeconds(-23).ToString("o", CultureInfo.InvariantCulture);
                    break;
                case "recusou":
                    e.Antes.RemoveRange(3, 2); arq.Atual = e;
                    est = new EstadoLab(); est.Estado = "esperando"; est.Aviso = "O jogo saiu da frente por mais de 10 segundos. A medição não contou.";
                    break;
                case "aplicar": e.Passo = "mudar"; arq.Atual = e; break;
                case "reiniciar": e.Passo = "depois"; e.Mudou = DateTime.Now.AddDays(1).ToString("o", CultureInfo.InvariantCulture); arq.Atual = e; break;
                case "melhorou": arq.Historico.Add(E("gravacao-xbox", "Gravação do Xbox desligada", "fim", false, 0.062, 0.095, 0.009)); break;
                case "igual": arq.Historico.Add(E("plano-maximo", "Desempenho Máximo", "fim", false, 0.004, -0.006, 0.009)); break;
                case "inconclusivo": arq.Historico.Add(E("nagle", "Algoritmo de Nagle desligado", "fim", false, 0.03, 0.02, 0.05)); break;
                case "piorou": arq.Historico.Add(E("fse", "Otimizações de tela cheia desligadas", "fim", false, -0.055, -0.12, 0.009)); break;
                default:
                    arq.Historico.Add(E("plano-maximo", "Desempenho Máximo", "fim", true, 0.062, 0.095, 0.009));
                    arq.Historico.Add(E("hags", "Agendamento de GPU (HAGS)", "fim", true, 0.004, -0.006, 0.009));
                    arq.Historico.Add(E("modo-jogo", "Modo de Jogo do Windows", "fim", true, 0.03, 0.02, 0.05));
                    arq.Historico.Add(E("gravacao-xbox", "Gravação do Xbox desligada", "fim", true, -0.055, -0.12, 0.009));
                    break;
            }
            Laboratorio.ExemploEstado = est;
        }
    }
}

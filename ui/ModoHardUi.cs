using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    // Modo hard: escolhe o jogo (ja vem marcado se der para saber) e fecha todo o resto
    public static class ModoHardUi
    {
        public static FrameworkElement Cartao(Principal P)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var bloco = U.BlocoIcone(Icones.Raio, "violeta", 44);
            bloco.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(bloco);
            var textos = U.Pilha(U.Texto("Modo hard", "TxtCartaoTitulo"),
                U.M(U.Texto("Fecha todos os programas de uma vez e deixa só o jogo, o launcher dele e o anti-cheat. Abra o jogo antes ou depois, tanto faz.", "TxtDescricao"), 0, 2, 0, 0));
            textos.Margin = new Thickness(16, 0, 16, 0);
            textos.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(textos, 1);
            g.Children.Add(textos);
            var botao = U.Botao("Modo hard", "BtnPrimario", Icones.Raio, () => Abre(P));
            botao.VerticalAlignment = VerticalAlignment.Center;
            ToolTipService.SetShowOnDisabled(botao, true);
            if (P.SoLeitura) { botao.IsEnabled = false; botao.ToolTip = "Abra o Sato_fps como administrador para usar o modo hard."; }
            Grid.SetColumn(botao, 2);
            g.Children.Add(botao);
            var c = U.Cartao(g);
            c.Margin = new Thickness(0, 16, 0, 0);
            return c;
        }

        public static async void Abre(Principal P)
        {
            if (P.SoLeitura) { P.Mostra(Resultado.Falha("Abra o Sato_fps como administrador para usar o modo hard.")); return; }
            List<JogoAberto> jogos;
            try { jogos = await P.Executa("Procurando o jogo...", () => ModoHard.Jogos()); }
            catch (Exception e) { P.Mostra(Resultado.Falha("Não deu para ver o que está aberto: " + Sistema.Explica(e))); return; }
            var esc = new Escolha();
            if (!await Janela(P, jogos, esc)) return;

            JogoAberto jogo = esc.Jogo;
            bool manter = Config.Atual.HardManterVoz;
            Action<string> progresso = s => P.Janela.Dispatcher.BeginInvoke(new Action(() => P.Ocupado(s)));
            P.Ocupado("Fechando tudo...");
            Resultado r;
            try { r = await Task.Run(() => ModoHard.Executa(jogo, manter, progresso)); }
            catch (Exception e) { r = Resultado.Falha("O modo hard não terminou: " + Sistema.Explica(e)); }
            if (!r.Ok) { P.FimOcupado(); P.Mostra(r); return; }
            P.Ocupado("Pronto: " + r.Mensagem + ". " + (jogo != null ? "Bom jogo!" : "Pode abrir o jogo."));
            await Task.Delay(3000);
            Application.Current.Shutdown();
        }

        public class Escolha { public JogoAberto Jogo; }

        // A pergunta "qual jogo fica?" com a lista do que fecha. Separada para as capturas de tela.
        public static Task<bool> Janela(Principal P, List<JogoAberto> jogos, Escolha esc)
        {
            var cfg = Config.Atual;
            JogoAberto escolhido = jogos.FirstOrDefault(j => j.Provavel);
            esc.Jogo = escolhido;

            var corpo = new StackPanel();
            var pergunta = U.Texto("Qual jogo fica aberto?", "TxtCorpo");
            pergunta.FontWeight = FontWeights.SemiBold;
            corpo.Children.Add(pergunta);
            var opcoes = new StackPanel();
            opcoes.Margin = new Thickness(0, 10, 0, 12);
            var fecham = U.Texto("Vendo o que vai fechar...", "TxtDescricao");
            var voz = new CheckBox();
            Action atualiza = null;

            // os provaveis primeiro; depois outros com janela (no maximo 4 no total)
            foreach (JogoAberto j in jogos.Take(4))
            {
                JogoAberto este = j;
                string det = j.Processo + ".exe" + (j.Motivo != null ? " · " + j.Motivo : "");
                var rb = Opcao(j.Nome, det, j == escolhido);
                rb.Checked += (s, e) => { escolhido = este; esc.Jogo = este; atualiza(); };
                opcoes.Children.Add(rb);
            }
            var nenhum = Opcao("Nenhum: vou abrir o jogo depois", "Steam, Riot Client, Epic e os outros launchers ficam abertos.", escolhido == null);
            nenhum.Checked += (s, e) => { escolhido = null; esc.Jogo = null; atualiza(); };
            opcoes.Children.Add(nenhum);
            corpo.Children.Add(opcoes);

            voz.Style = U.Estilo("Marcar");
            voz.IsChecked = cfg.HardManterVoz;
            voz.Content = U.Texto("Manter Discord e TeamSpeak abertos (para conversar)", "TxtCorpo");
            AutomationProperties.SetName(voz, "Manter Discord e TeamSpeak abertos");
            voz.Click += (s, e) => { cfg.HardManterVoz = voz.IsChecked == true; Config.Salva(); atualiza(); };
            corpo.Children.Add(voz);
            corpo.Children.Add(U.M(fecham, 0, 12, 0, 12));
            corpo.Children.Add(ModoJogoUi.Item(Icones.Aviso, "Salve o que estiver aberto",
                "Fecha tudo, até o que fica perto do relógio: navegador, apps de mouse, teclado e RGB (o DPI salvo no mouse continua). Ficam o Windows, o anti-cheat e os programas de som e de controle (Voicemeeter, DS4Windows). Este app também fecha."));

            int versao = 0;
            atualiza = async () =>
            {
                int minha = ++versao;
                JogoAberto e = escolhido; bool v = voz.IsChecked == true;
                fecham.Text = "Vendo o que vai fechar...";
                List<Candidato> l;
                try { l = await Task.Run(() => ModoHard.ParaFechar(e, v)); }
                catch { fecham.Text = ""; return; }
                if (minha != versao) return;
                var f = l.Where(c => c.Fechar).OrderByDescending(c => c.MemoriaMB).ToList();
                fecham.Text = f.Count == 0 ? "Nada para fechar agora."
                    : "Fecham " + U.Plural(f.Count, "programa", "programas") + " (uns " + Limpeza.Tamanho(f.Sum(c => c.MemoriaMB) << 20) + " de memória): " +
                      string.Join(", ", f.Take(8).Select(c => c.Descricao)) + (f.Count > 8 ? " e mais " + (f.Count - 8) : "") + ".";
            };
            atualiza();

            return P.Pergunta("Modo hard", corpo, "Fechar tudo", "Cancelar", "perigo", Icones.Raio);
        }

        static RadioButton Opcao(string titulo, string detalhe, bool marcado)
        {
            var rb = new RadioButton();
            rb.Style = U.Estilo("CartaoOpcao");
            rb.GroupName = "jogo-hard";
            rb.IsChecked = marcado;
            rb.Margin = new Thickness(0, 0, 0, 8);
            var t = U.Pilha(U.Texto(titulo, "TxtCorpo"), U.Texto(detalhe, "TxtDescricao"));
            ((TextBlock)t.Children[0]).FontWeight = FontWeights.SemiBold;
            rb.Content = t;
            AutomationProperties.SetName(rb, titulo);
            return rb;
        }
    }
}

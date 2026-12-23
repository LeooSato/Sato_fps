using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    // Faixa "versao nova" na Inicio e o cartao de atualizacoes na Ajuda
    public static class AtualizacaoUi
    {
        static bool procurando;

        // Mostra a faixa se ja houver versao nova guardada; uma vez por dia pergunta ao GitHub em segundo plano
        public static async Task Preenche(Principal P, ContentControl lugar)
        {
            Config cfg = Config.Atual;
            if (!Atualizacao.Existe || !cfg.Atualizar || P.Capturando) return;
            Mostra(P, lugar, await Task.Run(() => Atualizacao.Guardada()));
            if (procurando || !Atualizacao.HoraDeProcurar(cfg)) return;
            procurando = true;
            try
            {
                Novidade n = await Task.Run(() => Atualizacao.Procura());
                Mostra(P, lugar, n);
            }
            catch (Exception e) { Log.Escreve("atualizacao", "procurar", Atualizacao.ExplicaErro(e)); }     // sem internet: nao incomoda
            finally { procurando = false; }
            cfg.ConsultaAtualizacao = DateTime.Now.ToString("yyyy-MM-dd");
            Config.Salva();
        }

        static void Mostra(Principal P, ContentControl lugar, Novidade n)
        {
            if (!Atualizacao.MaisNova(n) || n.Versao == Config.Atual.VersaoPulada) { lugar.Content = null; return; }
            lugar.Content = Faixa(P, n, () => lugar.Content = null);
        }

        public static FrameworkElement Faixa(Principal P, Novidade n, Action some)
        {
            var botoes = new StackPanel();
            var agora = U.Botao("Atualizar agora", "BtnPrimario", Icones.Baixar, () => Atualiza(P, n));
            if (P.SoLeitura) { agora.IsEnabled = false; agora.ToolTip = "Abra o Sato_fps como administrador para atualizar."; }
            var pular = U.Botao("Pular esta versão", "BtnFantasma", null, () =>
            {
                Config.Atual.VersaoPulada = n.Versao; Config.Salva(); some();
            });
            pular.Margin = new Thickness(0, 4, 0, 0);
            pular.IsEnabled = !P.SoLeitura;
            botoes.Children.Add(agora); botoes.Children.Add(pular);
            string texto = n.Novidades.Count == 0 ? "Correções e melhorias."
                         : string.Join("\n", n.Novidades.Take(4).Select(x => "• " + x)) + (n.Novidades.Count > 4 ? "\n• e mais " + (n.Novidades.Count - 4) : "");
            var f = U.Faixa("violeta", Icones.Baixar, "Sato_fps " + n.Versao + " disponível", texto, botoes);
            f.Margin = new Thickness(0, 0, 0, 16);
            return f;
        }

        static async void Atualiza(Principal P, Novidade n)
        {
            string nao = Atualizacao.Impedimento();
            if (nao != null) { P.Mostra(Resultado.Falha(nao)); return; }
            Action<string> diz = s => P.Janela.Dispatcher.BeginInvoke(new Action(() => P.Ocupado(s)));
            P.Ocupado("Baixando a versão " + n.Versao + "...");
            string erro;
            try
            {
                erro = await P.Executa<string>(null, () =>
                {
                    byte[] exe = Atualizacao.BaixaExe(n, pct => diz("Baixando a versão " + n.Versao + "... " + pct + "%"));
                    diz("Abrindo a versão " + n.Versao + "...");
                    P.Janela.Dispatcher.Invoke(new Action(() => Programa.SoltaTrava()));
                    string caminho = Process.GetCurrentProcess().MainModule.FileName;
                    return Atualizacao.Troca(caminho, exe, senha => "--atualizado " + senha, Atualizacao.Marcador, 45);
                });
            }
            catch (Exception e) { erro = Atualizacao.ExplicaErro(e); }
            Log.Escreve("atualizacao", Versao.Texto + " -> " + n.Versao, erro ?? "ok");
            if (erro == null) { Application.Current.Shutdown(); return; }
            Programa.PegaTrava();
            P.FimOcupado();
            P.Mostra(Resultado.Falha("Não atualizei: " + erro + ". Você continua na versão " + Versao.Texto + "."));
        }

        // Cartao da Ajuda: ligar, desligar e procurar agora
        public static FrameworkElement Cartao(Principal P)
        {
            Config cfg = Config.Atual;
            var pilha = new StackPanel();
            if (!Atualizacao.Existe)
            {
                pilha.Children.Add(U.Texto("Esta cópia do Sato_fps foi compilada sem endereço de atualização, então ela não procura versão nova.", "TxtDescricao"));
                return U.Cartao(pilha);
            }
            CheckBox chave;
            pilha.Children.Add(ModoJogoUi.Opcao(P, "Avisar quando sair versão nova",
                "Pergunta ao GitHub no máximo uma vez por dia, quando você abre o app. Nunca instala sozinho e não envia nada do seu PC (o GitHub vê o seu IP, como qualquer site). Fora isso, a internet só é usada quando você busca a config de um pro na página do CS2.",
                cfg.Atualizar, v => cfg.Atualizar = v, out chave));
            var lugar = new ContentControl(); lugar.Focusable = false;
            lugar.Margin = new Thickness(0, 12, 0, 0);
            var procurar = U.Botao("Procurar agora", "BtnSecundario", Icones.Restaurar, null);
            procurar.HorizontalAlignment = HorizontalAlignment.Left;
            procurar.Margin = new Thickness(0, 8, 0, 0);
            procurar.Click += async (s, e) =>
            {
                procurar.IsEnabled = false;
                lugar.Content = U.Carregando("Perguntando ao GitHub...");
                try
                {
                    Novidade n = await Task.Run(() => Atualizacao.Procura());
                    if (Atualizacao.MaisNova(n)) lugar.Content = Faixa(P, n, () => lugar.Content = null);
                    else lugar.Content = U.Texto("Você já está na versão mais nova (" + Versao.Texto + ").", "TxtDescricao");
                }
                catch (Exception ex) { lugar.Content = U.Texto("Não deu para procurar: " + Atualizacao.ExplicaErro(ex) + ".", "TxtDescricao"); }
                procurar.IsEnabled = true;
            };
            pilha.Children.Add(procurar);
            pilha.Children.Add(lugar);
            return U.Cartao(pilha);
        }
    }
}

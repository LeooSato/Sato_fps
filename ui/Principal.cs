using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Sato_fps.Ui
{
    public abstract class Pagina
    {
        public Principal P;
        public abstract string Id { get; }
        public abstract string Nome { get; }
        public abstract string Icone { get; }
        public virtual string Grupo { get { return "PC"; } }      // Jogar, Otimizar ou PC
        public virtual string Dentro { get { return null; } }     // id da pagina que leva a esta (fica fora do menu)
        public Task Pronta = Task.FromResult(0);      // termina quando a pagina acabou de ler os dados
        public abstract FrameworkElement Monta();
    }

    // A janela: menu, faixas de aviso, dialogos e o "aguarde"
    public class Principal
    {
        public static Principal Instancia;
        public Window Janela;
        public Grid Raiz;
        public ContentControl Conteudo;
        public ScrollViewer Rolagem;
        public readonly List<Pagina> Paginas = new List<Pagina>();
        public Pagina Atual;

        Grid area, camada;
        Border caixa, caixaIcone, aviso;
        StackPanel caixaTopo, caixaBotoes, menu, faixas;
        TextBlock caixaGlifo, caixaTitulo, avisoIcone, avisoTexto;
        ContentControl caixaCorpo;
        Button btnMax;
        readonly Dictionary<string, RadioButton> itensMenu = new Dictionary<string, RadioButton>();
        readonly DispatcherTimer relogioAviso = new DispatcherTimer();
        TaskCompletionSource<bool> resposta;
        IInputElement focoAntes;
        bool navegando;
        int ocupados;
        public bool Capturando;         // modo --capturas: nada de internet nem de gravar

        public static bool Vitrine;     // --capturas com --vitrine: como fica para quem abre como administrador (nada e clicado)
        public bool SoLeitura { get { return !Sistema.EhAdmin && !Vitrine; } }

        public static object Carrega(string nome)
        {
            using (Stream s = typeof(Principal).Assembly.GetManifestResourceStream("Sato_fps.ui." + nome))
                return XamlReader.Load(s);
        }

        T Acha<T>(string nome) where T : class { return (T)Janela.FindName(nome); }

        public Principal(IEnumerable<Pagina> paginas)
        {
            Instancia = this;
            Janela = (Window)Carrega("Janela.xaml");
            Raiz = Acha<Grid>("Raiz"); area = Acha<Grid>("Area"); camada = Acha<Grid>("Camada");
            caixa = Acha<Border>("Caixa"); caixaIcone = Acha<Border>("CaixaIcone"); caixaTopo = Acha<StackPanel>("CaixaTopo");
            caixaGlifo = Acha<TextBlock>("CaixaGlifo"); caixaTitulo = Acha<TextBlock>("CaixaTitulo");
            caixaCorpo = Acha<ContentControl>("CaixaCorpo"); caixaBotoes = Acha<StackPanel>("CaixaBotoes");
            Conteudo = Acha<ContentControl>("Conteudo"); Rolagem = Acha<ScrollViewer>("Rolagem");
            menu = Acha<StackPanel>("Menu"); faixas = Acha<StackPanel>("Faixas");
            aviso = Acha<Border>("Aviso"); avisoIcone = Acha<TextBlock>("AvisoIcone"); avisoTexto = Acha<TextBlock>("AvisoTexto");
            btnMax = Acha<Button>("BtnMax");
            try
            {
                var logo = new System.Windows.Media.Imaging.BitmapImage();
                logo.BeginInit();
                logo.StreamSource = typeof(Principal).Assembly.GetManifestResourceStream("Sato_fps.logo.png");
                logo.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                logo.EndInit();
                logo.Freeze();
                Acha<System.Windows.Controls.Image>("Logo").Source = logo;
            }
            catch { }

            // tamanho que caiba na tela (em 150% um monitor 1080p tem 1280x720 livres)
            Rect livre = SystemParameters.WorkArea;
            Janela.Width = Math.Min(1200, livre.Width - 40);
            Janela.Height = Math.Min(780, livre.Height - 40);
            Janela.MinWidth = Math.Min(960, livre.Width - 16);
            Janela.MinHeight = Math.Min(600, livre.Height - 16);

            Acha<Button>("BtnMin").Click += (s, e) => SystemCommands.MinimizeWindow(Janela);
            btnMax.Click += (s, e) =>
            {
                if (Janela.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(Janela);
                else SystemCommands.MaximizeWindow(Janela);
            };
            Acha<Button>("BtnFechar").Click += (s, e) => Janela.Close();
            Acha<Button>("AvisoFechar").Click += (s, e) => EscondeAviso();
            Janela.StateChanged += (s, e) => AjustaMaximizado();
            Janela.DpiChanged += (s, e) => AjustaMaximizado();
            Janela.SizeChanged += (s, e) => caixa.MaxHeight = Math.Max(240, Janela.ActualHeight - 96);
            Janela.Closing += (s, e) =>
            {
                if (ocupados > 0) { e.Cancel = true; Avisa("Espere terminar o que está sendo feito antes de fechar.", "ambar"); }
            };
            relogioAviso.Tick += (s, e) => EscondeAviso();

            MontaRodape();
            foreach (Pagina p in paginas) { p.P = this; Paginas.Add(p); }
            MontaMenu();
        }

        // ---- janela maximizada: o Windows esconde a borda fora da tela ----
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int indice);
        [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int indice, uint dpi);

        void AjustaMaximizado()
        {
            bool max = Janela.WindowState == WindowState.Maximized;
            btnMax.Content = max ? "\uE923" : "\uE922";
            btnMax.ToolTip = max ? "Restaurar" : "Maximizar";
            AutomationProperties.SetName(btnMax, max ? "Restaurar" : "Maximizar");
            if (!max) { Raiz.Margin = new Thickness(0); return; }
            DpiScale dpi = VisualTreeHelper.GetDpi(Janela);
            int px;
            try { px = GetSystemMetricsForDpi(32, (uint)dpi.PixelsPerInchX) + GetSystemMetricsForDpi(92, (uint)dpi.PixelsPerInchX); }
            catch (EntryPointNotFoundException) { px = GetSystemMetrics(32) + GetSystemMetrics(92); }
            Raiz.Margin = new Thickness(px / dpi.DpiScaleX);
        }

        void MontaRodape()
        {
            var icone = Acha<TextBlock>("RodapeIcone");
            var titulo = Acha<TextBlock>("RodapeTitulo");
            var texto = Acha<TextBlock>("RodapeTexto");
            if (SoLeitura)
            {
                icone.Text = Icones.Bloqueio; icone.Foreground = U.Cor("SeloAmbar");
                titulo.Text = "Só leitura";
            }
            else
            {
                icone.Text = Icones.Escudo; icone.Foreground = U.Cor("SeloVerde");
                titulo.Text = "Administrador";
            }
            texto.Text = "Versão " + Versao.Texto;
        }

        void MontaMenu()
        {
            string grupo = null;
            foreach (Pagina p in Paginas)
            {
                if (p.Dentro != null && Busca(p.Dentro) != null) continue;
                if (p.Grupo != grupo)
                {
                    var g = U.Texto(p.Grupo, "TxtLegenda");
                    g.Margin = new Thickness(14, grupo == null ? 0 : 12, 0, 6);
                    menu.Children.Add(g);
                    grupo = p.Grupo;
                }
                var rb = new RadioButton();
                rb.Style = U.Estilo("ItemNav");
                rb.GroupName = "menu";
                rb.Content = p.Nome;
                Tema.SetIcone(rb, p.Icone);
                AutomationProperties.SetName(rb, p.Nome);
                string id = p.Id;
                rb.Checked += (s, e) => { if (!navegando) Vai(id); };
                rb.Click += (s, e) => { if (Atual != null && Atual.Id != id) Vai(id); };     // de uma pagina de dentro de volta para esta
                itensMenu[id] = rb;
                menu.Children.Add(rb);
            }
            // janela baixa (tela a 150%): itens mais juntos, para o menu caber sem rolar
            Janela.SizeChanged += (s, e) => AjustaMenu();
            AjustaMenu();
        }

        void AjustaMenu()
        {
            double altura = double.IsNaN(Janela.Height) || Janela.ActualHeight > 0 ? Janela.ActualHeight : Janela.Height;
            bool baixa = altura < 740;
            foreach (FrameworkElement f in menu.Children.OfType<FrameworkElement>())
            {
                if (f is RadioButton) f.Height = baixa ? 34 : 40;
                else f.Margin = new Thickness(14, f == menu.Children[0] ? 0 : baixa ? 8 : 12, 0, baixa ? 3 : 6);
            }
        }

        // ---- navegacao ----
        public Pagina Busca(string id) { return Paginas.FirstOrDefault(p => p.Id == id); }

        public void Vai(string id)
        {
            Pagina p = Busca(id) ?? Paginas[0];
            Atual = p;
            navegando = true;
            RadioButton item;
            if (itensMenu.TryGetValue(p.Id, out item) || (p.Dentro != null && itensMenu.TryGetValue(p.Dentro, out item))) item.IsChecked = true;
            navegando = false;
            FrameworkElement tela;
            try { tela = p.Monta(); }
            catch (Exception e)
            {
                Log.Escreve("tela", p.Id, e.ToString());
                tela = U.Cartao(U.Vazio(Icones.Aviso, "Esta página não abriu", Sistema.Explica(e)));
                p.Pronta = Task.FromResult(0);
            }
            Pagina mae = p.Dentro == null ? null : Busca(p.Dentro);
            if (mae != null)
            {
                var voltar = U.Botao(mae.Nome, "BtnFantasma", Icones.Voltar, () => Vai(mae.Id));
                AutomationProperties.SetName(voltar, "Voltar para " + mae.Nome);
                voltar.HorizontalAlignment = HorizontalAlignment.Left; voltar.Margin = new Thickness(-12, 0, 0, 4);
                voltar.MinHeight = 32; voltar.Padding = new Thickness(12, 4, 12, 4);
                tela = U.Pilha(voltar, tela);
            }
            Conteudo.Content = tela;
            Rolagem.ScrollToTop();
            if (SystemParameters.ClientAreaAnimation)
                tela.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            AtualizaFaixas();
        }

        public void Recarrega()
        {
            if (Atual == null) return;
            double y = Rolagem.VerticalOffset;
            Vai(Atual.Id);
            Atual.Pronta.ContinueWith(t => Janela.Dispatcher.BeginInvoke(new Action(() => Rolagem.ScrollToVerticalOffset(y)), DispatcherPriority.Loaded));
        }

        // ---- faixas no topo: so leitura, conta errada, reinicio pendente ----
        public void AtualizaFaixas()
        {
            faixas.Children.Clear();
            if (SoLeitura)
                faixas.Children.Add(U.Faixa("ambar", Icones.Bloqueio, "Modo só leitura",
                    "Sem permissão de administrador o Sato_fps só mostra o estado do PC. Para aplicar ou desfazer, abra como administrador.",
                    U.Botao("Abrir como administrador", "BtnSecundario", "\uE7EF", () => Programa.ReabreComoAdmin())));
            if (Sistema.UsuarioDiferente != null)
                faixas.Children.Add(U.Faixa("rosa", Icones.Aviso, "Conta diferente", Sistema.UsuarioDiferente, null));
            List<Pendente> pendentes;
            try { pendentes = Backup.Pendentes(); } catch { pendentes = new List<Pendente>(); }
            if (pendentes.Count > 0)
                faixas.Children.Add(U.Faixa("ambar", Icones.Restaurar, "Reinicie o PC para valer",
                    string.Join(", ", pendentes.Select(p => p.Titulo).Distinct()) + ".",
                    SoLeitura ? null : U.Botao("Reiniciar agora", "BtnSecundario", null, ReiniciaPc)));
            foreach (FrameworkElement f in faixas.Children) f.Margin = new Thickness(0, 0, 0, 12);
        }

        async void ReiniciaPc()
        {
            if (!await Pergunta("Reiniciar o PC agora?", "Salve o que estiver aberto. O PC reinicia na hora.", "Reiniciar", "Agora não", "perigo", Icones.Restaurar)) return;
            int c;
            Sistema.Executa(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0", out c, 10000);
            if (c != 0) Avisa("O Windows não aceitou reiniciar (código " + c + "). Reinicie pelo menu Iniciar.", "rosa");
        }

        // ---- aviso rapido no rodape ----
        public void Avisa(string texto, string tipo)
        {
            avisoIcone.Text = tipo == "verde" ? Icones.Ok : tipo == "neutro" || tipo == "violeta" ? Icones.Info : Icones.Aviso;
            avisoIcone.Foreground = U.Frente(tipo);
            avisoTexto.Text = texto;
            aviso.Visibility = Visibility.Visible;
            if (SystemParameters.ClientAreaAnimation)
                aviso.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
            try
            {
                AutomationProperties.SetLiveSetting(avisoTexto, AutomationLiveSetting.Polite);
                AutomationPeer peer = UIElementAutomationPeer.FromElement(avisoTexto) ?? UIElementAutomationPeer.CreatePeerForElement(avisoTexto);
                if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            catch { }
            relogioAviso.Stop();
            relogioAviso.Interval = TimeSpan.FromSeconds(tipo == "verde" ? 5 : 10);
            relogioAviso.Start();
        }

        void EscondeAviso() { relogioAviso.Stop(); aviso.Visibility = Visibility.Collapsed; }

        public void Mostra(Resultado r)
        {
            if (r == null) return;
            if (r.Ok) Avisa(r.Mensagem, r.Reiniciar ? "ambar" : "verde");
            else { var ignora = Pergunta("Não deu certo", r.Mensagem, "Entendi", null, "info", Icones.Aviso); }
        }

        // ---- dialogo ----
        // tipo: normal, perigo ou info. Devolve true se a pessoa escolheu "sim".
        public Task<bool> Pergunta(string titulo, object corpo, string sim, string nao, string tipo, string icone)
        {
            if (resposta != null) resposta.TrySetResult(false);
            resposta = new TaskCompletionSource<bool>();
            caixaTopo.Visibility = Visibility.Visible;
            caixaBotoes.Visibility = Visibility.Visible;
            caixaTitulo.Text = titulo;
            caixaCorpo.Content = corpo is string ? U.Texto((string)corpo, "TxtCorpo") : corpo;
            string cor = tipo == "perigo" ? "rosa" : tipo == "info" && icone == Icones.Aviso ? "ambar" : "violeta";
            if (icone != null)
            {
                caixaIcone.Visibility = Visibility.Visible;
                caixaIcone.Background = U.Fundo(cor);
                caixaGlifo.Text = icone; caixaGlifo.Foreground = U.Frente(cor);
            }
            else caixaIcone.Visibility = Visibility.Collapsed;

            caixaBotoes.Children.Clear();
            Button bNao = null;
            if (nao != null)
            {
                bNao = U.Botao(nao, "BtnSecundario", null, () => Responde(false));
                bNao.IsCancel = true;
                bNao.Margin = new Thickness(0, 0, 12, 0);
                caixaBotoes.Children.Add(bNao);
            }
            Button bSim = U.Botao(sim, tipo == "perigo" ? "BtnPerigo" : "BtnPrimario", null, () => Responde(true));
            bSim.IsDefault = true;
            if (nao == null) bSim.IsCancel = true;
            caixaBotoes.Children.Add(bSim);
            Button foco = tipo == "perigo" && bNao != null ? bNao : bSim;
            AbreCamada(foco);
            return resposta.Task;
        }

        // Fecha dialogo ou "aguarde" sem escolher nada
        public void Cancela()
        {
            if (resposta != null) Responde(false);
            else FechaCamada();
        }

        void Responde(bool r)
        {
            FechaCamada();
            var t = resposta;
            resposta = null;
            if (t != null) t.TrySetResult(r);
        }

        // ---- "aguarde" ----
        public void Ocupado(string texto)
        {
            caixaTopo.Visibility = Visibility.Collapsed;
            caixaBotoes.Children.Clear();
            caixaBotoes.Visibility = Visibility.Collapsed;
            var t = U.Texto(texto, "TxtCorpo");
            t.VerticalAlignment = VerticalAlignment.Center;
            t.MaxWidth = 420;
            var linha = new Grid();
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var g = new Girando(28);
            g.Margin = new Thickness(0, 0, 16, 0);
            linha.Children.Add(g);
            Grid.SetColumn(t, 1);
            linha.Children.Add(t);
            caixaCorpo.Content = linha;
            if (camada.Visibility != Visibility.Visible) AbreCamada(null);
            AutomationProperties.SetName(caixa, texto);
        }

        public void FimOcupado()
        {
            if (resposta == null) FechaCamada();
        }

        void AbreCamada(IInputElement foco)
        {
            if (camada.Visibility != Visibility.Visible) focoAntes = Keyboard.FocusedElement;
            area.IsEnabled = false;
            camada.Visibility = Visibility.Visible;
            if (SystemParameters.ClientAreaAnimation)
                camada.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
            if (foco != null)
                Janela.Dispatcher.BeginInvoke(new Action(() => Keyboard.Focus(foco)), DispatcherPriority.Input);
        }

        void FechaCamada()
        {
            camada.Visibility = Visibility.Collapsed;
            area.IsEnabled = true;
            var antes = focoAntes as UIElement;
            focoAntes = null;
            if (antes != null && antes.IsVisible && antes.IsEnabled) Keyboard.Focus(antes);
        }

        // ---- trabalho em segundo plano ----
        // Roda fora da tela; mostra "aguarde" se passar de um instante
        public async Task<T> Executa<T>(string aguarde, Func<T> trabalho)
        {
            ocupados++;
            area.IsHitTestVisible = false;
            try
            {
                Task<T> t = Task.Run(trabalho);
                if (aguarde != null && await Task.WhenAny(t, Task.Delay(300)) != t) Ocupado(aguarde);
                return await t;
            }
            finally
            {
                ocupados--;
                area.IsHitTestVisible = true;
                if (aguarde != null && ocupados == 0) FimOcupado();
            }
        }

        // Ponto de restauracao do Windows antes da primeira mudanca do dia
        public async Task GarantePonto()
        {
            if (SoLeitura) return;
            Config cfg = Config.Atual;
            string hoje = DateTime.Now.ToString("yyyy-MM-dd");
            if (cfg.UltimoPonto == hoje) return;
            string erro = await Executa("Criando um ponto de restauração do Windows antes da primeira mudança de hoje. Pode levar até um minuto...",
                                        () => Sistema.CriaPontoRestauracao("Sato_fps: antes dos ajustes"));
            cfg.UltimoPonto = hoje;
            Config.Salva();
            if (erro != null) Avisa("Ponto de restauração não criado: " + erro + ". Cada ajuste continua podendo ser desfeito.", "ambar");
        }

        public async Task<Resultado> Aplica(Ajuste a)
        {
            if (a.Confirmar != null && !await Pergunta(a.Titulo, a.Confirmar, "Aplicar mesmo assim", "Cancelar", "normal", Icones.Aviso)) return null;
            await GarantePonto();
            Resultado r;
            try { r = await Executa("Aplicando: " + a.Titulo + "...", () => a.Aplicar()); }
            catch (Exception e) { r = Resultado.Falha(a.Titulo + ": " + Sistema.Explica(e)); }
            Mostra(r);
            AtualizaFaixas();
            return r;
        }

        public async Task<Resultado> Desfaz(Ajuste a)
        {
            Resultado r;
            try { r = await Executa("Voltando ao original: " + a.Titulo + "...", () => a.Desfazer()); }
            catch (Exception e) { r = Resultado.Falha(a.Titulo + ": " + Sistema.Explica(e)); }
            Mostra(r);
            AtualizaFaixas();
            return r;
        }

        // Abre arquivo ou pasta pela area de trabalho (sem herdar o administrador)
        public static void Abre(string caminho)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + caminho + "\"") { UseShellExecute = false }); }
            catch (Exception e) { Log.Escreve("abrir", caminho, e.Message); }
        }
    }
}

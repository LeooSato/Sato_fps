using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Sato_fps.Ui
{
    // Atalho "<jogo> no hard" (Sato_fps.exe --jogar <id>): conta 3 segundos, fecha tudo, abre o jogo e some
    public class JogarDireto
    {
        public readonly Window Janela = new Window();
        readonly JogoInstalado jogo;
        readonly bool admin;
        readonly TextBlock estado = U.Texto("", "TxtCorpo");
        readonly ListaFecha lista = new ListaFecha();
        readonly Border barra = new Border();
        readonly StackPanel botoes = new StackPanel();
        DispatcherTimer relogio;
        int faltam = 3;

        public JogarDireto(JogoInstalado j, bool ehAdmin)
        {
            jogo = j; admin = ehAdmin;
            Janela.Title = "Sato_fps";
            Janela.WindowStyle = WindowStyle.None; Janela.ResizeMode = ResizeMode.NoResize; Janela.AllowsTransparency = true;
            Janela.Background = Brushes.Transparent; Janela.Foreground = U.Cor("Texto");
            Janela.FontFamily = (FontFamily)U.R("Fonte"); Janela.FontSize = 14;
            Janela.UseLayoutRounding = true; Janela.Topmost = true;
            Janela.Width = 480; Janela.SizeToContent = SizeToContent.Height;
            Janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Janela.Content = Monta();
            Janela.MouseLeftButtonDown += (s, e) => { try { Janela.DragMove(); } catch { } };
        }

        FrameworkElement Monta()
        {
            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topo.Children.Add(jogo == null ? U.BlocoIcone(Icones.Aviso, "ambar", 48) : ImagemJogo.Quadro(jogo.Icone, 48));
            var textos = U.Pilha(U.Texto(jogo == null ? "Jogo não encontrado" : jogo.Nome + " no hard", "TxtSecao"), U.M(estado, 0, 2, 0, 0));
            textos.Margin = new Thickness(16, 0, 0, 0); textos.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetLiveSetting(estado, AutomationLiveSetting.Polite);
            Grid.SetColumn(textos, 1);
            topo.Children.Add(textos);

            var trilho = new Border();
            trilho.Height = 4; trilho.CornerRadius = new CornerRadius(2); trilho.Background = U.Cor("Chip"); trilho.Margin = new Thickness(0, 20, 0, 16);
            barra.CornerRadius = new CornerRadius(2); barra.Background = U.Cor("Ligado"); barra.RenderTransformOrigin = new Point(0, 0.5);
            barra.RenderTransform = new ScaleTransform(1, 1);
            trilho.Child = barra;

            botoes.Orientation = Orientation.Horizontal; botoes.HorizontalAlignment = HorizontalAlignment.Right; botoes.Margin = new Thickness(0, 20, 0, 0);
            var pilha = U.Pilha(topo, trilho, lista, botoes);
            if (jogo == null || !admin) { trilho.Visibility = Visibility.Collapsed; lista.Visibility = Visibility.Collapsed; }
            var c = U.Cartao(pilha);
            c.Padding = new Thickness(24); c.BorderBrush = U.Cor("BordaForte"); c.Background = U.Cor("Lateral");
            return c;
        }

        void Botoes(params Button[] l)
        {
            botoes.Children.Clear();
            foreach (Button b in l) { b.Margin = new Thickness(12, 0, 0, 0); botoes.Children.Add(b); }
        }

        static Button Botao(string texto, string estilo, bool cancela, Action clique)
        {
            Button b = U.Botao(texto, estilo, null, clique);
            b.IsCancel = cancela; b.IsDefault = !cancela;
            return b;
        }

        // exemplo: as capturas de tela mostram a janela sem contar nem fechar nada
        public void Comeca(List<Candidato> exemplo)
        {
            if (jogo == null)
            {
                estado.Text = "Ele foi desinstalado ou mudou de lugar. Crie o atalho de novo na página Jogos do Sato_fps.";
                Botoes(Botao("Fechar", "BtnSecundario", true, Sai));
                return;
            }
            if (!admin)
            {
                estado.Text = "Sem administrador, o Sato_fps não consegue fechar os outros programas.";
                Botoes(Botao("Cancelar", "BtnSecundario", true, Sai), Botao("Abrir só o jogo", "BtnPrimario", false, SoOJogo));
                return;
            }
            Conta();
            Botoes(Botao("Cancelar", "BtnSecundario", true, Sai), Botao("Fechar tudo agora", "BtnPrimario", false, Fecha));
            if (exemplo != null) { lista.Mostra(exemplo, null); return; }
            MostraLista();
            relogio = new DispatcherTimer(); relogio.Interval = TimeSpan.FromSeconds(1);
            relogio.Tick += (s, e) => { faltam--; if (faltam <= 0) Fecha(); else Conta(); };
            relogio.Start();
            if (SystemParameters.ClientAreaAnimation)
                barra.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(faltam)));
        }

        void Conta() { estado.Text = "Fecha tudo em " + faltam + " s. Salve o que estiver aberto."; }

        async void MostraLista()
        {
            bool voz = Config.Atual.HardManterVoz;
            try { lista.Mostra(await Task.Run(() => ModoHard.ParaFechar(ModoHard.De(jogo), voz)), null); }
            catch { lista.Diz(""); }
        }

        void Sai()
        {
            if (relogio != null) relogio.Stop();
            Janela.Close();
        }

        void SoOJogo()
        {
            try { jogo.Abre(); }
            catch (Exception e) { estado.Text = "O jogo não abriu: " + Sistema.Explica(e); return; }
            Sai();
        }

        async void Fecha()
        {
            if (relogio != null) relogio.Stop();
            barra.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ((ScaleTransform)barra.RenderTransform).ScaleX = 1;
            lista.Visibility = Visibility.Collapsed;
            botoes.Children.Clear();
            estado.Text = "Fechando tudo...";
            bool voz = Config.Atual.HardManterVoz;
            Action<string> progresso = s => Janela.Dispatcher.BeginInvoke(new Action(() => estado.Text = s));
            Resultado r;
            try { r = await Task.Run(() => { FechaOutraJanela(); return ModoHard.ExecutaEAbre(jogo, voz, progresso); }); }
            catch (Exception e) { r = Resultado.Falha("O modo hard não terminou: " + Sistema.Explica(e)); }
            if (!r.Ok)
            {
                estado.Text = r.Mensagem;
                Botoes(Botao("Fechar", "BtnSecundario", true, Sai));
                return;
            }
            estado.Text = "Pronto: " + r.Mensagem + ". Bom jogo!";
            await Task.Delay(3000);
            Janela.Close();
        }

        // A janela principal do Sato_fps tambem fecha (o medidor de FPS, que nao tem janela, continua)
        static void FechaOutraJanela()
        {
            int eu = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcesses().Where(x => Sistema.EhDoApp(x.ProcessName)))
                using (p)
                    try { if (p.Id != eu && p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
        }
    }
}

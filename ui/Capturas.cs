using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sato_fps.Ui
{
    // Sato_fps.exe --capturas <pasta>: salva cada tela em PNG, so lendo o PC (para conferir o visual)
    public static class Capturas
    {
        class Tamanho
        {
            public string Nome; public double W, H, Escala;
            public Tamanho(string nome, double w, double h, double escala) { Nome = nome; W = w; H = h; Escala = escala; }
        }

        static string[] so;       // --so inicio,jogos,dialogos: so essas telas
        static bool Quer(string id) { return so == null || so.Contains(id); }

        public static void Prepara(Application app, Principal p, string pasta, string filtro)
        {
            so = filtro == null ? null : filtro.Split(',');
            Directory.CreateDirectory(pasta);
            p.Capturando = true;
            Window j = p.Janela;
            j.ShowActivated = false;
            j.ShowInTaskbar = false;
            j.WindowStartupLocation = WindowStartupLocation.Manual;
            j.Left = SystemParameters.VirtualScreenLeft - 5000;
            j.Top = SystemParameters.VirtualScreenTop;
            j.Loaded += async (s, e) =>
            {
                try { await Roda(p, pasta); }
                catch (Exception ex) { File.WriteAllText(Path.Combine(pasta, "erro.txt"), ex.ToString()); }
                app.Shutdown();
            };
        }

        static async Task Roda(Principal p, string pasta)
        {
            var tamanhos = new[] { new Tamanho("100", 1200, 780, 1.0), new Tamanho("150", 1150, 660, 1.5) };
            foreach (Pagina pg in p.Paginas.ToList())
            {
                if (!Quer(pg.Id)) continue;
                var ajustes = pg as PaginaAjustes;
                var partida = pg as PaginaPartida;
                if (partida != null) partida.Exemplo = Partida.Exemplo();      // inventada, so em memoria
                var cs2 = pg as PaginaCs2;
                if (cs2 != null) cs2.ExemploPro = ConfigProUi.Exemplo();       // jogador inventado
                bool lab = pg is PaginaLaboratorio;
                string[] abas = ajustes != null ? new[] { Catalogo.Recomendados, Catalogo.Populares } : lab ? ExemplosLab.Estados : new string[] { null };
                foreach (string aba in abas)
                {
                    if (ajustes != null) ajustes.Aba = aba;
                    if (lab) ExemplosLab.Poe(aba);
                    string nome = pg.Id + (lab ? "-" + aba : aba == Catalogo.Populares ? "-populares" : "");
                    foreach (Tamanho t in tamanhos)
                    {
                        p.Janela.Width = t.W; p.Janela.Height = t.H;
                        p.Vai(pg.Id);
                        await Espera(pg);
                        Salva(p, t.W, t.H, t.Escala, Path.Combine(pasta, nome + "-" + t.Nome + ".png"));
                    }
                    p.Janela.Width = 1200; p.Janela.Height = 780;
                    p.Vai(pg.Id);
                    await Espera(pg);
                    SalvaInteira(p, Path.Combine(pasta, nome + "-inteira.png"));
                }
                if (cs2 != null)
                {
                    p.Janela.Width = p.Janela.MinWidth;
                    await Task.Delay(300);
                    SalvaInteira(p, Path.Combine(pasta, "cs2-estreita.png"));
                }
                if (partida != null) await Extras(p, partida, pasta);
                if (ajustes != null) await Ajustes(p, ajustes, pasta, tamanhos);
                if (!lab) continue;
                ExemplosLab.Poe("escolher");        // o selo "Testado no seu PC" nos cartoes
                p.Vai("ajustes");
                await Espera(p.Atual);
                SalvaInteira(p, Path.Combine(pasta, "laboratorio-selo-inteira.png"));
                ExemplosLab.Poe(null);
            }

            if (Quer("jogar")) await Hard(p, pasta);
            if (!Quer("dialogos")) return;
            p.Janela.Width = 1200; p.Janela.Height = 780;
            p.Vai("ajustes");
            await Espera(p.Atual);
            var corpo = U.Pilha(U.Texto("Estes ainda não estão ativos. Desmarque o que não quiser:", "TxtCorpo"));
            foreach (string t in new[] { "Gravação do Xbox desligada", "Dicas, sugestões e anúncios" })
            {
                var cb = new System.Windows.Controls.CheckBox();
                cb.Style = U.Estilo("Marcar"); cb.IsChecked = true; cb.Margin = new Thickness(0, 10, 0, 0);
                cb.Content = U.Texto(t, "TxtCorpo");
                corpo.Children.Add(cb);
            }
            var ignora = p.Pergunta("Aplicar os recomendados", corpo, "Aplicar", "Cancelar", "normal", Icones.Raio);
            await Task.Delay(500);
            Salva(p, 1200, 780, 1.0, Path.Combine(pasta, "dialogo-100.png"));
            p.Cancela();
            p.Ocupado("Criando um ponto de restauração do Windows antes da primeira mudança de hoje. Pode levar até um minuto...");
            await Task.Delay(500);
            Salva(p, 1200, 780, 1.0, Path.Combine(pasta, "aguarde-100.png"));
            p.Cancela();
            p.Avisa("Dicas, sugestões e anúncios: aplicado.", "verde");
            await Task.Delay(500);
            Salva(p, 1200, 780, 1.0, Path.Combine(pasta, "aviso-100.png"));

            // modo hard com um jogo de exemplo (so a pergunta: nada fecha)
            var cs = new JogoAberto(); cs.Pid = -1; cs.Processo = "cs2"; cs.Nome = "Counter-Strike 2"; cs.Pontos = 200;
            cs.Caminho = @"C:\Jogos\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe";
            cs.Motivo = "jogo conhecido, instalado por um launcher de jogos, ocupa a tela inteira";
            var outro = new JogoAberto(); outro.Pid = -1; outro.Processo = "javaw"; outro.Nome = "Minecraft"; outro.Pontos = 0;
            p.Vai("inicio");
            await Espera(p.Atual);
            var ignora2 = ModoHardUi.Janela(p, new List<JogoAberto> { cs, outro }, new ModoHardUi.Escolha());
            await Task.Delay(2500);
            Salva(p, 1200, 780, 1.0, Path.Combine(pasta, "hard-100.png"));
            p.Cancela();
        }

        // A janela do atalho e a pergunta do "Jogar no hard", com programas de exemplo: nada conta nem fecha
        static async Task Hard(Principal p, string pasta)
        {
            var l = new List<Candidato>();
            string[] nomes = { "Google Chrome", "Discord", "Spotify", "Steam Web Helper", "Armoury Crate", "Logitech G HUB", "Wallpaper Engine", "OneDrive" };
            for (int i = 0; i < nomes.Length; i++) l.Add(new Candidato { Nome = nomes[i].Replace(" ", ""), Descricao = nomes[i], MemoriaMB = 900 - i * 100, Fechar = i != 1, Motivo = i == 1 ? "voz" : null });
            var jogo = Biblioteca.Lista(false).FirstOrDefault() ?? new JogoInstalado { Id = "exemplo", Nome = "Counter-Strike 2", Pasta = @"C:\Jogos" };
            p.Vai("jogos");
            await Espera(p.Atual);
            var ignora = ModoHardUi.PerguntaJogo(p, jogo, l);
            await Task.Delay(500);
            Salva(p, p.Janela.Width, p.Janela.Height, 1.0, Path.Combine(pasta, "jogar-pergunta.png"));
            p.Cancela();
            for (int i = 0; i < 3; i++)
            {
                var j = new JogarDireto(i == 2 ? null : jogo, i != 1);
                j.Janela.WindowStartupLocation = WindowStartupLocation.Manual; j.Janela.ShowActivated = false; j.Janela.ShowInTaskbar = false; j.Janela.Topmost = false;
                j.Janela.Left = p.Janela.Left; j.Janela.Top = p.Janela.Top;
                j.Comeca(l);
                j.Janela.Show();
                await Task.Delay(400);
                var c = (FrameworkElement)j.Janela.Content;
                var rtb = new RenderTargetBitmap((int)(c.ActualWidth * 1.5), (int)(c.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
                rtb.Render(c);
                Grava(rtb, Path.Combine(pasta, "jogar-janela" + i + ".png"));
                j.Janela.Close();
            }
        }

        // Busca com resultado e vazia, filtro e a conferencia de um perfil importado
        static async Task Ajustes(Principal p, PaginaAjustes pg, string pasta, Tamanho[] tamanhos)
        {
            pg.Aba = Catalogo.Recomendados;
            var perfil = Perfil.Le(Perfil.Texto(new[] { "teclas-aderencia", "navegadores-fundo", "rede-economia", "mpo", "modo-jogo", "telemetria", "copilot", "placa-por-jogo", "ajuste-do-futuro" }));
            PlanoPerfil plano = await Task.Run(() => perfil.Compara());
            foreach (Tamanho t in tamanhos)
            {
                p.Janela.Width = t.W; p.Janela.Height = t.H;
                foreach (string[] caso in new[] { new[] { "busca", "rede", "" }, new[] { "vazio", "xadrez", "" }, new[] { "faltam", "", "s" }, new[] { "importar", "", "" } })
                {
                    pg.Procura = caso[1]; pg.SoFaltam = caso[2] == "s";
                    p.Vai(pg.Id);
                    await Espera(pg);
                    if (caso[0] == "importar") { var ignora = pg.Confere(plano); await Task.Delay(500); }
                    Salva(p, t.W, t.H, t.Escala, Path.Combine(pasta, "ajustes-" + caso[0] + "-" + t.Nome + ".png"));
                    if (caso[0] == "importar") p.Cancela();
                }
            }
        }

        // A dica do grafico, a imagem do botao Salvar e a lista de partidas com exemplos
        static async Task Extras(Principal p, PaginaPartida partida, string pasta)
        {
            partida.Tempo.Mostra(168.4, partida.Tempo.Graficos[0]);
            await Task.Delay(200);
            SalvaInteira(p, Path.Combine(pasta, "partida-dica.png"));
            PaginaPartida.Imagem(partida.Exemplo, true, Path.Combine(pasta, "partida-imagem.png"));
            var fps = p.Busca("fps") as PaginaFps;
            fps.Exemplos = Enumerable.Range(0, 11).Select(i => new ItemPartida { Resumo = partida.Exemplo.Resumo }).ToList();
            p.Vai("fps");
            await Espera(fps);
            SalvaInteira(p, Path.Combine(pasta, "fps-exemplos.png"));
            fps.Exemplos = null;
        }

        static async Task Espera(Pagina pg)
        {
            try { await pg.Pronta; } catch { }
            await Task.Delay(600);
        }

        static void Salva(Principal p, double w, double h, double escala, string arquivo)
        {
            p.Janela.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)Math.Round(w * escala), (int)Math.Round(h * escala), 96 * escala, 96 * escala, PixelFormats.Pbgra32);
            var fundo = new DrawingVisual();
            using (DrawingContext dc = fundo.RenderOpen()) dc.DrawRectangle(U.Cor("Fundo"), null, new Rect(0, 0, w, h));
            rtb.Render(fundo);
            rtb.Render(p.Raiz);
            Grava(rtb, arquivo);
        }

        static void SalvaInteira(Principal p, string arquivo)
        {
            p.Janela.UpdateLayout();
            FrameworkElement c = p.Conteudo;
            double cw = c.ActualWidth, ch = c.ActualHeight;
            Vector desl = VisualTreeHelper.GetOffset(c);      // o VisualBrush inclui a margem do elemento
            double w = cw + 80, h = ch + 56;
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(w), (int)Math.Ceiling(h), 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(U.Cor("Fundo"), null, new Rect(0, 0, w, h));
                var vb = new VisualBrush(c);
                vb.Stretch = Stretch.None;
                vb.ViewboxUnits = BrushMappingMode.Absolute; vb.Viewbox = new Rect(desl.X, desl.Y, cw, ch);
                vb.ViewportUnits = BrushMappingMode.Absolute; vb.Viewport = new Rect(40, 16, cw, ch);
                dc.DrawRectangle(vb, null, new Rect(40, 16, cw, ch));
            }
            rtb.Render(dv);
            Grava(rtb, arquivo);
        }

        static void Grava(BitmapSource imagem, string arquivo)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(imagem));
            using (FileStream f = File.Create(arquivo)) enc.Save(f);
        }
    }
}

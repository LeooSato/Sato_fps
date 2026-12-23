using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace Sato_fps.Ui
{
    // Secao "Config de um pro" da pagina do CS2: busca, mostra o que mudaria e so grava no clique
    public class ConfigProUi
    {
        const string SoAdmin = "Abra o Sato_fps como administrador para aplicar.";

        readonly Principal P;
        readonly Func<Task> mudou;              // o cartao de video la em cima precisa ler de novo
        public Pro Atual;                       // fica guardado enquanto o app esta aberto
        string texto = "";

        class Tela { public List<GrupoPro> Grupos; public Mira Minha; public int Altura; public bool Rodando, Volta; }

        TextBox campo;
        Button buscar, voltar, aplicar;
        ContentControl lugar;
        int pedido;                             // so a ultima busca aparece

        public ConfigProUi(Principal p, Func<Task> mudou) { P = p; this.mudou = mudou; }

        public FrameworkElement Monta()
        {
            campo = new TextBox();
            campo.Style = U.Estilo("Campo"); campo.MaxLength = 200; campo.Text = texto;
            AutomationProperties.SetName(campo, "Link do ProSettings, nome do pro ou código de mira");
            var dica = U.M(U.Texto("prosettings.net/players/..., nome do pro ou código de mira", "TxtCorpo"), 20, 0, 12, 0);
            dica.Foreground = U.Cor("TextoSec"); dica.VerticalAlignment = VerticalAlignment.Center; dica.IsHitTestVisible = false;
            dica.TextWrapping = TextWrapping.NoWrap; dica.TextTrimming = TextTrimming.CharacterEllipsis;
            Action mostra = () => dica.Visibility = campo.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            mostra();
            campo.TextChanged += (s, e) => { texto = campo.Text; mostra(); };
            campo.KeyDown += (s, e) => { if (e.Key == Key.Enter && buscar.IsEnabled) { e.Handled = true; Busca(); } };
            var caixa = new Grid(); caixa.Children.Add(campo); caixa.Children.Add(dica);

            buscar = U.Botao("Buscar", "BtnPrimario", Icones.Busca, Busca);
            buscar.Margin = new Thickness(12, 0, 0, 0);
            voltar = U.Botao("Voltar para a minha config", "BtnSecundario", Icones.Desfazer, Volta);
            voltar.Margin = new Thickness(12, 0, 0, 0);
            voltar.IsEnabled = !P.SoLeitura; if (P.SoLeitura) voltar.ToolTip = SoAdmin;
            voltar.Visibility = ConfigPro.TemVolta() ? Visibility.Visible : Visibility.Collapsed;
            var linha = new Grid();
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(buscar, 1); Grid.SetColumn(voltar, 2);
            linha.Children.Add(caixa); linha.Children.Add(buscar); linha.Children.Add(voltar);

            lugar = new ContentControl(); lugar.Focusable = false;
            AutomationProperties.SetLiveSetting(lugar, AutomationLiveSetting.Polite);
            var secao = U.Secao("Config de um pro", "Traz a mira, a resolução, o vídeo e o resto. Você vê o que muda antes, e nada é gravado sem o seu clique.");
            return U.Pilha(secao, U.Cartao(U.Pilha(linha,
                U.M(U.Texto("Quando você clica em Buscar, o app abre só a página desse pro no prosettings.net. Nada do seu PC é enviado. Código de mira não usa a internet.", "TxtLegenda"), 0, 10, 0, 0))), lugar);
        }

        public Task Carrega() { return Atual == null ? Task.FromResult(0) : Mostra(null); }

        void Falhou(string icone, string titulo, string descricao, UIElement acao)
        {
            var f = U.Faixa("ambar", icone, titulo, descricao, acao);
            f.Margin = new Thickness(0, 16, 0, 0);
            lugar.Content = f;
        }

        async void Busca()
        {
            PedidoPro p = ConfigPro.Entende(campo.Text);
            int meu = ++pedido;
            if (p.Erro != null) { Falhou(Icones.Aviso, "Não entendi", p.Erro, null); return; }
            if (p.Mira != null) { Atual = new Pro { Mira = p.Mira }; await Mostra(null); return; }

            buscar.IsEnabled = false;
            lugar.Content = U.M(U.Cartao(U.Carregando("Abrindo a página de " + p.Nome + " no prosettings.net...")), 0, 16, 0, 0);
            Exception erro = null; Pro achado = null;
            try { achado = await Task.Run(() => ConfigPro.Busca(p.Nome)); } catch (Exception e) { erro = e; }
            if (meu != pedido) return;
            buscar.IsEnabled = true;
            if (erro == null) { Atual = achado; await Mostra(null); return; }
            Atual = null;
            if (ConfigPro.NaoAchou(erro))
                Falhou(Icones.Busca, "Não achei \"" + p.Nome + "\" no ProSettings", "Confira o nome ou cole o link da página.",
                    U.Botao("Ver a lista de pros", "BtnSecundario", Icones.Internet, () => Principal.Abre(ConfigPro.ListaDePros)));
            else
            {
                Log.Escreve("config-pro", p.Nome, erro.Message);
                Falhou(Icones.Aviso, "Não deu para ler a página", ConfigPro.ExplicaErro(erro) + ". Se você tiver o código da mira, cole aqui no lugar do link.", null);
            }
        }

        // marcas: o que a pessoa ja tinha marcado, para nao perder ao refazer a lista
        async Task Mostra(Dictionary<string, bool> marcas)
        {
            Pro pro = Atual; int dpi = Config.Atual.Dpi, meu = pedido;
            Tela t = null; string erro = null;
            try
            {
                t = await Task.Run(() =>
                {
                    Cs2Info cs = Cs2Config.Acha();
                    InfoMonitor tela = Hardware.Monitor();
                    var x = new Tela();
                    x.Grupos = ConfigPro.Compara(pro, cs, tela, (w, h) => Hardware.Frequencias(tela.Dispositivo, w, h), dpi);
                    var minha = Cs2Config.Le(cs.ArquivoUsuario);
                    x.Minha = Mira.DosCampos(k => { string v; return minha.TryGetValue(k, out v) ? v : null; });
                    x.Altura = Cs2Config.Inteiro(Cs2Config.Le(cs.ArquivoVideo), "setting.defaultresheight");
                    x.Rodando = Cs2Config.Rodando();
                    x.Volta = ConfigPro.TemVolta();
                    return x;
                });
            }
            catch (Exception e) { erro = Sistema.Explica(e); }
            if (meu != pedido || pro != Atual) return;
            if (erro != null) { Falhou(Icones.Aviso, "Não deu para comparar com o seu CS2", erro, null); return; }
            if (marcas != null)
                foreach (GrupoPro g in t.Grupos)
                {
                    bool m;
                    if (marcas.TryGetValue(g.Id, out m)) g.Marcado = m;
                    foreach (ItemPro i in g.Itens) if (marcas.TryGetValue(g.Id + "/" + i.Rotulo, out m)) i.Marcado = m;
                }
            voltar.Visibility = t.Volta ? Visibility.Visible : Visibility.Collapsed;

            aplicar = U.Botao("Aplicar o que marquei", "BtnPrimario", Icones.Ok, null);
            aplicar.Click += (s, e) => Aplica(t.Grupos);
            var pilha = new StackPanel();
            pilha.Margin = new Thickness(0, 16, 0, 0);
            pilha.Children.Add(Topo(pro, t));
            if (t.Rodando) pilha.Children.Add(U.M(U.Faixa("ambar", Icones.Aviso, "O CS2 está aberto", "Feche o jogo para aplicar: ele regrava os arquivos ao sair.", null), 0, 16, 0, 0));
            var grade = new GradeResponsiva();
            grade.LarguraMinima = 400; grade.MaxColunas = 2; grade.Margin = new Thickness(0, 16, 0, 0);
            foreach (GrupoPro g in t.Grupos) grade.Children.Add(Grupo(g, t.Grupos));
            var ver = ConfigPro.SoParaVer(pro);
            if (ver.Count > 0) grade.Children.Add(SoVer(ver));
            pilha.Children.Add(grade);
            if (pro.NaoEntendi.Count > 0)
                pilha.Children.Add(U.M(U.Texto("Não entendi e deixei de fora: " + string.Join(", ", pro.NaoEntendi) + ".", "TxtLegenda"), 0, 12, 0, 0));
            aplicar.HorizontalAlignment = HorizontalAlignment.Left;
            pilha.Children.Add(U.M(aplicar, 0, 16, 0, 0));
            Conta(t.Grupos);
            lugar.Content = pilha;
        }

        FrameworkElement Topo(Pro pro, Tela t)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var textos = new StackPanel();
            textos.VerticalAlignment = VerticalAlignment.Center;
            var nome = U.Texto(pro.Nome ?? "Mira do código", "TxtCartaoTitulo"); nome.FontSize = 20;
            nome.SetValue(AutomationProperties.HeadingLevelProperty, AutomationHeadingLevel.Level3);
            textos.Children.Add(nome);
            if (pro.Url != null)
                textos.Children.Add(U.M(U.Texto("Fonte: ProSettings.net" + (pro.Atualizado == null ? "" : ", atualizado em " + pro.Atualizado) + ".", "TxtDescricao"), 0, 4, 0, 0));
            var botoes = new WrapPanel(); botoes.Margin = new Thickness(0, 12, 0, 0);
            if (pro.Mira != null) botoes.Children.Add(U.M(U.Botao("Copiar código da mira", "BtnSecundario", Icones.Salvar, () => Copia(pro.Mira)), 0, 0, 12, 8));
            if (pro.Url != null) botoes.Children.Add(U.M(U.Botao("Abrir a página do pro", "BtnFantasma", Icones.Internet, () => Principal.Abre(pro.Url)), 0, 0, 0, 8));
            textos.Children.Add(botoes);
            g.Children.Add(textos);
            if (pro.Mira != null)
            {
                const double lado = 116;
                // a do pro ja na altura em que voce joga: o jogo faz essa conta
                double zoom = DesenhoMira.Zoom(pro.Mira, t.Altura, lado);
                if (t.Minha != null) zoom = Math.Min(zoom, DesenhoMira.Zoom(t.Minha, t.Altura, lado));
                var miras = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 0, 0) };
                if (t.Minha != null) miras.Children.Add(Quadro(t.Minha, t.Altura, zoom, lado, "A sua"));
                miras.Children.Add(U.M(Quadro(pro.Mira, t.Altura, zoom, lado, pro.Url == null ? "A do código" : "A do pro"), 12, 0, 0, 0));
                var desenho = U.Pilha(miras, U.M(U.Texto("Desenho aproximado" + (zoom > 1 ? ", " + zoom + "x maior" : "") + ".", "TxtLegenda"), 0, 6, 0, 0));
                ((TextBlock)desenho.Children[1]).HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(desenho, 1);
                g.Children.Add(desenho);
            }
            return U.Cartao(g);
        }

        static FrameworkElement Quadro(Mira m, int altura, double zoom, double lado, string nome)
        {
            var d = new DesenhoMira(m, altura, zoom) { Width = lado, Height = lado };
            AutomationProperties.SetName(d, nome + ": " + Mira.Estilos[m.Estilo]);
            var t = U.Texto(nome, "TxtLegenda"); t.HorizontalAlignment = HorizontalAlignment.Center;
            return U.Pilha(d, U.M(t, 0, 6, 0, 0));
        }

        FrameworkElement Grupo(GrupoPro g, List<GrupoPro> todos)
        {
            int mudam = g.Itens.Count(i => !i.Igual);
            bool igual = g.Motivo == null && mudam == 0;
            var pilha = new StackPanel();
            var linhas = new StackPanel();
            var titulo = U.Texto(g.Titulo, "TxtCorpo"); titulo.FontWeight = FontWeights.SemiBold;

            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (g.Motivo == null && !igual)
            {
                var cb = new CheckBox { Style = U.Estilo("Marcar"), IsChecked = g.Marcado, Content = titulo };
                AutomationProperties.SetName(cb, g.Titulo);
                linhas.IsEnabled = g.Marcado;
                cb.Click += (s, e) => { g.Marcado = linhas.IsEnabled = cb.IsChecked == true; Conta(todos); };
                topo.Children.Add(cb);
            }
            else
            {
                var l = U.Linha(U.M(U.Icone(g.Icone, 16, U.Cor("TextoSec")), 2, 0, 14, 0), titulo);
                l.MinHeight = 28; titulo.VerticalAlignment = VerticalAlignment.Center;
                topo.Children.Add(l);
            }
            var selo = igual ? U.Selo("Já está igual", "verde", Icones.Ok) : g.Motivo != null ? null : U.Selo(U.Plural(mudam, "diferente", "diferentes"), "violeta", null);
            if (selo != null) { selo.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(selo, 1); topo.Children.Add(selo); }
            pilha.Children.Add(topo);

            if (g.Nota != null) pilha.Children.Add(U.M(U.Texto(g.Nota, "TxtLegenda"), 0, 6, 0, 0));
            if (g.Id == "sensibilidade") pilha.Children.Add(CampoDpi(todos));
            if (g.Motivo != null) pilha.Children.Add(U.M(U.Texto(g.Motivo, "TxtDescricao"), 0, 8, 0, 0));
            foreach (ItemPro i in g.Itens.Where(x => !x.Igual)) linhas.Children.Add(Linha(g, i, todos));
            linhas.Margin = new Thickness(0, 8, 0, 0);
            if (linhas.Children.Count > 0) pilha.Children.Add(linhas);
            var iguais = g.Itens.Where(i => i.Igual).Select(i => i.Rotulo).ToList();
            if (iguais.Count > 0 && !igual) pilha.Children.Add(U.M(U.Texto("Já iguais: " + string.Join(", ", iguais) + ".", "TxtLegenda"), 0, 10, 0, 0));
            if (g.Id == "mira" && g.Motivo == null && !igual)
                pilha.Children.Add(U.M(U.Texto("Se a mira não mudar no jogo, copie o código e importe em Configurações > Mira e luneta.", "TxtLegenda"), 0, 10, 0, 0));
            return U.Cartao(pilha);
        }

        FrameworkElement Linha(GrupoPro g, ItemPro i, List<GrupoPro> todos)
        {
            var l = new Grid();
            l.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            l.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            var r = U.Texto(i.Rotulo, "TxtDescricao"); r.TextWrapping = TextWrapping.Wrap; r.Margin = new Thickness(0, 0, 12, 0);
            var v = U.Texto("", "TxtDescricao"); v.TextWrapping = TextWrapping.Wrap;
            v.Inlines.Add(new Run(i.Meu + "  →  "));
            v.Inlines.Add(new Run(i.Dele) { Foreground = U.Cor("Texto"), FontWeight = FontWeights.SemiBold });
            Grid.SetColumn(v, 1);
            l.Children.Add(r); l.Children.Add(v);
            FrameworkElement tudo = l;
            if (i.Aviso != null)
            {
                var a = U.Texto(i.Aviso, "TxtLegenda"); a.Foreground = U.Cor("SeloAmbar");
                tudo = U.Pilha(l, a);
            }
            if (!g.LinhaALinha) { tudo.Margin = new Thickness(32, 4, 0, 4); return tudo; }
            var cb = new CheckBox { Style = U.Estilo("Marcar"), IsChecked = i.Marcado, Content = tudo, Margin = new Thickness(0, 4, 0, 4) };
            AutomationProperties.SetName(cb, i.Rotulo + ": " + i.Meu + " para " + i.Dele + (i.Aviso == null ? "" : ". " + i.Aviso));
            cb.Click += (s, e) => { i.Marcado = cb.IsChecked == true; Conta(todos); };
            return cb;
        }

        FrameworkElement CampoDpi(List<GrupoPro> todos)
        {
            int dpi = Config.Atual.Dpi;
            var t = new TextBox { Style = U.Estilo("Campo"), Width = 110, MaxLength = 5, Text = dpi > 0 ? dpi.ToString() : "" };
            AutomationProperties.SetName(t, "DPI do seu mouse");
            Func<Task> muda = async () =>
            {
                int n;
                if (t.Text.Trim() == (Config.Atual.Dpi > 0 ? Config.Atual.Dpi.ToString() : "")) return;
                if (!int.TryParse(t.Text.Trim(), out n) || n < 50 || n > 64000) { P.Avisa("DPI do mouse: use um número de 50 a 64000, como 800.", "ambar"); return; }
                Config.Atual.Dpi = n; Config.Salva();
                var marcas = Marcas(todos); marcas["sensibilidade"] = true;      // quem disse o DPI quer a sensibilidade
                await Mostra(marcas);
            };
            t.LostKeyboardFocus += async (s, e) => await muda();
            t.KeyDown += async (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; await muda(); } };
            var l = U.Linha(U.M(U.Texto("DPI do seu mouse", "TxtDescricao"), 0, 0, 12, 0), t);
            ((TextBlock)l.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            l.Margin = new Thickness(0, 10, 0, 0);
            return l;
        }

        static FrameworkElement SoVer(List<KeyValuePair<string, string>> ver)
        {
            var t = U.Texto("Só para você ver", "TxtCorpo"); t.FontWeight = FontWeights.SemiBold;
            var pilha = U.Pilha(t, U.M(U.Texto("Fica no driver, no monitor, no mouse ou na Steam: o app não mexe.", "TxtLegenda"), 0, 6, 0, 8));
            foreach (var kv in ver)
            {
                var l = new Grid();
                l.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                l.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
                var v = U.Texto(kv.Value, "TxtDescricao"); v.Foreground = U.Cor("Texto"); v.TextWrapping = TextWrapping.Wrap;
                Grid.SetColumn(v, 1);
                l.Children.Add(U.M(U.Texto(kv.Key, "TxtDescricao"), 0, 0, 12, 0)); l.Children.Add(v);
                l.Margin = new Thickness(0, 4, 0, 4);
                pilha.Children.Add(l);
            }
            return U.Cartao(pilha);
        }

        static Dictionary<string, bool> Marcas(List<GrupoPro> grupos)
        {
            var d = new Dictionary<string, bool>();
            foreach (GrupoPro g in grupos.Where(x => x.Motivo == null))
            {
                d[g.Id] = g.Marcado;
                foreach (ItemPro i in g.Itens) d[g.Id + "/" + i.Rotulo] = i.Marcado;
            }
            return d;
        }

        void Conta(List<GrupoPro> grupos)
        {
            int n = grupos.Where(g => g.Marcado && g.Motivo == null).Sum(g => g.Itens.Count(i => !i.Igual && (!g.LinhaALinha || i.Marcado)));
            aplicar.IsEnabled = n > 0 && !P.SoLeitura;
            aplicar.ToolTip = P.SoLeitura ? SoAdmin : n == 0 ? "Nada marcado para mudar." : null;
        }

        void Copia(Mira m)
        {
            try { Clipboard.SetText(m.Codigo()); P.Avisa("Código copiado. No CS2, importe em Configurações > Mira e luneta.", "verde"); }
            catch (Exception e) { P.Mostra(Resultado.Falha("Não deu para copiar: " + Sistema.Explica(e))); }
        }

        async void Aplica(List<GrupoPro> grupos)
        {
            string nome = Atual == null ? null : Atual.Nome;
            await P.GarantePonto();
            Resultado r;
            try { r = await P.Executa("Gravando no CS2...", () => ConfigPro.Aplica(grupos, nome)); }
            catch (Exception e) { r = Resultado.Falha("Não apliquei: " + Sistema.Explica(e)); }
            await Depois(r, Marcas(grupos));
        }

        async void Volta()
        {
            string dia = ConfigPro.Desde();
            if (!await P.Pergunta("Voltar para a sua config?", "O que veio de um pro volta para como estava" + (dia == null ? "" : " em " + dia) + ". Se depois disso você mudou algo desses campos dentro do jogo, essa mudança também sai.",
                "Voltar", "Cancelar", "normal", Icones.Desfazer)) return;
            Resultado r;
            try { r = await P.Executa("Voltando a sua config...", () => ConfigPro.Volta()); }
            catch (Exception e) { r = Resultado.Falha("Não voltei: " + Sistema.Explica(e)); }
            await Depois(r, null);
        }

        async Task Depois(Resultado r, Dictionary<string, bool> marcas)
        {
            P.Mostra(r);
            P.AtualizaFaixas();
            voltar.Visibility = ConfigPro.TemVolta() ? Visibility.Visible : Visibility.Collapsed;
            await Task.WhenAll(Atual == null ? Task.FromResult(0) : Mostra(marcas), mudou());
        }

        // Jogador inventado, para conferir a tela
        public static Pro Exemplo()
        {
            var p = new Pro { Nome = "Jogador de exemplo", Url = "https://prosettings.net/", Atualizado = "05/12/2026" };
            p.Mira = new Mira { Estilo = 4, Tamanho = 6, Espessura = 2, Espaco = 3, R = 0, G = 255, B = 170, Contorno = 1, Altura = 960, Precisao = 2 };
            foreach (string s in new[] { "cs2_mouse/dpi=400", "cs2_mouse/sensitivity=2.2", "cs2_mouse/zoom_sensitivity_ratio_mouse=0.9", "cs2_mouse/hz=1000", "cs2_video_settings/resolution=1024x768",
                "cs2_video_settings/scaling_mode=Stretched", "cs2_video_settings/display_mode=Fullscreen", "cs2_video_settings/brightness=95%", "cs2_video_settings/max_fps=0",
                "cs2_video_settings/multisampling_anti-aliasing_mode=8x MSAA", "cs2_video_settings/global_shadow_quality=High", "cs2_video_settings/model_texture_detail=Medium", "cs2_video_settings/shader_detail=Low",
                "cs2_video_settings/texture_filtering_mode=Anisotropic 8x", "cs2_video_settings/ambient_occlusion=Disabled", "cs2_video_settings/nvidia_reflex_low_latency=Enabled", "cs2_viewmodel/viewmodel_fov=62",
                "cs2_viewmodel/viewmodel_offset_x=1.5", "cs2_viewmodel/viewmodel_offset_y=0", "cs2_viewmodel/viewmodel_offset_z=-1", "cs2_hud/cl_hud_color=Pink", "cs2_hud/hud_scaling=0.9",
                "cs2_radar/cl_radar_scale=0.45", "cs2_radar/cl_radar_rotate=Yes", "cs2_launch_options/texto=-novid" })
            { int i = s.IndexOf('='); p.Campos[s.Substring(0, i)] = s.Substring(i + 1); }
            p.NaoEntendi.Add("Partículas (Extreme)");
            return p;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    public class PaginaInicializacao : Pagina
    {
        public override string Id { get { return "inicializacao"; } }
        public override string Nome { get { return "Inicialização e limpeza"; } }
        public override string Icone { get { return Icones.Ligar; } }
        public override string Grupo { get { return "Otimizar"; } }

        ContentControl lugarApps, lugarLimpeza, lugarHibernacao;
        TextBlock resumoApps, totalMarcado;
        List<AlvoLimpeza> alvos;
        readonly Dictionary<string, CheckBox> marcados = new Dictionary<string, CheckBox>();
        readonly Dictionary<string, TextBlock> tamanhos = new Dictionary<string, TextBlock>();
        Button limpar;

        public override FrameworkElement Monta()
        {
            marcados.Clear(); tamanhos.Clear();
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("Inicialização e limpeza",
                "Menos programas abrindo com o Windows e menos arquivos velhos ocupando o disco.", null));

            resumoApps = U.Texto("", "TxtDescricao");
            var tituloApps = U.Secao("Apps que abrem com o Windows",
                "Desligar aqui é o mesmo que no Gerenciador de Tarefas > Aplicativos de inicialização, então dá para religar por lá também.");
            tituloApps.Margin = new Thickness(0, 0, 0, 12);
            raiz.Children.Add(tituloApps);
            lugarApps = new ContentControl();
            lugarApps.Focusable = false;
            lugarApps.Content = U.Cartao(U.Carregando("Procurando os apps..."));
            raiz.Children.Add(lugarApps);

            raiz.Children.Add(U.Secao("Limpeza", "Temporários, caches e restos que se refazem sozinhos. O que você marcar fica lembrado. Não dá para desfazer."));
            lugarLimpeza = new ContentControl();
            lugarLimpeza.Focusable = false;
            lugarLimpeza.Content = MontaLimpeza();
            raiz.Children.Add(lugarLimpeza);

            raiz.Children.Add(U.Secao("Arquivo de hibernação", "Ocupa vários GB e só serve para hibernar. Este tem Desfazer."));
            lugarHibernacao = new ContentControl();
            lugarHibernacao.Focusable = false;
            raiz.Children.Add(lugarHibernacao);

            Pronta = Task.WhenAll(CarregaApps(), MedeLimpeza(), CarregaHibernacao());
            return raiz;
        }

        // ---- apps de inicializacao ----
        async Task CarregaApps()
        {
            List<ItemInicio> lista;
            try { lista = await Task.Run(() => Inicializacao.Lista()); }
            catch (Exception e) { lugarApps.Content = U.Cartao(U.Vazio(Icones.Aviso, "Não deu para ler a lista", Sistema.Explica(e))); return; }
            if (lista.Count == 0)
            {
                lugarApps.Content = U.Cartao(U.Vazio(Icones.Ligar, "Nenhum app abre com o Windows", "Nada para desligar por aqui."));
                return;
            }
            var pilha = new StackPanel();
            int ligados = lista.Count(i => i.Ligado);
            var cab = U.Texto(U.Plural(ligados, "app abre", "apps abrem") + " com o Windows · " + U.Plural(lista.Count - ligados, "desligado", "desligados"), "TxtLegenda");
            cab.Margin = new Thickness(0, 0, 0, 8);
            pilha.Children.Add(cab);
            bool primeiro = true;
            foreach (ItemInicio item in lista.OrderBy(i => i.Travado ? 1 : 0).ThenByDescending(i => i.Ligado).ThenBy(i => i.Exibicao, StringComparer.CurrentCultureIgnoreCase))
            {
                if (!primeiro) pilha.Children.Add(U.Divisor(0, 0));
                primeiro = false;
                pilha.Children.Add(LinhaApp(item));
            }
            lugarApps.Content = U.Cartao(pilha);
        }

        FrameworkElement LinhaApp(ItemInicio item)
        {
            var g = new Grid();
            g.Margin = new Thickness(0, 10, 0, 10);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var chave = new CheckBox();
            chave.Style = U.Estilo("Interruptor");
            chave.IsChecked = item.Ligado;
            chave.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(chave, item.Exibicao + (item.Ligado ? ": abre com o Windows" : ": não abre com o Windows"));
            ToolTipService.SetShowOnDisabled(chave, true);
            if (P.SoLeitura) { chave.IsEnabled = false; chave.ToolTip = "Abra o Sato_fps como administrador para mudar."; }
            else if (item.Travado && item.Ligado) { chave.IsEnabled = false; chave.ToolTip = "O Sato_fps não desliga " + item.Aviso.ToLowerInvariant() + "."; }
            chave.Click += async (s, e) =>
            {
                chave.IsEnabled = false;
                Resultado r;
                try { r = await P.Executa(null, () => Inicializacao.Alterna(item)); }
                catch (Exception ex) { r = Resultado.Falha(Sistema.Explica(ex)); }
                if (!r.Ok) P.Mostra(r);
                else P.Avisa(item.Exibicao + (item.Ligado ? " não abre mais com o Windows." : " volta a abrir com o Windows."), "verde");
                await CarregaApps();
            };
            g.Children.Add(chave);

            var textos = new StackPanel();
            textos.Margin = new Thickness(4, 0, 16, 0);
            textos.VerticalAlignment = VerticalAlignment.Center;
            var nome = U.Texto(item.Exibicao, "TxtCorpo");
            nome.FontWeight = FontWeights.SemiBold;
            nome.TextTrimming = TextTrimming.CharacterEllipsis; nome.TextWrapping = TextWrapping.NoWrap;
            textos.Children.Add(nome);
            string detalhe = (string.IsNullOrEmpty(item.Editor) ? "" : item.Editor + " · ") + item.OrigemTexto;
            var det = U.Texto(detalhe, "TxtDescricao");
            det.FontSize = 12; det.TextTrimming = TextTrimming.CharacterEllipsis; det.TextWrapping = TextWrapping.NoWrap;
            det.ToolTip = item.Comando;
            textos.Children.Add(det);
            Grid.SetColumn(textos, 1);
            g.Children.Add(textos);

            var selos = new WrapPanel();
            selos.VerticalAlignment = VerticalAlignment.Center;
            if (item.Travado) selos.Children.Add(U.Selo("Mantenha: " + item.Aviso, "ambar", Icones.Escudo));
            else if (item.Aviso != null) selos.Children.Add(U.Selo(item.Aviso, "neutro", Icones.Info));
            if (!item.Ligado) selos.Children.Add(U.Selo("Desligado", "neutro", null));
            foreach (FrameworkElement f in selos.Children) f.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(selos, 2);
            g.Children.Add(selos);
            return g;
        }

        // ---- limpeza ----
        FrameworkElement MontaLimpeza()
        {
            alvos = Limpeza.Alvos();
            var cfg = Config.Atual;
            var pilha = new StackPanel();
            string grupo = null;
            foreach (AlvoLimpeza a in alvos)
            {
                if (a.Grupo != grupo)
                {
                    var titulo = U.Texto(a.Grupo, "TxtCartaoTitulo");
                    titulo.Margin = new Thickness(0, grupo == null ? 0 : 20, 0, 4);
                    pilha.Children.Add(titulo);
                    grupo = a.Grupo;
                }
                else pilha.Children.Add(U.Divisor(0, 0));
                var g = new Grid();
                g.Margin = new Thickness(0, 10, 0, 10);
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var cb = new CheckBox();
                cb.Style = U.Estilo("Marcar");
                cb.IsChecked = cfg.LimpezaMarcados == null ? a.Marcado : cfg.LimpezaMarcados.Contains(a.Id);
                var textos = U.Pilha(U.Texto(a.Nome, "TxtCorpo"), U.Texto(a.Descricao, "TxtDescricao"));
                ((TextBlock)textos.Children[0]).FontWeight = FontWeights.SemiBold;
                if (a.Aviso != null)
                {
                    var aviso = U.Texto(a.Aviso, "TxtDescricao");
                    aviso.Foreground = U.Cor("SeloAmbar");
                    aviso.Margin = new Thickness(0, 2, 0, 0);
                    textos.Children.Add(aviso);
                }
                cb.Content = textos;
                AutomationProperties.SetName(cb, a.Nome);
                if (a.Aviso != null) AutomationProperties.SetHelpText(cb, a.Aviso);
                ToolTipService.SetShowOnDisabled(cb, true);
                if (a.PrecisaAdmin && P.SoLeitura) { cb.IsChecked = false; cb.IsEnabled = false; cb.ToolTip = "Precisa de administrador."; }
                cb.Click += (s, e) => { GuardaMarcados(); AtualizaBotao(); };
                marcados[a.Id] = cb;
                g.Children.Add(cb);
                var tam = U.Texto(a.SemMedida ? "—" : "Medindo...", "TxtDescricao");
                tam.VerticalAlignment = VerticalAlignment.Center; tam.Margin = new Thickness(16, 0, 0, 0);
                tam.TextAlignment = TextAlignment.Right; tam.MinWidth = 110;
                Grid.SetColumn(tam, 1);
                tamanhos[a.Id] = tam;
                g.Children.Add(tam);
                pilha.Children.Add(g);
            }
            limpar = U.Botao("Limpar marcados", "BtnPrimario", Icones.Vassoura, Limpar);
            limpar.IsEnabled = false;
            totalMarcado = U.Texto("Arquivos em uso ficam. Navegador e Steam abertos são pulados.", "TxtDescricao");
            totalMarcado.VerticalAlignment = VerticalAlignment.Center; totalMarcado.Margin = new Thickness(16, 0, 0, 0);
            pilha.Children.Add(U.Divisor(8, 0));
            pilha.Children.Add(U.M(U.Linha(limpar, totalMarcado), 0, 16, 0, 0));
            return U.Cartao(pilha);
        }

        void GuardaMarcados()
        {
            var cfg = Config.Atual;
            // os que precisam de administrador e estao travados no modo so leitura mantem o que estava
            var lista = new List<string>();
            foreach (AlvoLimpeza a in alvos)
            {
                CheckBox cb = marcados[a.Id];
                bool marcado = cb.IsEnabled ? cb.IsChecked == true
                             : (cfg.LimpezaMarcados == null ? a.Marcado : cfg.LimpezaMarcados.Contains(a.Id));
                if (marcado) lista.Add(a.Id);
            }
            cfg.LimpezaMarcados = lista;
            Config.Salva();
        }

        async Task MedeLimpeza()
        {
            var lista = alvos;
            await Task.Run(() =>
            {
                foreach (AlvoLimpeza a in lista)
                {
                    try { Limpeza.Mede(a); } catch { a.Bytes = -1; }
                }
            });
            foreach (AlvoLimpeza a in lista)
            {
                if (a.SemMedida) continue;
                tamanhos[a.Id].Text = a.Bytes < 0 ? (a.PrecisaAdmin && P.SoLeitura ? "precisa de admin" : "não deu para medir")
                                    : a.Arquivos == 0 ? "vazio" : Limpeza.Tamanho(a.Bytes) + " · " + U.Plural(a.Arquivos, "arquivo", "arquivos");
            }
            AtualizaBotao();
        }

        List<AlvoLimpeza> Escolhidos()
        {
            return alvos.Where(a => marcados[a.Id].IsChecked == true && marcados[a.Id].IsEnabled).ToList();
        }

        void AtualizaBotao()
        {
            if (limpar == null) return;
            var escolhidos = Escolhidos();
            limpar.IsEnabled = escolhidos.Count > 0;
            if (P.SoLeitura && !limpar.IsEnabled) limpar.ToolTip = "Abra o Sato_fps como administrador para limpar as pastas do Windows.";
            long total = escolhidos.Where(a => a.Bytes > 0).Sum(a => a.Bytes);
            if (totalMarcado != null && escolhidos.Count > 0)
                totalMarcado.Text = U.Plural(escolhidos.Count, "item marcado", "itens marcados") + (total > 0 ? " · até " + Limpeza.Tamanho(total) : "") + ". Arquivos em uso ficam.";
        }

        async void Limpar()
        {
            var escolhidos = Escolhidos();
            if (escolhidos.Count == 0) return;
            long total = escolhidos.Where(a => a.Bytes > 0).Sum(a => a.Bytes);
            var corpo = new StackPanel();
            corpo.Children.Add(U.Texto(string.Join(", ", escolhidos.Select(a => a.Nome)) + ".", "TxtCorpo"));
            corpo.Children.Add(U.M(U.Texto((total > 0 ? "Até " + Limpeza.Tamanho(total) + ". " : "") + "Isto não dá para desfazer.", "TxtDescricao"), 0, 8, 0, 12));
            foreach (AlvoLimpeza a in escolhidos.Where(x => x.Aviso != null))
                corpo.Children.Add(ModoJogoUi.Item(Icones.Aviso, a.Nome, a.Aviso));
            if (!await P.Pergunta("Limpar agora?", corpo, "Limpar", "Cancelar", "perigo", Icones.Lixeira)) return;

            List<Resultado> msgs;
            P.Ocupado("Limpando...");
            try
            {
                var janela = P.Janela.Dispatcher;
                msgs = await Task.Run(() =>
                {
                    var l = new List<Resultado>();
                    for (int i = 0; i < escolhidos.Count; i++)
                    {
                        AlvoLimpeza a = escolhidos[i];
                        string texto = "Limpando " + a.Nome.ToLowerInvariant() + " (" + (i + 1) + " de " + escolhidos.Count + ")" + (a.Id == "componentes" ? ". Este demora uns minutos..." : "...");
                        janela.BeginInvoke(new Action(() => P.Ocupado(texto)));
                        try { l.Add(Limpeza.Limpa(a)); }
                        catch (Exception e) { l.Add(Resultado.Falha(a.Nome + ": " + Sistema.Explica(e))); }
                    }
                    return l;
                });
            }
            finally { P.FimOcupado(); }

            if (escolhidos.Any(a => a.Id == "shaders"))
            {
                Config.Atual.DriverVisto = await Task.Run(() => Limpeza.VersaoDriver());
                Config.Salva();
            }
            long liberado = msgs.Sum(r => r.Bytes);
            var res = new StackPanel();
            res.Children.Add(U.M(U.Texto("Liberado: " + Limpeza.Tamanho(liberado), "TxtCartaoTitulo"), 0, 0, 0, 12));
            foreach (Resultado r in msgs)
                res.Children.Add(ModoJogoUi.Item(r.Ok ? Icones.Ok : Icones.Aviso, r.Mensagem.Split(':')[0], r.Mensagem.Contains(":") ? r.Mensagem.Substring(r.Mensagem.IndexOf(':') + 1).Trim() : ""));
            bool ok = msgs.All(r => r.Ok);
            await P.Pergunta(ok ? "Limpeza feita" : "Limpeza com avisos", res, "Ok", null, "info", ok ? Icones.Ok : Icones.Aviso);
            lugarLimpeza.Content = MontaLimpeza();
            await MedeLimpeza();
        }

        // ---- hibernacao ----
        async Task CarregaHibernacao()
        {
            Ajuste a = null; Situacao s = null;
            try { await Task.Run(() => { a = Limpeza.AjusteHibernacao(); s = a.Le(); }); }
            catch (Exception e) { lugarHibernacao.Content = U.Texto("Não deu para ler a hibernação: " + Sistema.Explica(e), "TxtDescricao"); return; }
            var grade = new GradeResponsiva();
            grade.LarguraMinima = 320; grade.MaxColunas = 2;
            grade.Children.Add(CartaoAjuste.Novo(P, a, s, "Desligar", () => { var ignora = CarregaHibernacao(); }));
            lugarHibernacao.Content = grade;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    public class PaginaRestaurar : Pagina
    {
        public override string Id { get { return "restaurar"; } }
        public override string Nome { get { return "Restaurar"; } }
        public override string Icone { get { return Icones.Desfazer; } }

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            var todos = Backup.Todos();
            var desfazerTudo = U.Botao("Desfazer todas as otimizações", "BtnPerigo", Icones.Desfazer, DesfazerTudo);
            desfazerTudo.IsEnabled = !P.SoLeitura && todos.Count > 0;
            if (P.SoLeitura) desfazerTudo.ToolTip = "Abra o Sato_fps como administrador para desfazer.";
            else if (todos.Count == 0) desfazerTudo.ToolTip = "Não há nada para desfazer.";
            raiz.Children.Add(U.Cabecalho("Restaurar",
                "Tudo o que o Sato_fps mudou, com o valor de antes guardado. Desfaça um item ou tudo de uma vez.", desfazerTudo));

            // o que mudou
            var grupos = todos.GroupBy(o => o.Ajuste).OrderByDescending(g => g.Max(o => o.Ordem)).ToList();
            if (grupos.Count == 0)
                raiz.Children.Add(U.Cartao(U.Vazio(Icones.Ok, "Nada mudado pelo app",
                    "Tudo está como o Windows deixou. Quando você aplicar um ajuste, ele aparece aqui com o valor de antes.")));
            else
            {
                var pilha = new StackPanel();
                pilha.Children.Add(U.M(U.Texto(U.Plural(grupos.Count, "ajuste ativo", "ajustes ativos") + " · " + U.Plural(todos.Count, "valor guardado", "valores guardados"), "TxtLegenda"), 0, 0, 0, 8));
                bool primeiro = true;
                foreach (var g in grupos)
                {
                    if (!primeiro) pilha.Children.Add(U.Divisor(0, 0));
                    primeiro = false;
                    pilha.Children.Add(LinhaGrupo(g.Key, g.ToList()));
                }
                raiz.Children.Add(U.Cartao(pilha));
            }

            // ferramentas do Windows
            raiz.Children.Add(U.Secao("Ponto de restauração", "Uma foto do sistema que o Windows guarda. O Sato_fps cria um antes da primeira mudança de cada dia."));
            var criar = U.Botao("Criar ponto agora", "BtnSecundario", Icones.Escudo, CriarPonto);
            criar.IsEnabled = !P.SoLeitura;
            var abrir = U.Botao("Abrir a Restauração do Sistema", "BtnFantasma", "\uE8A7", () =>
            {
                try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "rstrui.exe")) { UseShellExecute = true }); }
                catch (Exception e) { P.Avisa("Não abriu: " + Sistema.Explica(e), "rosa"); }
            });
            abrir.Margin = new Thickness(12, 0, 0, 0);
            string ultimo = Config.Atual.UltimoPonto;
            var info = U.Texto(ultimo == null ? "Nenhum ponto criado pelo app ainda." : "Último ponto pedido pelo app: " + DataCurta(ultimo) + ".", "TxtDescricao");
            info.Margin = new Thickness(0, 12, 0, 0);
            raiz.Children.Add(U.Cartao(U.Pilha(U.Linha(criar, abrir), info)));

            // o que nao volta por aqui
            raiz.Children.Add(U.Secao("Bom saber", null));
            var avisos = new StackPanel();
            avisos.Children.Add(Dica(Icones.Lixeira, "A limpeza não volta", "Arquivos temporários apagados não fazem falta, mas não dá para recuperar."));
            avisos.Children.Add(Dica(Icones.Velocidade, "Overclock volta sozinho", "O do modo jogo é desfeito quando o CS2 fecha. Se o PC travar no meio, reiniciar também volta."));
            avisos.Children.Add(Dica(Icones.Chip, "Serviços do modo jogo", "Voltam quando o CS2 fecha (se \"Religar\" estiver ligado) ou ao reiniciar o PC."));
            avisos.Children.Add(Dica(Icones.Ajuda, "Se o Windows não abrir direito", "No Modo de Segurança, abra o Prompt de Comando como administrador e rode: Sato_fps.exe --desfazer-tudo"));
            raiz.Children.Add(U.Cartao(avisos));
            return raiz;
        }

        static string DataCurta(string iso)
        {
            DateTime d;
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d))
                return d.ToString(iso.Length <= 10 ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm");
            return iso;
        }

        FrameworkElement LinhaGrupo(string id, List<Original> itens)
        {
            var g = new Grid();
            g.Margin = new Thickness(0, 12, 0, 12);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string titulo = itens[0].Titulo ?? id;
            var textos = new StackPanel();
            var t = U.Texto(titulo, "TxtCorpo"); t.FontWeight = FontWeights.SemiBold;
            textos.Children.Add(t);
            string quando = DataCurta(itens.OrderBy(o => o.Ordem).First().Quando);
            textos.Children.Add(U.Texto("Desde " + quando + " · " + U.Plural(itens.Count, "item", "itens") + (itens.Any(o => o.PedeReinicio) ? " · desfazer pede reiniciar" : ""), "TxtDescricao"));
            var lista = U.Texto(string.Join("\n", itens.OrderBy(o => o.Ordem).Take(6).Select(o => "• " + o.Descricao)) + (itens.Count > 6 ? "\n• e mais " + (itens.Count - 6) : ""), "TxtDescricao");
            lista.FontSize = 12; lista.LineHeight = 18; lista.Margin = new Thickness(0, 6, 0, 0);
            textos.Children.Add(lista);
            g.Children.Add(textos);

            var desfazer = U.Botao("Desfazer", "BtnSecundario", Icones.Desfazer, null);
            desfazer.VerticalAlignment = VerticalAlignment.Top;
            desfazer.Margin = new Thickness(16, 0, 0, 0);
            desfazer.IsEnabled = !P.SoLeitura;
            desfazer.Click += async (s, e) =>
            {
                desfazer.IsEnabled = false;
                Ajuste a = Catalogo.Busca(id);
                if (a == null)
                {
                    a = new Ajuste();
                    a.Id = id; a.Titulo = titulo; a.PedeReinicio = itens.Any(o => o.PedeReinicio);
                    if (itens.Any(o => o.Tipo == "efeito")) a.DepoisDeMudar = Sistema.AvisaMudancas;
                }
                await P.Desfaz(a);
                P.Recarrega();
            };
            Grid.SetColumn(desfazer, 1);
            g.Children.Add(desfazer);
            return g;
        }

        static FrameworkElement Dica(string icone, string titulo, string texto)
        {
            var g = new Grid();
            g.Margin = new Thickness(0, 6, 0, 6);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var b = U.BlocoIcone(icone, "neutro", 32);
            b.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(b);
            var t = U.Pilha(U.Texto(titulo, "TxtCorpo"), U.Texto(texto, "TxtDescricao"));
            ((TextBlock)t.Children[0]).FontWeight = FontWeights.SemiBold;
            t.Margin = new Thickness(14, 0, 0, 0);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        async void DesfazerTudo()
        {
            int n = Backup.Todos().Count;
            bool reinicio = Backup.Todos().Any(o => o.PedeReinicio);
            string texto = "Volta " + U.Plural(n, "valor", "valores") + " ao que era antes do Sato_fps, do mais recente para o mais antigo." +
                           (reinicio ? " Alguns só voltam de vez depois de reiniciar o PC." : "");
            if (!await P.Pergunta("Desfazer todas as otimizações?", texto, "Desfazer tudo", "Cancelar", "perigo", Icones.Desfazer)) return;
            Resultado r;
            try { r = await P.Executa("Voltando tudo ao original...", () => Ajuste.DesfazerTudo(Catalogo.Busca)); }
            catch (Exception e) { r = Resultado.Falha(Sistema.Explica(e)); }
            P.Recarrega();
            await P.Pergunta(r.Ok ? "Pronto" : "Terminou com avisos", r.Mensagem, "Ok", null, "info", r.Ok ? Icones.Ok : Icones.Aviso);
        }

        async void CriarPonto()
        {
            string erro = await P.Executa("Criando o ponto de restauração. Pode levar até um minuto...",
                                          () => Sistema.CriaPontoRestauracao("Sato_fps: ponto manual"));
            if (erro == null)
            {
                Config.Atual.UltimoPonto = DateTime.Now.ToString("yyyy-MM-dd");
                Config.Salva();
                P.Avisa("Pedido feito ao Windows. Se já houver um ponto das últimas 24 horas, ele não cria outro.", "verde");
                P.Recarrega();
            }
            else P.Avisa("Ponto de restauração não criado: " + erro + ".", "ambar");
        }
    }
}

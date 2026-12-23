using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    // "Fecham 22 programas", com a lista que abre. Desmarcar um programa vale so para este jogo.
    public class ListaFecha : StackPanel
    {
        readonly TextBlock resumo = U.Texto("Vendo o que vai fechar...", "TxtCorpo"), nomes = U.Texto("", "TxtDescricao");
        readonly StackPanel itens = new StackPanel();
        readonly ScrollViewer rolagem = new ScrollViewer();
        readonly Button ver;
        bool aberta;
        List<Candidato> lista = new List<Candidato>();
        string chave;

        public ListaFecha()
        {
            resumo.FontWeight = FontWeights.SemiBold;
            resumo.VerticalAlignment = VerticalAlignment.Center;
            ver = U.Botao("Ver a lista", "BtnFantasma", null, () => Abre(!aberta));
            ver.MinHeight = 32; ver.Padding = new Thickness(10, 4, 10, 4);
            ver.Visibility = Visibility.Collapsed;
            var topo = new Grid();
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topo.Children.Add(resumo);
            Grid.SetColumn(ver, 1);
            topo.Children.Add(ver);
            Children.Add(topo);
            Children.Add(nomes);
            rolagem.MaxHeight = 220;
            rolagem.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            rolagem.Content = itens;
            rolagem.Visibility = Visibility.Collapsed;
            rolagem.Margin = new Thickness(0, 8, 0, 0);
            Children.Add(rolagem);
        }

        public void Abre(bool abrir)
        {
            aberta = abrir;
            rolagem.Visibility = abrir ? Visibility.Visible : Visibility.Collapsed;
            nomes.Visibility = abrir ? Visibility.Collapsed : Visibility.Visible;
            U.DefineConteudo(ver, abrir ? "Esconder a lista" : "Ver a lista", null);
            AutomationProperties.SetName(ver, abrir ? "Esconder a lista" : "Ver a lista");
        }

        // chaveDoJogo null: nenhum jogo escolhido, entao nao ha onde guardar a escolha
        public void Mostra(List<Candidato> l, string chaveDoJogo)
        {
            lista = l; chave = chaveDoJogo;
            Resume();
            itens.Children.Clear();
            if (chave != null) itens.Children.Add(U.M(U.Texto("Desmarque o que quiser manter aberto. Vale só para este jogo.", "TxtDescricao"), 0, 0, 0, 4));
            foreach (Candidato c in l.OrderByDescending(x => x.Fechar).ThenByDescending(x => x.MemoriaMB))
            {
                Candidato este = c;
                var cb = new CheckBox();
                cb.Style = U.Estilo("Marcar");
                cb.IsChecked = c.Fechar;
                cb.Margin = new Thickness(0, 4, 0, 4);
                string det = c.Nome + ".exe · " + c.MemoriaMB + " MB" + (c.SempreFecha ? " · fecha sempre" : c.Motivo == "voz" ? " · fica: voz" : "");
                var t = U.Pilha(U.Texto(c.Descricao, "TxtCorpo"), U.Texto(det, "TxtDescricao"));
                ((TextBlock)t.Children[1]).FontSize = 12;
                cb.Content = t;
                AutomationProperties.SetName(cb, "Fechar " + c.Descricao);
                cb.IsEnabled = chave != null && !c.SempreFecha && c.Motivo != "voz";
                cb.Click += (s, e) =>
                {
                    este.Fechar = cb.IsChecked == true;
                    Config.Atual.DefineManter(chave, este.Nome, !este.Fechar);
                    Config.Salva();
                    Resume();
                };
                itens.Children.Add(cb);
            }
            ver.Visibility = l.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        public void Diz(string texto) { resumo.Text = texto; nomes.Text = ""; }

        void Resume()
        {
            var f = lista.Where(c => c.Fechar).OrderByDescending(c => c.MemoriaMB).ToList();
            resumo.Text = f.Count == 0 ? "Nada para fechar agora"
                : (f.Count == 1 ? "Fecha 1 programa" : "Fecham " + f.Count + " programas") + ", uns " + Limpeza.Tamanho(f.Sum(c => c.MemoriaMB) << 20) + " de memória";
            nomes.Text = f.Count == 0 ? "" : string.Join(", ", f.Take(6).Select(c => c.Descricao)) + (f.Count > 6 ? " e mais " + (f.Count - 6) : "") + ".";
        }
    }
}

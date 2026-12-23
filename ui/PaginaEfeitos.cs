using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Sato_fps.Ui
{
    public class PaginaEfeitos : Pagina
    {
        public override string Id { get { return "efeitos"; } }
        public override string Nome { get { return "Efeitos visuais"; } }
        public override string Icone { get { return Icones.Efeitos; } }
        public override string Grupo { get { return "Otimizar"; } }

        static readonly string[] Opcoes = { "melhor", "equilibrado", "desempenho", "personalizado" };

        Dictionary<string, bool> atual, escolha;
        readonly Dictionary<string, RadioButton> perfis = new Dictionary<string, RadioButton>();
        readonly Dictionary<string, CheckBox> caixas = new Dictionary<string, CheckBox>();
        ContentControl seloAtual;
        Button aplicar, voltar;
        bool mexendo;

        public override FrameworkElement Monta()
        {
            perfis.Clear(); caixas.Clear();
            var raiz = new StackPanel();
            seloAtual = new ContentControl();
            seloAtual.Focusable = false;
            raiz.Children.Add(U.Cabecalho("Efeitos visuais",
                "Animações, sombras e transparência do Windows. Desligar deixa a área de trabalho mais leve; dentro do jogo a diferença é pequena.", seloAtual));

            var grade = new GradeResponsiva();
            grade.LarguraMinima = 180; grade.MaxColunas = 4;
            foreach (string p in Opcoes) grade.Children.Add(CartaoPerfil(p));
            raiz.Children.Add(grade);

            raiz.Children.Add(U.Secao("Itens", "Os mesmos das Opções de desempenho do Windows, mais transparência. Mudar um item vira Personalizado."));
            var itens = new GradeResponsiva();
            itens.LarguraMinima = 270; itens.MaxColunas = 3; itens.Espaco = 6;
            foreach (Efeito e in Efeitos.Lista)
            {
                var cb = new CheckBox();
                cb.Style = U.Estilo("Interruptor");
                cb.Content = U.Texto(e.Nome, "TxtCorpo");
                cb.IsEnabled = false;
                AutomationProperties.SetName(cb, e.Nome);
                string id = e.Id;
                cb.Click += (s, a) => MudaItem(id, cb.IsChecked == true);
                caixas[id] = cb;
                itens.Children.Add(cb);
            }
            raiz.Children.Add(U.Cartao(itens));

            aplicar = U.Botao("Aplicar efeitos", "BtnPrimario", null, Aplicar);
            voltar = U.Botao("Voltar ao original", "BtnSecundario", Icones.Desfazer, Voltar);
            voltar.Margin = new Thickness(12, 0, 0, 0);
            aplicar.IsEnabled = voltar.IsEnabled = false;
            if (P.SoLeitura) aplicar.ToolTip = voltar.ToolTip = "Abra o Sato_fps como administrador para mudar.";
            var nota = U.Texto("Muda na hora, sem reiniciar.", "TxtDescricao");
            nota.VerticalAlignment = VerticalAlignment.Center; nota.Margin = new Thickness(16, 0, 0, 0);
            raiz.Children.Add(U.M(U.Linha(aplicar, voltar, nota), 0, 20, 0, 0));
            Pronta = Carrega();
            return raiz;
        }

        FrameworkElement CartaoPerfil(string p)
        {
            string icone, desc;
            switch (p)
            {
                case "melhor": icone = Icones.Efeitos; desc = "Todas as animações, sombras e transparências ligadas."; break;
                case "equilibrado": icone = Icones.Equalizador; desc = "Fontes suaves, miniaturas e sombras. Sem animações."; break;
                case "desempenho": icone = Icones.Raio; desc = "Só fontes suaves e miniaturas. O mais leve."; break;
                default: icone = Icones.Ajustes; desc = "Você escolhe item por item, logo abaixo."; break;
            }
            var rb = new RadioButton();
            rb.Style = U.Estilo("CartaoOpcao");
            rb.GroupName = "perfil-efeitos";
            rb.IsEnabled = false;
            var conteudo = U.Pilha(U.BlocoIcone(icone, "violeta", 40), U.M(U.Texto(Efeitos.NomePerfil(p), "TxtCartaoTitulo"), 0, 14, 0, 0),
                                   U.M(U.Texto(desc, "TxtDescricao"), 0, 4, 0, 0));
            rb.Content = conteudo;
            AutomationProperties.SetName(rb, Efeitos.NomePerfil(p));
            AutomationProperties.SetHelpText(rb, desc);
            rb.Checked += (s, e) => EscolhePerfil(p);
            perfis[p] = rb;
            return rb;
        }

        async Task Carrega()
        {
            atual = await Task.Run(() => Efeitos.Atual());
            escolha = new Dictionary<string, bool>(atual);
            foreach (RadioButton rb in perfis.Values) rb.IsEnabled = true;
            foreach (CheckBox cb in caixas.Values) cb.IsEnabled = true;
            Mostra();
        }

        bool Diferente() { return escolha.Any(kv => !atual.ContainsKey(kv.Key) || atual[kv.Key] != kv.Value); }

        void Mostra()
        {
            mexendo = true;
            perfis[Efeitos.PerfilDe(escolha)].IsChecked = true;
            foreach (var kv in caixas) kv.Value.IsChecked = escolha.ContainsKey(kv.Key) && escolha[kv.Key];
            mexendo = false;
            seloAtual.Content = U.Selo("Atual no Windows: " + Efeitos.NomePerfil(Efeitos.PerfilDe(atual)), "violeta", Icones.Monitor);
            AtualizaBotoes();
        }

        void AtualizaBotoes()
        {
            aplicar.IsEnabled = !P.SoLeitura && Diferente();
            voltar.IsEnabled = !P.SoLeitura && Backup.Tem(Efeitos.IdAjuste);
        }

        void EscolhePerfil(string p)
        {
            if (mexendo || escolha == null) return;
            if (p != "personalizado") { escolha = Efeitos.Perfil(p); Mostra(); }
            AtualizaBotoes();
        }

        void MudaItem(string id, bool ligado)
        {
            if (mexendo || escolha == null) return;
            escolha[id] = ligado;
            mexendo = true;
            perfis[Efeitos.PerfilDe(escolha)].IsChecked = true;
            mexendo = false;
            AtualizaBotoes();
        }

        async void Aplicar()
        {
            var alvo = new Dictionary<string, bool>(escolha);
            await P.GarantePonto();
            Resultado r;
            try { r = await P.Executa("Aplicando os efeitos...", () => Efeitos.Ajuste(alvo).Aplicar()); }
            catch (Exception e) { r = Resultado.Falha(Sistema.Explica(e)); }
            P.Mostra(r);
            await Carrega();
        }

        async void Voltar()
        {
            await P.Desfaz(Efeitos.AjusteAtual());
            await Carrega();
        }
    }
}

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sato_fps.Ui
{
    public class PaginaAjuda : Pagina
    {
        public override string Id { get { return "ajuda"; } }
        public override string Nome { get { return "Ajuda"; } }
        public override string Icone { get { return Icones.Ajuda; } }

        public override FrameworkElement Monta()
        {
            var raiz = new StackPanel();
            raiz.Children.Add(U.Cabecalho("Ajuda", "O que cada selo quer dizer, o que o Sato_fps não faz e como desfazer tudo.", null));

            // selos
            var grade = new GradeResponsiva();
            grade.LarguraMinima = 360; grade.MaxColunas = 2;
            var efeito = new StackPanel();
            efeito.Children.Add(U.M(U.Texto("O que o ajuste faz", "TxtCartaoTitulo"), 0, 0, 0, 12));
            efeito.Children.Add(Legenda(U.SeloEfeito("Mais FPS"), "Pode subir o FPS médio ou o 1% low."));
            efeito.Children.Add(Legenda(U.SeloEfeito("Menos atraso"), "Diminui o tempo entre o clique e a imagem."));
            efeito.Children.Add(Legenda(U.SeloEfeito("Menos coisa rodando"), "Menos programa e serviço gastando processador, disco e internet."));
            efeito.Children.Add(Legenda(U.SeloEfeito("Estabilidade"), "Evita travadas, telas pretas e problemas ao ligar."));
            efeito.Children.Add(Legenda(U.SeloEfeito("Privacidade"), "Manda menos dados para a Microsoft."));
            efeito.Children.Add(Legenda(U.SeloEfeito("Sem interrupção"), "Uma janela do Windows a menos para abrir por cima do jogo."));
            efeito.Children.Add(Legenda(U.SeloEfeito("Só visual"), "Muda a sensação no Windows, não o jogo."));
            grade.Children.Add(U.Cartao(efeito));

            var prova = new StackPanel();
            prova.Children.Add(U.M(U.Texto("Quanto dá para confiar", "TxtCartaoTitulo"), 0, 0, 0, 12));
            prova.Children.Add(Legenda(U.SeloProva("Comprovado"), "Medido em testes sérios ou documentado pela Microsoft, AMD, NVIDIA ou Valve."));
            prova.Children.Add(Legenda(U.SeloProva("Efeito pequeno"), "Ajuda, mas pouco. Não espere milagre."));
            prova.Children.Add(Legenda(U.SeloProva("Sem efeito comprovado"), "Popular na internet, sem medição que mostre ganho. Está aqui para quem quiser testar."));
            prova.Children.Add(Legenda(U.SeloProva("Pode piorar"), "Em alguns PCs fica pior. Meça antes e depois."));
            prova.Children.Add(U.M(U.Texto("Situação do ajuste", "TxtCartaoTitulo"), 0, 16, 0, 12));
            prova.Children.Add(Legenda(U.Selo("Ativo", "verde", Icones.Ok), "O Sato_fps aplicou e guardou o valor de antes."));
            prova.Children.Add(Legenda(U.Selo("Já estava assim", "verde", Icones.Ok), "O Windows já estava desse jeito. Nada a fazer."));
            prova.Children.Add(Legenda(U.Selo("Não se aplica", "neutro", null), "Não serve para este PC (o motivo aparece no cartão)."));
            prova.Children.Add(Legenda(U.Selo("Reinicie o PC", "ambar", Icones.Restaurar), "Mudou, mas só vale depois de reiniciar."));
            grade.Children.Add(U.Cartao(prova));
            raiz.Children.Add(grade);

            // o que fica de fora
            raiz.Children.Add(U.Secao("O que o Sato_fps não faz, e por quê", "Coisas comuns em outros otimizadores que aqui ficam de fora de propósito."));
            var fora = new GradeResponsiva();
            fora.LarguraMinima = 300; fora.MaxColunas = 3; fora.Espaco = 12;
            fora.Children.Add(Fora("Integridade da memória, TPM e Secure Boot", "O FACEIT e o Vanguard exigem. Desligar tira você das partidas."));
            fora.Children.Add(Fora("Defender, Firewall, SmartScreen e UAC", "Deixam o PC aberto a vírus. O ganho de FPS é zero."));
            fora.Children.Add(Fora("Mitigações Spectre e Meltdown", "Desligar é uma falha séria de segurança."));
            fora.Children.Add(Fora("Windows Update desligado de vez", "O modo jogo já pausa durante a partida. Desligado de vez, o PC fica sem correções."));
            fora.Children.Add(Fora("HPET e useplatformclock", "Em PCs atuais piora o desempenho."));
            fora.Children.Add(Fora("Limpar a pasta Prefetch", "O Windows usa para abrir programas mais rápido. Limpar deixa tudo mais lento por uns dias."));
            fora.Children.Add(Fora("Remover apps do sistema", "Difícil de desfazer e pode quebrar o Windows Update."));
            fora.Children.Add(Fora("Desligar a memória virtual", "Jogos podem fechar por falta de memória."));
            fora.Children.Add(Fora("Apagar o Visualizador de Eventos", "É a pista quando o PC trava ou reinicia sozinho."));
            fora.Children.Add(Fora("Driver NVMe nativo", "A Microsoft bloqueou o jeito de ativar no Windows 11. Pode fazer o PC não ligar mais, e não achamos teste em jogos."));
            fora.Children.Add(Fora("Abrir com o Windows", "O Sato_fps só roda quando você abre. No modo jogo fica um vigia escondido até o jogo fechar."));
            raiz.Children.Add(fora);

            // desfazer e arquivos
            raiz.Children.Add(U.Secao("Desfazer e arquivos", null));
            var pasta = Dados.Pasta ?? "";
            var pilha = new StackPanel();
            pilha.Children.Add(Passo("1", "Pelo app", "Cada cartão tem Desfazer. Em Restaurar dá para desfazer tudo de uma vez."));
            pilha.Children.Add(Passo("2", "Sem abrir a janela", "Num Prompt de Comando como administrador (até no Modo de Segurança): Sato_fps.exe --desfazer-tudo"));
            pilha.Children.Add(Passo("3", "Pelo Windows", "Restaurar o ponto criado antes da primeira mudança do dia, em Restaurar > Abrir a Restauração do Sistema."));
            pilha.Children.Add(U.Divisor(12, 16));
            var arquivos = U.Texto("Os valores de antes ficam em " + pasta + "\\originais.json. Também ficam lá o registro do que foi feito (acoes.log), as escolhas (config.json) e as medições de FPS (medicoes-fps.csv).", "TxtDescricao");
            pilha.Children.Add(arquivos);
            var abrir = U.Botao("Abrir a pasta", "BtnSecundario", Icones.Pasta, () => Principal.Abre(pasta));
            abrir.HorizontalAlignment = HorizontalAlignment.Left;
            abrir.Margin = new Thickness(0, 12, 0, 0);
            abrir.IsEnabled = System.IO.Directory.Exists(pasta);
            pilha.Children.Add(abrir);
            raiz.Children.Add(U.Cartao(pilha));

            raiz.Children.Add(U.Secao("Atualizações", null));
            raiz.Children.Add(AtualizacaoUi.Cartao(P));

            // relatorio para amigos mandarem
            raiz.Children.Add(U.Secao("Relatório do PC", "Para mandar para quem te passou o Sato_fps quando algo não funcionar."));
            var rel = new StackPanel();
            rel.Children.Add(U.Texto("Salva num arquivo de texto o hardware, o Windows, o estado de cada ajuste e as últimas ações do app. Não tem senha, conta da Steam nem o nome do seu usuário do Windows.", "TxtDescricao"));
            var salvar = U.Botao("Salvar relatório", "BtnPrimario", Icones.Salvar, SalvaRelatorio);
            salvar.HorizontalAlignment = HorizontalAlignment.Left;
            salvar.Margin = new Thickness(0, 12, 0, 0);
            rel.Children.Add(salvar);
            var cartaoRel = U.Cartao(rel);
            raiz.Children.Add(cartaoRel);

            var rodape = U.Texto("Sato_fps " + Versao.Texto + " · não envia nada do seu PC · " + Sistema.Versao(), "TxtLegenda");
            rodape.Margin = new Thickness(0, 24, 0, 0);
            raiz.Children.Add(rodape);
            return raiz;
        }

        async void SalvaRelatorio()
        {
            var d = new Microsoft.Win32.SaveFileDialog();
            d.Title = "Salvar relatório do PC";
            d.FileName = "Sato_fps-relatorio-" + DateTime.Now.ToString("yyyy-MM-dd") + ".txt";
            d.Filter = "Texto (*.txt)|*.txt";
            d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (d.ShowDialog(P.Janela) != true) return;
            string arquivo = d.FileName;
            try
            {
                string texto = await P.Executa("Montando o relatório...", () => Programa.Relatorio());
                System.IO.File.WriteAllText(arquivo, texto, new System.Text.UTF8Encoding(true));
                P.Avisa("Relatório salvo em " + System.IO.Path.GetFileName(arquivo) + ".", "verde");
                Principal.Abre(System.IO.Path.GetDirectoryName(arquivo));
            }
            catch (Exception e) { P.Mostra(Resultado.Falha("Não deu para salvar o relatório: " + Sistema.Explica(e))); }
        }

        static FrameworkElement Legenda(Border selo, string texto)
        {
            var g = new Grid();
            g.Margin = new Thickness(0, 0, 0, 10);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            selo.Margin = new Thickness(0);
            selo.HorizontalAlignment = HorizontalAlignment.Left;
            selo.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(selo);
            var t = U.Texto(texto, "TxtDescricao");
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        static FrameworkElement Fora(string titulo, string texto)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var ico = U.Icone("\uE711", 12, U.Cor("SeloRosa"));
            ico.VerticalAlignment = VerticalAlignment.Top; ico.Margin = new Thickness(0, 4, 12, 0);
            g.Children.Add(ico);
            var t = U.Pilha(U.Texto(titulo, "TxtCorpo"), U.M(U.Texto(texto, "TxtDescricao"), 0, 2, 0, 0));
            ((TextBlock)t.Children[0]).FontWeight = FontWeights.SemiBold;
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            var c = U.Cartao(g);
            c.Padding = new Thickness(16, 14, 16, 14);
            return c;
        }

        static FrameworkElement Passo(string n, string titulo, string texto)
        {
            var g = new Grid();
            g.Margin = new Thickness(0, 0, 0, 12);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bola = new Border();
            bola.Width = 28; bola.Height = 28; bola.CornerRadius = new CornerRadius(14);
            bola.Background = U.Fundo("violeta");
            var num = U.Texto(n, "TxtCorpo");
            num.FontWeight = FontWeights.SemiBold; num.Foreground = U.Frente("violeta");
            num.HorizontalAlignment = HorizontalAlignment.Center; num.VerticalAlignment = VerticalAlignment.Center;
            bola.Child = num;
            bola.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(bola);
            var t = U.Pilha(U.Texto(titulo, "TxtCorpo"), U.Texto(texto, "TxtDescricao"));
            ((TextBlock)t.Children[0]).FontWeight = FontWeights.SemiBold;
            t.Margin = new Thickness(14, 2, 0, 0);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }
    }
}

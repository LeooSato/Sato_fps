using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Sato_fps
{
    public static partial class Testes
    {
        // ---- medicoes de mentira com ruido parecido com o de jogos ----
        class RuidoLab
        {
            public double Media, Low;               // variacao entre medicoes da mesma sessao (desvio padrao)
            public double SessaoMedia, SessaoLow;   // o que muda ao reabrir o jogo ou reiniciar
            public double Azar;                     // chance de uma medicao sair bem pior (travada, mapa carregando)
            public double Frio;                     // quanto a primeira medicao do lado sai mais lenta
            public double Deriva;                   // quanto o FPS anda sozinho do comeco ao fim do teste
            public double Travadas = 4;             // travadinhas por minuto

            public static readonly RuidoLab Fixa = new RuidoLab { Media = .008, Low = .02, SessaoMedia = .003, SessaoLow = .008, Azar = .03, Travadas = 2 };
            public static readonly RuidoLab Treino = new RuidoLab { Media = .015, Low = .03, SessaoMedia = .005, SessaoLow = .01, Azar = .08 };
            public static readonly RuidoLab Reabrindo = new RuidoLab { Media = .01, Low = .025, SessaoMedia = .007, SessaoLow = .015, Azar = .05 };
            public static readonly RuidoLab Frio1 = new RuidoLab { Media = .015, Low = .03, SessaoMedia = .005, SessaoLow = .01, Azar = .08, Frio = .03 };
            public static readonly RuidoLab Esquentando = new RuidoLab { Media = .015, Low = .03, SessaoMedia = .005, SessaoLow = .01, Azar = .08, Deriva = -.02 };
            public static readonly RuidoLab Partida = new RuidoLab { Media = .04, Low = .07, SessaoMedia = .01, SessaoLow = .02, Azar = .10, Travadas = 10 };
        }

        static double Normal(Random r) { return Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble()); }

        static int Acaso(Random r, double media)
        {
            if (media > 100) return (int)Math.Max(0, Math.Round(media + Math.Sqrt(media) * Normal(r)));
            double limite = Math.Exp(-media), p = 1; int k = 0;
            do { k++; p *= r.NextDouble(); } while (p > limite);
            return k - 1;
        }

        static List<MedidaLab> LadoLab(Random r, RuidoLab n, int quantas, bool segundo, double ganho, double ganhoLow, double travadas)
        {
            double sm = n.SessaoMedia * Normal(r), sl = n.SessaoLow * Normal(r);
            var l = new List<MedidaLab>();
            for (int i = 0; i < quantas; i++)
            {
                double comum = Normal(r), anda = n.Deriva * ((segundo ? quantas : 0) + i) / (2.0 * quantas - 1);
                double m = sm + n.Media * (0.6 * comum + 0.8 * Normal(r)) + anda, w = n.Low * (0.6 * comum + 0.8 * Normal(r));
                double p = 1.2 * w + 0.8 * n.Low * Normal(r) + sl + 2 * anda;
                w += sl + 2 * anda;
                if (i == 0 && !segundo) { m -= n.Frio; w -= 2.5 * n.Frio; p -= 3 * n.Frio; }
                if (r.NextDouble() < n.Azar) { double x = Math.Abs(Normal(r)); m -= .03 * x; w -= .12 * x; p -= .25 * x; }
                var d = new MedidaLab();
                d.Media = 300 * Math.Exp(m + ganho); d.Low1 = 150 * Math.Exp(w + ganhoLow); d.Pior1 = 110 * Math.Exp(p + ganhoLow);
                d.Engasgos = Acaso(r, n.Travadas * travadas * Math.Exp(.4 * Normal(r))); d.Segundos = 60;
                l.Add(d);
            }
            return l;
        }

        // % dos testes que deram cada veredito
        static Dictionary<Veredito, double> TaxasLab(RuidoLab n, int quantas, double ganho, double ganhoLow, double travadas, int testes)
        {
            var c = new Dictionary<Veredito, double>();
            foreach (Veredito v in Enum.GetValues(typeof(Veredito))) c[v] = 0;
            var r = new Random(20261223);
            for (int i = 0; i < testes; i++)
                c[Laboratorio.Julga(LadoLab(r, n, quantas, false, 0, 0, 1), LadoLab(r, n, quantas, true, ganho, ganhoLow, travadas), false).Veredito] += 100.0 / testes;
            return c;
        }

        static MedidaLab Med(double media, double low, double pior, int engasgos)
        {
            var m = new MedidaLab();
            m.Media = media; m.Low1 = low; m.Pior1 = pior; m.Engasgos = engasgos; m.Segundos = 60; m.Quando = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
            return m;
        }

        static List<MedidaLab> Meds(double[] media, double[] low, int engasgos) { return media.Select((x, i) => Med(x, low[i], low[i] * 0.75, engasgos)).ToList(); }

        [Teste("laboratorio: veredito com numeros conhecidos")]
        static void TesteVeredito()
        {
            var antes = Meds(new[] { 300.0, 303, 298 }, new[] { 150.0, 153, 148 }, 3);
            Analise a = Laboratorio.Julga(antes, antes.ToList(), false);
            Confere(a.Veredito == Veredito.Igual && a.Media.NoMaximo < 0.05, "dados iguais: Igual (" + a.Veredito + ", no maximo " + a.Media.NoMaximo.ToString("P1") + ")");
            var travado = Meds(new[] { 300.0, 300, 300 }, new[] { 150.0, 150, 150 }, 0);
            a = Laboratorio.Julga(travado, Meds(new[] { 304.0, 304, 304 }, new[] { 152.0, 152, 152 }, 0), false);
            Confere(a.Veredito != Veredito.Melhorou, "medicoes identicas por sorte: +1,3% nao vira melhora (" + a.Veredito + ")");
            a = Laboratorio.Julga(antes, Meds(new[] { 330.0, 327, 333 }, new[] { 165.0, 163, 168 }, 3), false);
            Confere(a.Veredito == Veredito.Melhorou && Math.Abs(a.Media.Dif - 0.10) < 0.001, "+10%: Melhorou (" + a.Media.Dif.ToString("P1") + ")");
            a = Laboratorio.Julga(Meds(new[] { 330.0, 327, 333 }, new[] { 165.0, 163, 168 }, 3), antes, false);
            Confere(a.Veredito == Veredito.Piorou && a.Media.Dif < 0, "-9%: Piorou");
            a = Laboratorio.Julga(antes, Meds(new[] { 300.0, 302, 299 }, new[] { 172.0, 170, 175 }, 3), false);
            Confere(a.Veredito == Veredito.Melhorou && a.Motivo == "low", "so o 1% low subiu 15%: Melhorou pelo 1% low (" + a.Veredito + ")");

            a = Laboratorio.Julga(antes, Meds(new[] { 330.0, 327, 333 }, new[] { 151.0, 150, 152 }, 30), false);
            Confere(a.Veredito == Veredito.Inconclusivo && a.Motivo == "misto", "media sobe e as travadinhas aumentam: nao e melhora (" + a.Veredito + ")");
            a = Laboratorio.Julga(antes, Meds(new[] { 330.0, 327, 333 }, new[] { 130.0, 129, 132 }, 3), false);
            Confere(a.Veredito == Veredito.Inconclusivo && a.Motivo == "misto", "media sobe e o 1% low cai: nao e melhora");
            var pior = Meds(new[] { 330.0, 327, 333 }, new[] { 151.0, 150, 152 }, 3); foreach (MedidaLab m in pior) m.Pior1 = 60;
            a = Laboratorio.Julga(antes, pior, false);
            Confere(a.Veredito != Veredito.Melhorou, "media sobe e o 1% pior despenca: nao e melhora");

            a = Laboratorio.Julga(Meds(new[] { 200.0, 300, 250 }, new[] { 80.0, 150, 110 }, 3), Meds(new[] { 280.0, 210, 330 }, new[] { 120.0, 90, 160 }, 3), false);
            Confere(a.Veredito == Veredito.Inconclusivo && a.Motivo == "variacao", "variacao enorme: Inconclusivo (" + a.Motivo + ")");
            // sobe sozinho desde a primeira medicao: 300, 306, 312 | 318, 324, 330
            a = Laboratorio.Julga(Meds(new[] { 300.0, 306, 312 }, new[] { 150.0, 150, 150 }, 3), Meds(new[] { 324.0, 330, 336 }, new[] { 150.0, 150, 150 }, 3), false);
            Confere(a.Veredito == Veredito.Inconclusivo && a.Motivo == "tendencia", "FPS que ja vinha subindo: o ajuste nao leva o credito (" + a.Veredito + ", " + a.Motivo + ")");

            Confere(Laboratorio.Julga(antes.Take(2).ToList(), antes, false).Veredito == Veredito.Faltam && Laboratorio.Julga(antes, antes.Take(2).ToList(), false).Veredito == Veredito.Faltam &&
                    Laboratorio.Julga(new List<MedidaLab>(), new List<MedidaLab>(), false).Veredito == Veredito.Faltam, "menos de 3 de um lado: sem veredito");
            foreach (Analise x in new[] { a, Laboratorio.Julga(antes, antes, false), Laboratorio.Julga(antes, Meds(new[] { 330.0, 327, 333 }, new[] { 165.0, 163, 168 }, 3), false) })
                Confere(Laboratorio.Explica(x).Length > 40 && !Laboratorio.Explica(x).Contains("NaN"), "explicacao: " + Laboratorio.Explica(x));
            Confere(Laboratorio.Porcento(0.0312) == "3,1%" && Laboratorio.ComSinal(-0.2) == "-20%" && Laboratorio.ComSinal(0) == "0,0%", "porcentagem em portugues");
        }

        [Teste("laboratorio: taxas de acerto em testes simulados")]
        static void TesteTaxas()
        {
            const int testes = 4000;
            var semDiferenca = new Dictionary<string, RuidoLab> { { "cena fixa", RuidoLab.Fixa }, { "treino", RuidoLab.Treino }, { "reabrindo o jogo", RuidoLab.Reabrindo },
                { "primeira medicao fria", RuidoLab.Frio1 }, { "FPS caindo 2% sozinho", RuidoLab.Esquentando }, { "partida de verdade", RuidoLab.Partida } };
            foreach (var kv in semDiferenca)
                foreach (int n in new[] { 3, 5 })
                {
                    var t = TaxasLab(kv.Value, n, 0, 0, 1, testes);
                    double errou = t[Veredito.Melhorou] + t[Veredito.Piorou];
                    Confere(errou < 5, "sem diferenca, " + kv.Key + ", " + n + " de cada lado: errou " + errou.ToString("0.0") + "% (tem que ser menos de 5%)");
                }
            Confere(TaxasLab(RuidoLab.Fixa, 5, 0, 0, 1, testes)[Veredito.Igual] > 85, "cena fixa sem diferenca: quase sempre Igual");
            Confere(TaxasLab(RuidoLab.Fixa, 5, .05, .05, 1, testes)[Veredito.Melhorou] > 85, "cena fixa, +5%: acha quase sempre");
            Confere(TaxasLab(RuidoLab.Treino, 5, .10, .10, 1, testes)[Veredito.Melhorou] > 90, "treino, +10%: acha quase sempre");
            Confere(TaxasLab(RuidoLab.Fixa, 5, .05, .05, 1, testes)[Veredito.Igual] < 5, "+5% quase nunca vira Igual");
            Confere(TaxasLab(RuidoLab.Treino, 5, .05, 0, 4, testes)[Veredito.Melhorou] < 5, "+5% de media com 4 vezes mais travadinhas quase nunca vira melhora");
            Confere(TaxasLab(RuidoLab.Treino, 5, .05, -.10, 1, testes)[Veredito.Melhorou] < 5, "+5% de media com 1% low 10% pior quase nunca vira melhora");
        }

        [Teste("laboratorio: gravar, reiniciar e continuar")]
        static void TesteExperimento()
        {
            string arq = Dados.Arquivo("laboratorio.json");
            if (File.Exists(arq)) File.Delete(arq);
            Confere(Laboratorio.Le().Atual == null && Laboratorio.Le().Historico.Count == 0 && Laboratorio.UltimoDe("hags") == null, "sem arquivo: nada em andamento");
            Laboratorio.Novo("hags", "Agendamento de GPU (HAGS)", true, false, 9);
            Experimento e = Laboratorio.Le().Atual;
            Confere(e != null && e.PorLado == 5 && e.Passo == "antes" && !e.ComAjuste, "no maximo 5 de cada lado; o primeiro lado e sem o ajuste");
            Laboratorio.Novo("hags", "Agendamento de GPU (HAGS)", true, false, 3);
            for (int i = 0; i < 3; i++) Laboratorio.Guarda(Med(300 + i, 150 + i, 110, 3), "cs2", "Counter-Strike 2");
            e = Laboratorio.Le().Atual;
            Confere(e.Passo == "mudar" && e.Antes.Count == 3 && e.Processo == "cs2" && e.Jogo == "Counter-Strike 2" && Math.Abs(e.Antes[2].Media - 302) < 1e-9, "3 medicoes: hora de aplicar");
            Laboratorio.Guarda(Med(999, 999, 999, 0), "cs2", "x");
            Confere(Laboratorio.Le().Atual.Antes.Count == 3 && Laboratorio.Le().Atual.Depois.Count == 0, "fora da hora de medir nao guarda nada");
            Laboratorio.DescartaUltima();
            Confere(Laboratorio.Le().Atual.Passo == "antes" && Laboratorio.Le().Atual.Antes.Count == 2, "descartar a ultima volta a medir o primeiro lado");
            Laboratorio.Guarda(Med(302, 152, 110, 3), "cs2", "Counter-Strike 2");
            Laboratorio.Mudou();
            e = Laboratorio.Le().Atual;
            Confere(e.Passo == "depois" && e.ComAjuste && e.FaltaReiniciar(DateTime.Now.AddHours(-5)), "aplicou: falta reiniciar o PC");
            Confere(!e.FaltaReiniciar(DateTime.Now.AddMinutes(1)), "o PC reiniciou depois: pode medir");
            string texto = File.ReadAllText(arq);
            Confere(!texto.Contains("LadoAgora") && !texto.Contains("EhHard"), "o arquivo guarda so os dados, sem repetir as medicoes");
            Backup.Carrega();       // como se o app tivesse aberto de novo: tudo vem do arquivo
            for (int i = 0; i < 3; i++) Laboratorio.Guarda(Med(330 + i, 165 + i, 121, 3), "cs2", "Counter-Strike 2");
            ArquivoLab a = Laboratorio.Le();
            Confere(a.Atual == null && a.Historico.Count == 1 && a.Historico[0].Passo == "fim" && !a.Historico[0].Visto, "terminou: foi para o historico");
            Confere(Laboratorio.Julga(a.Historico[0]).Veredito == Veredito.Melhorou && Laboratorio.UltimoDe("hags") != null && Laboratorio.UltimoDe("nagle") == null, "o cartao acha o resultado do ajuste");
            Laboratorio.MarcaVisto();
            Confere(Laboratorio.Le().Historico[0].Visto, "resultado visto");

            // ao contrario: mede com o ajuste, desfaz e mede sem
            Laboratorio.Novo("plano-maximo", "Desempenho Máximo", false, true, 3);
            Confere(Laboratorio.Le().Atual.ComAjuste, "ao contrario: o primeiro lado e com o ajuste");
            for (int i = 0; i < 3; i++) Laboratorio.Guarda(Med(330 + i, 165 + i, 121, 3), "cs2", "Counter-Strike 2");
            Laboratorio.Mudou();
            Confere(!Laboratorio.Le().Atual.ComAjuste && !Laboratorio.Le().Atual.FaltaReiniciar(DateTime.Now.AddHours(-5)), "ao contrario: o segundo lado e sem, e nao pede reinicio");
            for (int i = 0; i < 3; i++) Laboratorio.Guarda(Med(300 + i, 150 + i, 110, 3), "cs2", "Counter-Strike 2");
            e = Laboratorio.UltimoDe("plano-maximo");
            Confere(e != null && Laboratorio.Julga(e).Veredito == Veredito.Melhorou && Laboratorio.Julga(e).Media.Com > 320, "ao contrario: o veredito continua sendo sobre o ajuste ligado");

            Laboratorio.Novo("sysmain", "SysMain", false, false, 3);
            Laboratorio.Cancela();
            Confere(Laboratorio.Le().Atual == null && Laboratorio.Le().Historico.Count == 2, "cancelar nao entra no historico");
        }

        [Teste("laboratorio: a conta dos 60 segundos")]
        static void TesteCronometro()
        {
            Func<int, bool> parece = ritmo => ritmo >= 30;
            // tiques de meio segundo a 200 FPS. Devolve os avisos na ordem em que sairam
            Func<Laboratorio.Cronometro, int, bool, int, string> roda = (c, tiques, frente, quadros) =>
            {
                for (int i = 0; i < tiques; i++) { string r = c.Tique(0.5, frente, quadros, parece); if (r != null) return r + "@" + (i + 1); }
                return "nada";
            };
            var a = new Laboratorio.Cronometro();
            Confere(roda(a, 20, true, 100) == "comecou@2", "ve o jogo e comeca em 1 segundo");
            Confere(roda(a, 119, true, 100) == "nada" && roda(a, 5, true, 100) == "terminou@1", "termina com 60 segundos na frente");
            a = new Laboratorio.Cronometro(); roda(a, 20, true, 100);
            Confere(roda(a, 60, true, 100) == "nada" && roda(a, 20, false, 0) == "nada" && Math.Abs(a.Medidos - 30) < 1e-9, "alt-tab curto nao conta tempo");
            Confere(roda(a, 5, false, 0) == "fora@1", "mais de 10 segundos fora: nao vale");
            a = new Laboratorio.Cronometro();
            Confere(roda(a, 40, true, 0) == "sem-quadros@14", "programa sem quadros: desiste em 7 segundos");
            a = new Laboratorio.Cronometro();
            Confere(roda(a, 4, false, 100) == "nada" && !a.Contando, "jogo fora da frente: nao comeca");
        }

        [Teste("laboratorio: arquivo estragado e o que da para testar")]
        static void TesteLabEstragado()
        {
            string arq = Dados.Arquivo("laboratorio.json");
            File.WriteAllText(arq, "{ \"Atual\": { \"Ajuste\": \"ha");
            Confere(Laboratorio.Le().Atual == null, "arquivo cortado no meio: comeca do zero");
            Laboratorio.Le();
            Confere(Directory.GetFiles(Dados.Pasta, "laboratorio.json.estragado-*").Length == 1, "guarda uma copia so do arquivo estragado");
            File.WriteAllText(arq, "{ \"Atual\": { \"Ajuste\": \"hags\", \"Passo\": \"voando\" }, \"Historico\": null }");
            Confere(Laboratorio.Le().Atual == null && Laboratorio.Le().Historico.Count == 0, "passo que nao existe: ignora");
            File.WriteAllText(arq, "{ \"Atual\": { \"Ajuste\": \"hags\", \"Passo\": \"antes\", \"PorLado\": 0, \"Antes\": [ null, { \"Media\": 0 }, { \"Media\": 200, \"Low1\": 100, \"Pior1\": 80, \"Segundos\": 60 } ] }, \"Historico\": [ null ] }");
            Experimento e = Laboratorio.Le().Atual;
            Confere(e != null && e.Antes.Count == 1 && e.Depois.Count == 0 && e.PorLado == 3 && e.Titulo == "hags", "medicao vazia ou impossivel sai da conta");
            File.Delete(arq);

            var s = new Situacao(); s.Estado = Estado.Disponivel;
            Confere(Laboratorio.NaoTesta(s) == null, "ajuste desligado: da para testar");
            s.Estado = Estado.Ativo;
            Confere(Laboratorio.NaoTesta(s) == null, "ajuste aplicado pelo app: da para testar ao contrario");
            s.Reiniciar = true;
            Confere(Laboratorio.NaoTesta(s) != null, "esperando reiniciar: nao mede ainda");
            s.Reiniciar = false; s.Estado = Estado.JaEstava;
            Confere(Laboratorio.NaoTesta(s) != null, "ja estava assim antes do app: nao da para desligar");
            Ajuste a = Catalogo.Busca("modo-jogo");
            a.Aplicar();
            Confere(Laboratorio.Ligado(a), "confere se o ajuste esta mesmo ligado antes de medir");
            a.Desfazer();

            Confere(Laboratorio.MexeNoJogo(a) && Laboratorio.MexeNoJogo(Catalogo.Busca("mpo")), "na lista: o que promete FPS e o que pode piorar");
            Confere(Sistema.EhDoApp("sato_fps") && Sistema.EhDoApp(Sistema.MeuNome) && !Sistema.EhDoApp("cs2") && !Sistema.EhDoApp(null), "reconhece o proprio app mesmo com o .exe renomeado");
            Confere(ModoJogo.Bate(Sistema.MeuNome, new[] { "Sato_fps", Sistema.MeuNome }) && MedidorFps.NaoEJogo(Sistema.MeuNome), "com outro nome ele tambem nao e jogo nem fecha a si mesmo");
            Confere(!Laboratorio.MexeNoJogo(Catalogo.Busca("teclas-aderencia")), "fora da lista: o que nao muda o FPS");

            byte[] onda = Laboratorio.Onda("comecou", 0.35);
            Confere(BitConverter.ToInt32(onda, 4) == onda.Length - 8 && BitConverter.ToInt32(onda, 40) == onda.Length - 44 && onda.Length > 5000, "bipe: WAV com os tamanhos certos");
            Confere(Laboratorio.Onda("recusou", 0.35).Length > onda.Length && !Laboratorio.Onda("terminou", 0.35).SequenceEqual(onda), "cada bipe e diferente");
        }
    }
}

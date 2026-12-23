using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sato_fps
{
    public static partial class Testes
    {
        // horas dos quadros (100 ns) a partir de uma lista de tempos em ms
        static List<long> Horas(long inicio, IEnumerable<double> ms)
        {
            var l = new List<long> { inicio };
            foreach (double d in ms) { inicio += (long)Math.Round(d * 10000); l.Add(inicio); }
            return l;
        }

        // Uma partida de n segundos a 200 FPS com um engasgo de 40 ms nos segundos pedidos
        static Partida PartidaSimulada(int n, int[] ruins, Detetive d, double usoPlaca)
        {
            var ms = new List<double>();
            for (int s = 0; s < n; s++)
                for (int k = 0; k < (ruins.Contains(s) ? 193 : 200); k++) ms.Add(ruins.Contains(s) && k == 100 ? 40 : 5);
            var trechos = new List<List<long>> { Horas(1000000000L, ms) };
            var horas = Enumerable.Range(1, n).Select(s => 1000000000L + s * 10000000L).ToList();
            var leituras = horas.Select(h => Enumerable.Range(0, Sensores.Canais.Length).Select(c => c == Sensores.GpuUso ? usoPlaca : c == Sensores.CpuNucleo ? 80 : double.NaN).ToArray()).ToList();
            return Partida.Monta(trechos, horas, leituras, d, MedidorFps.Calcula(trechos));
        }

        [Teste("partida: quadros, engasgos e segundos de resultado conhecido")]
        static void TestePartidaConhecida()
        {
            Partida p = PartidaSimulada(60, new[] { 10, 11, 30, 50 }, null, 80);
            Confere(p.Ms.Length == 60 * 200 - 4 * 7 && p.Resumo.Quadros == p.Ms.Length, "partida: guarda todos os quadros (" + p.Ms.Length + ")");
            Confere(p.Travou.Count(x => x) == 4 && p.Resumo.Engasgos == 4, "partida: marca os mesmos 4 engasgos da conta do resumo");
            Confere(Math.Abs(p.Duracao - 60) < 0.02, "partida: dura 60 s (" + p.Duracao + ")");
            bool?[] e = p.SegundosComEngasgo();
            Confere(e.Length == 60 && e[10] == true && e[11] == true && e[30] == true && e[50] == true && e.Count(x => x == false) == 56, "partida: engasgo no segundo certo");
            Confere(p.MomentosDeEngasgo() == 3, "partida: segundos seguidos contam como um momento");
            Confere(p.Sensores.Count == 2 && p.Sensor(Sensores.GpuTemp) == null, "partida: sensor que nunca leu fica de fora");

            // dois trechos com alt-tab de 20 s no meio: o buraco aparece e nao vira quadro
            var a = Horas(5000000000L, Enumerable.Repeat(5.0, 2000)); var b = Horas(5000000000L + 300000000L, Enumerable.Repeat(5.0, 2000));
            var horas = Enumerable.Range(1, 40).Select(s => 5000000000L + s * 10000000L).ToList();
            var vazias = horas.Select(h => Enumerable.Repeat(double.NaN, Sensores.Canais.Length).ToArray()).ToList();
            p = Partida.Monta(new[] { b, a }, horas, vazias, null, MedidorFps.Calcula(new[] { a, b }));
            e = p.SegundosComEngasgo();
            Confere(p.Ms.Length == 4000 && p.Ms.Max() < 5.01 && Math.Abs(p.Fim[2000] - 30.005) < 0.0001, "partida: alt-tab vira buraco, mesmo com os trechos fora de ordem");
            Confere(e.Count(x => x == null) == 20 && e.Count(x => x == false) == 20, "partida: segundos fora do jogo não contam");
            p = Partida.Monta(new List<List<long>>(), new List<long>(), new List<double[]>(), null, null);
            Confere(p.Duracao == 0 && p.SegundosComEngasgo().Length == 0 && p.QuemLimita().Quem == null, "partida: sem nenhum quadro não quebra");
        }

        [Teste("partida: quem limita")]
        static void TesteQuemLimita()
        {
            Confere(PartidaSimulada(60, new int[0], null, 98).QuemLimita().Quem == "placa", "limite: placa em 98% é a placa");
            Partida p = PartidaSimulada(60, new int[0], null, 70);
            Confere(p.QuemLimita().Quem == "limite" && Math.Abs(p.LimiteDeFps() - 200) < 0.5, "limite: FPS parado em 200 com placa sobrando é um limite de FPS");
            // o FPS varia de segundo para segundo
            var ms = new List<double>();
            for (int s = 0; s < 60; s++) { double d = 4 + s % 7 * 0.4; for (double t = 0; t < 1000; t += d) ms.Add(d); }
            var trechos = new List<List<long>> { Horas(1000000000L, ms) };
            var horas = Enumerable.Range(1, 60).Select(s => 1000000000L + s * 10000000L).ToList();
            Func<int, List<double[]>> uso = altos => Enumerable.Range(0, 60).Select(i => Enumerable.Range(0, Sensores.Canais.Length).Select(c => c == 0 ? (i < altos ? 99.0 : 70.0) : double.NaN).ToArray()).ToList();
            Confere(Partida.Monta(trechos, horas, uso(0), null, null).QuemLimita().Quem == "processador", "limite: placa sobrando e FPS variando é o processador");
            Confere(Partida.Monta(trechos, horas, uso(20), null, null).QuemLimita().Quem == "misto", "limite: placa cheia em um terço do tempo é um pouco de cada");
            Confere(Partida.Monta(trechos, horas, uso(30), null, null).QuemLimita().Quem == "placa", "limite: metade do tempo já é a placa, como na mediana da planilha");
            p = PartidaSimulada(60, new int[0], null, double.NaN);
            Confere(p.QuemLimita().Quem == null, "limite: sem o uso da placa, não chuta");
        }

        static Detetive Simulado(int segundos, Action<Detetive, int> cadaSegundo)
        {
            var d = new Detetive(0);
            for (int s = 0; s < segundos; s++) { cadaSegundo(d, s); d.FechaSegundo(); }
            return d;
        }

        [Teste("detetive: acha o culpado plantado e nao acusa inocente")]
        static void TesteDetetive()
        {
            int[] ruins = { 20, 45, 80, 130, 131, 170 };
            var sorte = new Random(3);
            Detetive d = Simulado(200, (x, s) =>
            {
                x.Registra("culpado", ruins.Contains(s) ? 1.5 : 0.02, 0, 0);
                x.Registra("copiador", 0.01, ruins.Contains(s) && s != 45 ? 120 : 0.5, 0);
                x.Registra("glutao", 0, 0, ruins.Contains(s) ? 300 : 0);
                x.Registra("constante", 2, 50, 0);                                          // gasta muito, mas sempre igual
                x.Registra("ruidoso", sorte.Next(4) == 0 ? 1.2 : 0.05, 0, 0);               // picos em qualquer hora
                x.Registra("leve", ruins.Contains(s) ? 0.1 : 0, 0, 0);                      // coincide, mas quase nao gasta
                x.Registra("alheio", s % 40 == 5 ? 3 : 0, 0, 0);                            // picos longe dos engasgos
            });
            List<Achado> l = PartidaSimulada(200, ruins, d, 80).Resumo.Achados;
            string quem = string.Join(",", l.Select(a => a.Programa + ":" + a.Recurso));
            Achado c = l.FirstOrDefault(a => a.Programa == "culpado");
            Confere(c != null && c.Recurso == "processador" && c.Vezes == 5 && c.Momentos == 5, "detetive: acha o culpado em 5 de 5 (" + quem + ")");
            Confere(c != null && Math.Abs(c.NoEngasgo - 1.5) < 0.01 && Math.Abs(c.Normal - 0.02) < 0.01, "detetive: gasto nos engasgos e no resto");
            c = l.FirstOrDefault(a => a.Programa == "copiador");
            Confere(c != null && c.Recurso == "arquivos" && c.Vezes == 4 && c.Momentos == 5, "detetive: acha quem mexe em arquivos, em 4 de 5");
            Confere(l.Any(a => a.Programa == "glutao" && a.Recurso == "memoria"), "detetive: acha quem pede muita memória");
            Confere(l.Count == 3, "detetive: não acusa quem gasta sempre igual, por acaso ou quase nada (" + quem + ")");
        }

        [Teste("detetive: 2 coincidencias nao bastam, e nem o acaso")]
        static void TesteDetetivePoucas()
        {
            int[] ruins = { 20, 45, 80, 130, 170 };
            Func<int[], int[], int, int> achados = (engasgos, picos, n) =>
                PartidaSimulada(n, engasgos, Simulado(n, (x, s) => x.Registra("a", picos.Contains(s) ? 2 : 0.01, 0, 0)), 80).Resumo.Achados.Count;
            Confere(achados(ruins, new[] { 20, 45 }, 200) == 0, "detetive: 2 coincidências não acusam");
            Confere(achados(ruins, new[] { 20, 45, 80 }, 200) == 1, "detetive: 3 coincidências acusam");
            Confere(achados(new[] { 20, 21, 22, 23, 24 }, new[] { 20, 21, 22, 23, 24 }, 200) == 0, "detetive: 5 segundos seguidos são um momento só");
            Confere(achados(new[] { 20, 45 }, new[] { 20, 45 }, 200) == 0, "detetive: partida com 2 engasgos não tem o que comparar");
            Confere(achados(Enumerable.Range(0, 100).Where(s => s % 12 != 0).ToArray(), Enumerable.Range(0, 100).Where(s => s % 12 != 0).ToArray(), 100) == 0, "detetive: sem segundos normais, não compara");
            // 40 programas com picos aleatorios em 8% dos segundos e 25 engasgos: ninguem deve ser apontado
            var sorte = new Random(11);
            int erros = 0;
            for (int rodada = 0; rodada < 20; rodada++)
            {
                int[] e = Enumerable.Range(0, 25).Select(i => sorte.Next(400)).Distinct().ToArray();
                Detetive d = Simulado(400, (x, s) => { for (int k = 0; k < 40; k++) x.Registra("p" + k, sorte.Next(12) == 0 ? 1 : 0.02, 0, 0); });
                erros += PartidaSimulada(400, e, d, 80).Resumo.Achados.Count;
            }
            Confere(erros <= 1, "detetive: 800 inocentes barulhentos, no máximo 1 apontado (" + erros + ")");
            // segundos fora do jogo nao entram na conta
            var fora = new Detetive(0);
            for (int s = 0; s < 60; s++) { fora.Registra("a", 2, 0, 0); fora.FechaSegundo(); }
            Confere(fora.Compara(new bool?[60]).Count == 0, "detetive: sem o jogo na tela, nada a comparar");
        }

        [Teste("detetive: le os programas de verdade")]
        static void TesteDetetiveLe()
        {
            using (var d = new Detetive(0))
            {
                Confere(d.Le() && d.Segundos == 0, "detetive: a primeira leitura é a base");
                System.Threading.Thread.Sleep(120);
                Confere(d.Le() && d.Segundos == 1, "detetive: a segunda fecha um segundo");
            }
        }

        [Teste("gravador: do comeco ao fim, com os sensores de verdade")]
        static void TesteGravador()
        {
            using (var g = new Gravador(0))
            {
                long agora = DateTime.UtcNow.ToFileTimeUtc();
                System.Threading.Thread.Sleep(3300);
                g.Para();
                var trechos = new List<List<long>> { Horas(agora, Enumerable.Repeat(5.0, 600)) };
                ResultadoFps r = MedidorFps.Calcula(trechos);
                Confere(g.Termina(trechos, r, "Jogo", "", "") == null, "gravador: menos de 30 s não vira partida");
                r.Segundos = 30;
                string arq = g.Termina(trechos, r, "Jogo", "nota", "");
                Partida p = arq == null ? null : Partida.Le(arq);
                Confere(p != null && p.Ms.Length == 600 && p.Resumo.Jogo == "Jogo" && p.Resumo.Nota == "nota" && p.Resumo.Comparou, "gravador: guarda a partida");
                Confere(p != null && p.Tempos.Length >= 1 && p.Sensor(Sensores.CpuUso) != null && (DateTime.Now - p.Resumo.Data).TotalMinutes < 1, "gravador: com os sensores e a hora");
                if (arq != null) File.Delete(arq);
            }
        }

        [Teste("sensores: leitura deste PC")]
        static void TesteSensores()
        {
            using (var s = new Sensores())
            {
                System.Threading.Thread.Sleep(300);
                double[] v = s.Le();
                Confere(v.Length == Sensores.Canais.Length && Sensores.Canais.Select(c => c.Id).Distinct().Count() == v.Length, "sensores: um valor por canal");
                Confere(v[Sensores.CpuUso] >= 0 && v[Sensores.CpuUso] <= 100 && v[Sensores.CpuNucleo] >= v[Sensores.CpuUso] - 0.01, "sensores: o núcleo mais ocupado é pelo menos a média");
                Confere(v[Sensores.CpuClock] > 200 && v[Sensores.CpuClock] < 9000, "sensores: velocidade do processador (" + v[Sensores.CpuClock] + ")");
                Confere(v[Sensores.MemoriaLivre] > 0, "sensores: memória livre");
                Confere(double.IsNaN(v[Sensores.GpuUso]) || (v[Sensores.GpuUso] >= 0 && v[Sensores.GpuUso] <= 100), "sensores: uso da placa entre 0 e 100, ou sem leitura");
            }
        }

        [Teste("partida: gravar, ler, arquivo estragado e limite")]
        static void TesteArquivoDaPartida()
        {
            Partida a = Partida.Exemplo();
            string arq = a.Grava();
            long bytes = new FileInfo(arq).Length;
            Confere(bytes < a.Ms.Length * 2, "arquivo: menos de 2 bytes por quadro (" + bytes / 1024 + " KB para " + a.Ms.Length + " quadros)");
            Partida b = Partida.Le(arq);
            Confere(b.Ms.Length == a.Ms.Length && b.Travou.SequenceEqual(a.Travou), "arquivo: mesmos quadros e engasgos");
            Confere(Enumerable.Range(0, a.Ms.Length).All(i => Math.Abs(a.Ms[i] - b.Ms[i]) < 0.011 && Math.Abs(a.Fim[i] - b.Fim[i]) < 0.0000101), "arquivo: tempos com erro de no máximo 0,01 ms, sem acumular");
            Confere(b.Tempos.Length == a.Tempos.Length && b.Sensores.Count == a.Sensores.Count && b.Sensor(Sensores.GpuTemp).SequenceEqual(a.Sensor(Sensores.GpuTemp)), "arquivo: sensores iguais");
            Confere(b.Resumo.Jogo == a.Resumo.Jogo && b.Resumo.Media == a.Resumo.Media && b.Resumo.Achados.Count == 1 && b.Resumo.Achados[0].Programa == "Programa de exemplo", "arquivo: resumo e achados");
            Confere(b.QuemLimita().Quem == a.QuemLimita().Quem && b.MomentosDeEngasgo() == a.MomentosDeEngasgo(), "arquivo: mesmas conclusões depois de ler");
            byte[] cru = File.ReadAllBytes(arq);         // o texto do resumo vem depois da marca (8), da conferencia (32) e do tamanho (4)
            string texto = System.Text.Encoding.UTF8.GetString(cru, 44, BitConverter.ToInt32(cru, 40));
            Confere(texto.Contains("Jogo de exemplo") && texto.IndexOf(Environment.UserName, StringComparison.OrdinalIgnoreCase) < 0 && !texto.Contains(@":\"), "arquivo: sem conta do Windows e sem caminho de pasta");

            // sensor sem leitura no meio continua sem leitura
            a.Sensores["gpu-watts"][5] = float.NaN; a.Resumo.Quando = "2026-01-02T10:00:00";
            string arq2 = a.Grava();
            Confere(float.IsNaN(Partida.Le(arq2).Sensores["gpu-watts"][5]), "arquivo: leitura que faltou continua faltando");
            Confere(Partida.Lista(10).Select(x => x.Arquivo).SequenceEqual(new[] { arq2, arq }), "lista: da mais nova para a mais antiga");
            string arq3 = a.Grava();
            Confere(arq3 != arq2 && File.Exists(arq2), "arquivo: duas partidas no mesmo segundo não se apagam");
            File.Delete(arq3);

            // um byte trocado, arquivo cortado, vazio e outro formato
            Func<string, bool> recusa = f => { try { Partida.Le(f); return false; } catch (InvalidDataException) { return true; } };
            byte[] bom = File.ReadAllBytes(arq2);
            string ruim = Path.Combine(Partida.Pasta, "20260103-100000.partida");
            byte[] x1 = (byte[])bom.Clone(); x1[bom.Length / 2] ^= 1;
            File.WriteAllBytes(ruim, x1);
            Confere(recusa(ruim), "estragado: um byte trocado não passa");
            File.WriteAllBytes(ruim, bom.Take(bom.Length / 2).ToArray());
            Confere(recusa(ruim), "estragado: arquivo cortado não passa");
            File.WriteAllBytes(ruim, bom.Take(60).ToArray());
            Confere(recusa(ruim) && Partida.Lista(10).Count == 2, "estragado: fica fora da lista sem esconder as outras");
            File.WriteAllBytes(ruim, new byte[0]);
            Confere(recusa(ruim) && Partida.Lista(10).Count == 2, "estragado: arquivo vazio");
            File.WriteAllText(ruim, new string('x', 5000));
            Confere(recusa(ruim) && Partida.Lista(10).Count == 2, "estragado: outro tipo de arquivo");

            int antes = Partida.Maximo; long bytesAntes = Partida.MaximoBytes;
            try
            {
                Partida.Maximo = 3;
                for (int i = 1; i <= 5; i++) { a.Resumo.Quando = "2026-02-0" + i + "T10:00:00"; a.Grava(); }
                Confere(Partida.Lista(10).Count == 3 && Partida.Lista(1)[0].Resumo.Quando == "2026-02-05T10:00:00", "limite: ficam as 3 mais novas");
                Confere(!File.Exists(ruim) && !File.Exists(arq), "limite: as antigas saem, inclusive a estragada");
                Partida.MaximoBytes = bytes * 2 + bytes / 2;
                a.Resumo.Quando = "2026-02-06T10:00:00"; a.Grava();
                Confere(Partida.Lista(10).Count == 2, "limite: o espaço também tem teto");
                Partida.MaximoBytes = 10;
                a.Resumo.Quando = "2026-02-07T10:00:00"; a.Grava();
                Confere(Partida.Lista(10).Count == 1, "limite: a última partida sempre fica");
            }
            finally { Partida.Maximo = antes; Partida.MaximoBytes = bytesAntes; }
            Confere(Directory.GetFiles(Partida.Pasta, "*.novo").Length == 0, "arquivo: não sobra temporário");
        }
    }
}
